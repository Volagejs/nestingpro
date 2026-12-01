using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

internal sealed class NestingLimitException(string message) : InvalidOperationException(message);

internal sealed class Footprint(Paths64 paths, double errorMm)
{
    private readonly GridBounds bounds = NestingPolygons.Bounds(paths);
    private IReadOnlyList<Path64>? cells;
    public Paths64 Paths { get; } = paths;
    public GridBounds Bounds => bounds;
    public double ErrorMm { get; } = errorMm;

    public IReadOnlyList<Path64> Cells(CancellationToken token)
    {
        IReadOnlyList<Path64>? prepared = Volatile.Read(ref cells);
        if (prepared is not null)
            return prepared;
        prepared = NestingPolygons.Partition(Paths, token);
        return Interlocked.CompareExchange(ref cells, prepared, null) ?? prepared;
    }

    public Footprint FillHoles(CancellationToken token) => Paths.Any(path => PolygonGrid.SignedTwiceArea(path) < 0)
        ? new Footprint(NestingPolygons.Run(ClipType.Union,
            new Paths64(Paths.Where(path => PolygonGrid.SignedTwiceArea(path) > 0)), [], token), ErrorMm) : this;
}

internal static class NestingPolygons
{
    internal const int MaxVertices = 500_000;

    public static Footprint Prepare(PartGeometry geometry, RigidTransform rotation, double tolerance,
        CancellationToken token, CutPartSpec? part = null)
    {
        var raw = new Paths64();
        double error = 0;
        foreach (Contour contour in geometry.OuterContours.Concat(geometry.InnerContours))
            raw.Add(ReadPath(contour, rotation, tolerance, token, ref error));
        Paths64 filled = Run(ClipType.Union, raw, [], token,
            geometry.FillRule == ContourFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
        if (filled.Count == 0)
            throw new NestingLimitException("The contours disappeared on the nesting grid.");

        if (part is null || part.Toolpaths.IsDefaultOrEmpty)
            return new Footprint(filled, error);

        long radius = Margin(Math.Max(part.ToolRadiusMm, 1 / PolygonGrid.Scale));
        double roundTolerance = Math.Max(1, tolerance * PolygonGrid.Scale / 4);
        var strokes = new Paths64();
        foreach (Contour path in part.Toolpaths)
        {
            double pathError = 0;
            Path64 trace = ReadPath(path, rotation, tolerance, token, ref pathError);
            error = Math.Max(error, pathError);
            if (trace.Count < 2)
                throw new NestingLimitException("A toolpath disappeared on the nesting grid.");
            // Protect the entire cutter contact band. The radius addition covers
            // the inward chord error of the discretized round offset.
            Paths64 band = Offset([trace], radius + (long)Math.Ceiling(roundTolerance), roundTolerance, token,
                path.IsClosed ? EndType.Joined : EndType.Round);
            if (band.Count == 0)
                throw new NestingLimitException("The toolpath has no usable swept region.");
            strokes.AddRange(band);
            Guard(strokes);
        }

        return new Footprint(Run(ClipType.Union, filled, strokes, token), error);
    }

    public static Paths64 Run(ClipType operation, Paths64 subject, Paths64 clip, CancellationToken token,
        FillRule rule = FillRule.NonZero)
    {
        token.ThrowIfCancellationRequested();
        Guard(subject);
        Guard(clip);
        Paths64 output = PolygonOperations.Execute(operation, subject, clip, rule);
        token.ThrowIfCancellationRequested();
        Guard(output);
        return output;
    }

    public static PolyTree64 ClipTree(ClipType type, Paths64 subject, Paths64 clip, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Guard(subject);
        Guard(clip);
        var engine = new Clipper64();
        engine.AddSubject(subject);
        engine.AddClip(clip);
        var output = new PolyTree64();
        if (!engine.Execute(type, FillRule.NonZero, output))
            throw new NestingLimitException("Polygon clipping failed to produce a contour tree.");
        token.ThrowIfCancellationRequested();
        return output;
    }

    public static IEnumerable<Paths64> ConnectedComponents(PolyTree64 tree, CancellationToken token)
    {
        var pending = new Queue<PolyPath64>();
        foreach (PolyPath64 outer in tree)
            pending.Enqueue(outer);
        while (pending.TryDequeue(out PolyPath64? outer))
        {
            token.ThrowIfCancellationRequested();
            var rings = new Paths64 { outer.Polygon! };
            foreach (PolyPath64 hole in outer)
            {
                rings.Add(hole.Polygon!);
                foreach (PolyPath64 island in hole)
                    pending.Enqueue(island);
            }
            yield return rings;
        }
    }

    public static Paths64 Offset(Paths64 paths, long radius, double arcTolerance, CancellationToken token,
        EndType endType = EndType.Polygon)
    {
        token.ThrowIfCancellationRequested();
        if (radius == 0 || paths.Count == 0)
            return paths;

        Guard(paths);
        // Round offsets generate more points when the radius grows relative to
        // the allowed arc error. Reject excessive tessellation before entering Clipper.
        double arcSegments = Math.PI * Math.Sqrt(Math.Abs((double)radius) / (2 * arcTolerance));
        if (!double.IsFinite(arcSegments) || arcSegments * paths.Sum(path => (double)path.Count) > MaxVertices * 4d)
            throw new NestingLimitException("The round offset exceeds the nesting vertex budget.");

        var offset = new ClipperOffset(arcTolerance: arcTolerance);
        offset.AddPaths(paths, JoinType.Round, endType);
        var result = new Paths64();
        offset.Execute(radius, result);
        token.ThrowIfCancellationRequested();
        Guard(result);
        return result;
    }

    public static IReadOnlyList<Path64> Partition(Paths64 material, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Guard(material);
        if (material.All(IsConvex))
            return material;

        if (Clipper.Triangulate(material, out Paths64 triangles, true) != TriangulateResult.success)
            throw new NestingLimitException("The material region could not be decomposed into convex cells.");

        token.ThrowIfCancellationRequested();
        Guard(triangles);
        Int128 sourceArea = 0, triangleArea = 0;
        foreach (Path64 ring in material)
            sourceArea += PolygonGrid.SignedTwiceArea(ring);
        foreach (Path64 triangle in triangles)
        {
            Int128 signed = PolygonGrid.SignedTwiceArea(triangle);
            triangleArea += Int128.Abs(signed);
            if (signed < 0)
                triangle.Reverse();
        }

        if (sourceArea <= 0 || sourceArea != triangleArea)
            throw new NestingLimitException("The convex decomposition did not preserve the region's filled area.");

        return triangles;
    }

    public static GridBounds Bounds(Paths64 paths) =>
        paths.Select(GridBounds.Around).Aggregate((a, b) => a.Union(b));

    public static Path64 Box(GridBounds bounds) =>
        [new(bounds.Left, bounds.Bottom), new(bounds.Right, bounds.Bottom),
         new(bounds.Right, bounds.Top), new(bounds.Left, bounds.Top)];

    public static Paths64 Translate(Paths64 paths, Point64 delta) =>
        new(paths.Select(path => new Path64(path.Select(point => new Point64(point.X + delta.X, point.Y + delta.Y)))));

    public static GridBounds Translate(GridBounds bounds, Point64 delta) =>
        new(bounds.Left + delta.X, bounds.Bottom + delta.Y, bounds.Right + delta.X, bounds.Top + delta.Y);

    public static long Margin(double mm) => checked((long)Math.Ceiling(mm * PolygonGrid.Scale));

    private static Path64 ReadPath(Contour contour, RigidTransform rotation, double tolerance,
        CancellationToken token, ref double error)
    {
        var points = BezierFlattener.Flatten(contour, tolerance, token);
        var path = new Path64(points.Length);
        double quantization = 0;
        for (int i = 0; i < points.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            PointMm transformed = rotation.Apply(points[i]);
            Point64 rounded = PolygonGrid.ToGrid(transformed);
            PointMm snapped = PolygonGrid.FromGrid(rounded);
            quantization = Math.Max(quantization, double.Hypot(snapped.X - transformed.X, snapped.Y - transformed.Y));
            if (path.Count == 0 || rounded != path[^1])
                path.Add(rounded);
        }

        if (contour.IsClosed && path.Count > 1 && path[0] == path[^1])
            path.RemoveAt(path.Count - 1);
        if (path.Count < (contour.IsClosed ? 3 : 2))
            throw new NestingLimitException("A rotated contour collapsed on the nesting grid.");

        bool curved = contour.Segments.Any(segment => segment is CubicBezier);
        double allowance = quantization + (curved ? tolerance : 0);
        if (allowance != 0)
            allowance += 1 / PolygonGrid.Scale;
        error = Math.Max(error, allowance);
        return path;
    }

    private static bool IsConvex(Path64 path)
    {
        if (PolygonGrid.SignedTwiceArea(path) <= 0)
            return false;
        for (int i = 0; i < path.Count; i++)
        {
            Point64 a = path[i], b = path[(i + 1) % path.Count], c = path[(i + 2) % path.Count];
            if (Cross(b.X - a.X, b.Y - a.Y, c.X - b.X, c.Y - b.Y) < 0)
                return false;
        }
        return true;
    }

    internal static Int128 Cross(long ax, long ay, long bx, long by) => (Int128)ax * by - (Int128)ay * bx;

    private static void Guard(Paths64 paths)
    {
        if (paths.Sum(path => (long)path.Count) > MaxVertices)
            throw new NestingLimitException("The region exceeds the nesting vertex budget.");
    }
}
