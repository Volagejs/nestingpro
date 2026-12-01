using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

/// <summary>Closed rings in translation coordinates. Negative rings are holes.
/// Empty boundaries can also represent an exact line or point fit within non-null bounds.</summary>
public sealed record InnerFitSpace(BoundsMm? TranslationBounds, ImmutableArray<ImmutableArray<PointMm>> Boundaries);

public static class FitPolygons
{
    /// <summary>Builds the forbidden placement region for translations of the moving contours.</summary>
    public static ImmutableArray<ImmutableArray<PointMm>> NoFit(PartGeometry stationary, PartGeometry moving,
        double minimumGapMm = 0, bool allowInside = true, double toleranceMm = 0.001,
        CancellationToken cancellationToken = default)
    {
        ValidateArguments(minimumGapMm, toleranceMm);
        RequireValid(stationary, toleranceMm, nameof(stationary), cancellationToken);
        RequireValid(moving, toleranceMm, nameof(moving), cancellationToken);
        Footprint first = NestingPolygons.Prepare(stationary, default, toleranceMm, cancellationToken);
        Footprint second = NestingPolygons.Prepare(moving, default, toleranceMm, cancellationToken);
        if (!allowInside)
        {
            first = first.FillHoles(cancellationToken);
            second = second.FillHoles(cancellationToken);
        }

        var kernel = new ConfigurationKernel(toleranceMm, 120_000, cancellationToken);
        long clearance = NestingPolygons.Margin(minimumGapMm + first.ErrorMm + second.ErrorMm);
        Paths64 polygon = kernel.NoFit(first, second, clearance);
        return PolygonOperations.ConvertFromGrid(polygon);
    }

    /// <summary>Builds the positive-area translation regions where the moving contours fit within sheet material.</summary>
    public static InnerFitSpace InnerFit(PartGeometry sheet, PartGeometry moving, double edgePaddingMm = 0,
        double toleranceMm = 0.001, CancellationToken cancellationToken = default)
    {
        ValidateArguments(edgePaddingMm, toleranceMm);
        RequireValid(sheet, toleranceMm, nameof(sheet), cancellationToken);
        RequireValid(moving, toleranceMm, nameof(moving), cancellationToken);
        Footprint material = NestingPolygons.Prepare(sheet, default, toleranceMm, cancellationToken);
        Footprint footprint = NestingPolygons.Prepare(moving, default, toleranceMm, cancellationToken);
        var kernel = new ConfigurationKernel(toleranceMm, 120_000, cancellationToken);
        long clearance = NestingPolygons.Margin(edgePaddingMm + material.ErrorMm + footprint.ErrorMm);
        GridBounds? domain = ConfigurationKernel.Domain(material, footprint, clearance);
        if (domain is not GridBounds bounds)
            return new InnerFitSpace(null, []);

        Paths64 excluded = kernel.InnerExclusions(kernel.SheetVoids(material), footprint, clearance);
        Paths64 allowed = kernel.FreeArea(bounds, [excluded]);
        return new InnerFitSpace(new BoundsMm(PolygonGrid.FromGrid(new Point64(bounds.Left, bounds.Bottom)),
            PolygonGrid.FromGrid(new Point64(bounds.Right, bounds.Top))), PolygonOperations.ConvertFromGrid(allowed));
    }

    internal static void ValidateArguments(double distance, double tolerance)
    {
        if (!double.IsFinite(distance) || distance < 0 || distance > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(distance));
        if (!double.IsFinite(tolerance) || tolerance < BezierFlattener.MinimumToleranceMm || tolerance > 1)
            throw new ArgumentOutOfRangeException(nameof(tolerance));
    }

    private static void RequireValid(PartGeometry geometry, double tolerance, string name, CancellationToken token)
    {
        if (!GeometryValidator.Validate(Guid.Empty, geometry, tolerance, cancellationToken: token).IsValid)
            throw new ArgumentException("Expected valid closed material contours.", name);
    }
}

internal sealed class ConfigurationKernel(double tolerance, int maximumConvexPairs, CancellationToken token)
{
    private readonly double arcTolerance = Math.Max(1, tolerance * PolygonGrid.Scale / 4);

    public Footprint? SheetVoids(Footprint sheet)
    {
        GridBounds bounds = sheet.Bounds;
        Paths64 voids = NestingPolygons.Run(ClipType.Difference, [NestingPolygons.Box(bounds)], sheet.Paths, token);
        if (voids.Any(ring => ring.Distinct().Count() != ring.Count))
        {
            // A curved sheet can touch its bounding box at isolated extrema,
            // joining a void to itself at a point. Move only the artificial
            // exterior frame. The original translation domain remains intact.
            long margin = Math.Max(1, Math.Max(bounds.Right - bounds.Left, bounds.Top - bounds.Bottom) / 8);
            var frame = new GridBounds(bounds.Left - margin, bounds.Bottom - margin,
                bounds.Right + margin, bounds.Top + margin);
            voids = NestingPolygons.Run(ClipType.Difference, [NestingPolygons.Box(frame)], sheet.Paths, token);
        }
        return voids.Count == 0 ? null : new Footprint(voids, 0);
    }

    public static GridBounds? Domain(Footprint sheet, Footprint moving, long margin)
    {
        long left = sheet.Bounds.Left - moving.Bounds.Left + margin;
        long right = sheet.Bounds.Right - moving.Bounds.Right - margin;
        long bottom = sheet.Bounds.Bottom - moving.Bounds.Bottom + margin;
        long top = sheet.Bounds.Top - moving.Bounds.Top - margin;
        long modelLimit = NestingPolygons.Margin(PointMm.CoordinateLimit);
        left = Math.Max(left, -modelLimit);
        right = Math.Min(right, modelLimit);
        bottom = Math.Max(bottom, -modelLimit);
        top = Math.Min(top, modelLimit);
        return left <= right && bottom <= top ? new GridBounds(left, bottom, right, top) : null;
    }

    public Paths64 InnerExclusions(Footprint? voids, Footprint moving, long clearance) =>
        voids is null ? [] : NoFit(voids, moving, clearance);

    public Paths64 FreeArea(GridBounds domain, IReadOnlyList<Paths64> obstacles)
    {
        if (domain.Left == domain.Right || domain.Bottom == domain.Top)
            return [];

        var window = new Paths64 { NestingPolygons.Box(domain) };
        var boundaries = new Paths64(obstacles.SelectMany(paths => paths));
        return NestingPolygons.Run(ClipType.Difference, window, boundaries, token);
    }

    public Paths64 NoFit(Footprint stationary, Footprint moving, long clearance)
    {
        IReadOnlyList<Path64> a = stationary.Cells(token);
        IReadOnlyList<Path64> b = moving.Cells(token);
        if ((long)a.Count * b.Count > maximumConvexPairs)
            throw new NestingLimitException("The convex pair budget was exceeded.");

        // For every pair, A + (-B) is the closed forbidden translation
        // region. The union has the actual obstacle's concavities and holes.
        var partial = new Paths64();
        var batches = new Paths64();
        long totalVertices = 0;
        foreach (Path64 first in a)
        foreach (Path64 second in b)
        {
            token.ThrowIfCancellationRequested();
            Path64 sum = ConvexSum(first, second, token);
            totalVertices += sum.Count;
            if (totalVertices > (long)maximumConvexPairs * 12 + 100_000)
                throw new NestingLimitException("The Minkowski sum exceeded its intermediate vertex budget.");
            partial.Add(sum);
            if (partial.Count == 256)
                Flush();
        }
        if (partial.Count > 0)
            Flush();

        Paths64 closed = NestingPolygons.Run(ClipType.Union, batches, [], token);
        return NestingPolygons.Offset(closed, clearance, arcTolerance, token);

        void Flush()
        {
            batches.AddRange(NestingPolygons.Run(ClipType.Union, partial, [], token));
            partial = [];
        }
    }

    private static Path64 ConvexSum(Path64 a, Path64 b, CancellationToken token)
    {
        var vectors = new List<Point64>(a.Count + b.Count);
        Point64 first = AddEdges(a, 1);
        Point64 second = AddEdges(b, -1);
        vectors.Sort(CompareAngles);

        var output = new Path64(vectors.Count);
        long x = first.X + second.X, y = first.Y + second.Y;
        for (int i = 0; i < vectors.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            Point64 vector = vectors[i];
            output.Add(new Point64(x, y));
            x += vector.X;
            y += vector.Y;
            while (i + 1 < vectors.Count && CompareAngles(vector, vectors[i + 1]) == 0)
            {
                x += vectors[++i].X;
                y += vectors[i].Y;
            }
        }
        return output;

        Point64 AddEdges(Path64 path, int sign)
        {
            Point64 lowest = new(path[0].X * sign, path[0].Y * sign);
            for (int i = 0; i < path.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                Point64 start = path[i], end = path[(i + 1) % path.Count];
                Point64 reflected = new(start.X * sign, start.Y * sign);
                if (reflected.Y < lowest.Y || (reflected.Y == lowest.Y && reflected.X < lowest.X))
                    lowest = reflected;
                if (start != end)
                    vectors.Add(new Point64((end.X - start.X) * sign, (end.Y - start.Y) * sign));
            }
            return lowest;
        }
    }

    private static int CompareAngles(Point64 a, Point64 b)
    {
        static bool Upper(Point64 point) => point.Y > 0 || (point.Y == 0 && point.X >= 0);
        if (Upper(a) != Upper(b))
            return Upper(a) ? -1 : 1;
        return -Int128.Sign(NestingPolygons.Cross(a.X, a.Y, b.X, b.Y));
    }
}
