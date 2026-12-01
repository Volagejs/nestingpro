using System.Collections.Immutable;
using NestingPro.Core;

namespace NestingPro.Geometry;

public static class BezierFlattener
{
    public const double MinimumToleranceMm = 0.00001;
    public const int DefaultVertexLimit = 1_000_000;

    public static ImmutableArray<PointMm> Flatten(
        Contour contour, double toleranceMm, CancellationToken cancellationToken = default,
        int vertexLimit = DefaultVertexLimit)
    {
        ArgumentNullException.ThrowIfNull(contour);
        if (!double.IsFinite(toleranceMm) || toleranceMm < MinimumToleranceMm)
            throw new ArgumentOutOfRangeException(nameof(toleranceMm));
        ArgumentOutOfRangeException.ThrowIfLessThan(vertexLimit, 2);

        var points = ImmutableArray.CreateBuilder<PointMm>();
        points.Add(contour.Segments[0].Start);
        var pending = new Stack<CubicBezier>();
        foreach (CurveSegment segment in contour.Segments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (segment)
            {
                case LineSegment line:
                    Append(line.End);
                    break;
                case CubicBezier curve:
                    pending.Push(curve);
                    while (pending.TryPop(out CubicBezier? piece))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        // The chord's tolerance capsule is convex and contains the whole
                        // curve when it contains both controls. Use distance to the segment
                        // so collinear curves that double back are also subdivided.
                        double toleranceSquared = toleranceMm * toleranceMm;
                        if (DistanceSquared(piece.Control1, piece.Start, piece.End) <= toleranceSquared &&
                            DistanceSquared(piece.Control2, piece.Start, piece.End) <= toleranceSquared)
                        {
                            Append(piece.End);
                            continue;
                        }

                        (CubicBezier first, CubicBezier second) = Bisect(piece);
                        if (first == piece || second == piece)
                            throw new InvalidOperationException("Numerical precision prevents flattening this Bézier.");
                        pending.Push(second);
                        pending.Push(first);
                    }
                    break;
                default:
                    throw new NotSupportedException($"Unsupported curve segment: {segment.GetType().Name}.");
            }
        }

        return points.ToImmutable();

        void Append(PointMm point)
        {
            if (points.Count == vertexLimit)
                throw new InvalidOperationException("Bézier flattening exceeded its vertex limit.");
            points.Add(point);
        }
    }

    internal static double DistanceSquared(PointMm point, PointMm start, PointMm end)
    {
        double x = end.X - start.X;
        double y = end.Y - start.Y;
        double offsetX = point.X - start.X;
        double offsetY = point.Y - start.Y;
        double lengthSquared = x * x + y * y;
        double t = lengthSquared == 0 ? 0 : Math.Clamp((offsetX * x + offsetY * y) / lengthSquared, 0, 1);
        double dx = offsetX - t * x;
        double dy = offsetY - t * y;
        return dx * dx + dy * dy;
    }

    private static (CubicBezier First, CubicBezier Second) Bisect(CubicBezier curve)
    {
        PointMm p01 = Midpoint(curve.Start, curve.Control1);
        PointMm p12 = Midpoint(curve.Control1, curve.Control2);
        PointMm p23 = Midpoint(curve.Control2, curve.End);
        PointMm p012 = Midpoint(p01, p12);
        PointMm p123 = Midpoint(p12, p23);
        PointMm midpoint = Midpoint(p012, p123);
        return (new CubicBezier(curve.Start, p01, p012, midpoint),
            new CubicBezier(midpoint, p123, p23, curve.End));
    }

    private static PointMm Midpoint(PointMm a, PointMm b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
}
