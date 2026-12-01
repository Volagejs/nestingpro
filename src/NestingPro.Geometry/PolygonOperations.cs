using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;

namespace NestingPro.Geometry;

public enum PolygonOperation { Union, Difference, Intersection, ExclusiveOr }
public enum PolygonLocation { Outside, Boundary, Inside }

internal static class PolygonGrid
{
    internal const double Scale = 100_000;

    internal static Point64 ToGrid(PointMm point) => new(point.X * Scale, point.Y * Scale);
    internal static PointMm FromGrid(Point64 point) => new(point.X / Scale, point.Y / Scale);

    internal static double QuantizationError(PointMm point, Point64 grid)
    {
        PointMm snapped = FromGrid(grid);
        double distance = double.Hypot(snapped.X - point.X, snapped.Y - point.Y);
        double extent = Math.Max(1, Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
        double roundoff = 4 * (Math.BitIncrement(extent) - extent);
        return distance > roundoff ? distance : 0;
    }

    internal static Path64 ToPath(IReadOnlyList<PointMm> points)
    {
        int count = points.Count;
        if (count > 1 && points[0] == points[^1])
            count--;

        var result = new Path64(count);
        for (int i = 0; i < count; i++)
            result.Add(ToGrid(points[i]));
        return result;
    }

    internal static Int128 SignedTwiceArea(Path64 path)
    {
        Int128 area = 0;
        for (int i = 0; i < path.Count; i++)
        {
            Point64 a = path[i];
            Point64 b = path[(i + 1) % path.Count];
            area += (Int128)a.X * b.Y - (Int128)a.Y * b.X;
        }
        return area;
    }
}

public static class PolygonOperations
{
    public static ImmutableArray<ImmutableArray<PointMm>> Combine(
        PolygonOperation operation, IEnumerable<IReadOnlyList<PointMm>> subject,
        IEnumerable<IReadOnlyList<PointMm>> clip, ContourFillRule fillRule)
    {
        ClipType type = operation switch
        {
            PolygonOperation.Union => ClipType.Union,
            PolygonOperation.Difference => ClipType.Difference,
            PolygonOperation.Intersection => ClipType.Intersection,
            PolygonOperation.ExclusiveOr => ClipType.Xor,
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        return ConvertFromGrid(Execute(type, ToPaths(subject), ToPaths(clip), ToFillRule(fillRule)));
    }

    public static ImmutableArray<ImmutableArray<PointMm>> Offset(
        IEnumerable<IReadOnlyList<PointMm>> boundaries, ContourFillRule fillRule,
        double offsetMm, double arcToleranceMm = 0.01)
    {
        if (!double.IsFinite(offsetMm) || Math.Abs(offsetMm) > PointMm.CoordinateLimit ||
            (offsetMm != 0 && Math.Abs(offsetMm) < 1 / PolygonGrid.Scale))
            throw new ArgumentOutOfRangeException(nameof(offsetMm));
        if (!double.IsFinite(arcToleranceMm) || arcToleranceMm < 1 / PolygonGrid.Scale)
            throw new ArgumentOutOfRangeException(nameof(arcToleranceMm));

        Paths64 paths = Execute(ClipType.Union, ToPaths(boundaries), new Paths64(), ToFillRule(fillRule));
        if (offsetMm == 0 || paths.Count == 0)
            return ConvertFromGrid(paths);

        var offset = new ClipperOffset(arcTolerance: arcToleranceMm * PolygonGrid.Scale);
        offset.AddPaths(paths, JoinType.Round, EndType.Polygon);
        var result = new Paths64();
        offset.Execute(offsetMm * PolygonGrid.Scale, result);
        return ConvertFromGrid(result);
    }

    public static PolygonLocation Locate(PointMm point, IReadOnlyList<PointMm> boundary) =>
        Locate(PolygonGrid.ToGrid(point), ToBoundary(boundary));

    internal static PolygonLocation Locate(Point64 point, Path64 boundary) =>
        Clipper.PointInPolygon(point, boundary) switch
        {
            PointInPolygonResult.IsInside => PolygonLocation.Inside,
            PointInPolygonResult.IsOn => PolygonLocation.Boundary,
            _ => PolygonLocation.Outside
        };

    public static double SignedArea(IReadOnlyList<PointMm> boundary) =>
        (double)PolygonGrid.SignedTwiceArea(ToBoundary(boundary)) /
        (2 * PolygonGrid.Scale * PolygonGrid.Scale);

    internal static Paths64 Execute(ClipType type, Paths64 subject, Paths64 clip, FillRule fillRule)
    {
        var engine = new Clipper64();
        engine.AddSubject(subject);
        engine.AddClip(clip);
        var result = new Paths64();
        if (!engine.Execute(type, fillRule, result))
            throw new InvalidOperationException("Polygon clipping failed.");
        return result;
    }

    private static Path64 ToBoundary(IReadOnlyList<PointMm> boundary)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        Path64 path = PolygonGrid.ToPath(boundary);
        if (path.Count < 3 || path.Distinct().Take(3).Count() < 3)
            throw new ArgumentException("Polygon boundary requires at least three distinct grid vertices.", nameof(boundary));
        return path;
    }

    private static Paths64 ToPaths(IEnumerable<IReadOnlyList<PointMm>> polygons) => new(polygons.Select(ToBoundary));

    private static FillRule ToFillRule(ContourFillRule rule) => rule switch
    {
        ContourFillRule.NonZero => FillRule.NonZero,
        ContourFillRule.EvenOdd => FillRule.EvenOdd,
        _ => throw new ArgumentOutOfRangeException(nameof(rule))
    };

    internal static ImmutableArray<ImmutableArray<PointMm>> ConvertFromGrid(Paths64 paths) =>
        paths.Select(path => path.Select(PolygonGrid.FromGrid).ToImmutableArray()).ToImmutableArray();
}
