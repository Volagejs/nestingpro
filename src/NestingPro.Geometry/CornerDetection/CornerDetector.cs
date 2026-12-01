using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.CornerDetection;

public readonly record struct CornerNode(Guid ContourId, int Index);
public enum CornerKind { Smooth, Inner, Outer, Degenerate }
public enum CutSide { KeepDefinedMaterial, KeepComplement }

public readonly record struct Direction2(double X, double Y)
{
    internal double Length => double.Hypot(X, Y);
    internal double Dot(Direction2 other) => X * other.X + Y * other.Y;
    internal double Cross(Direction2 other) => X * other.Y - Y * other.X;
    internal Direction2 Left => new(-Y, X);
    internal Direction2 Unit => this * (1 / Length);

    internal static Direction2 Between(PointMm from, PointMm to) => new(to.X - from.X, to.Y - from.Y);
    internal PointMm From(PointMm origin) => new(origin.X + X, origin.Y + Y);
    public static Direction2 operator +(Direction2 a, Direction2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Direction2 operator -(Direction2 vector) => new(-vector.X, -vector.Y);
    public static Direction2 operator *(Direction2 vector, double factor) => new(vector.X * factor, vector.Y * factor);
}

public sealed record DetectedCorner(CornerNode Node, PointMm Point, CornerKind Kind,
    double SignedTurnDegrees, double MaterialAngleDegrees, Direction2 Incoming, Direction2 Outgoing,
    Direction2 NarrowBisector, bool MaterialOnLeft, bool IsProtected);

public sealed record CornerAnalysis(ImmutableArray<DetectedCorner> Corners, RegionValidation Validation);

public static class CornerDetector
{
    public static CornerAnalysis Detect(PartGeometry geometry, CutSide cutSide = CutSide.KeepDefinedMaterial,
        double toleranceMm = 0.001, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(cutSide))
            throw new ArgumentOutOfRangeException(nameof(cutSide));

        RegionValidation validation = GeometryValidator.Validate(Guid.Empty, geometry, toleranceMm,
            cancellationToken: cancellationToken);
        if (!validation.IsValid)
            return new CornerAnalysis([], validation);

        var corners = ImmutableArray.CreateBuilder<DetectedCorner>();
        foreach (Contour contour in geometry.OuterContours)
            DetectOnContour(contour, false);
        foreach (Contour contour in geometry.InnerContours)
            DetectOnContour(contour, true);
        return new CornerAnalysis(corners.ToImmutable(), validation);

        void DetectOnContour(Contour contour, bool isHole)
        {
            var boundary = BezierFlattener.Flatten(contour, toleranceMm, cancellationToken);
            bool counterclockwise = PolygonOperations.SignedArea(boundary) > 0;
            bool keepLeft = counterclockwise ^ isHole ^ (cutSide == CutSide.KeepComplement);
            for (int index = 0; index < contour.Segments.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int previous = (index + contour.Segments.Length - 1) % contour.Segments.Length;
                PointMm point = contour.Segments[index].Start;
                Direction2 incoming = Tangent(contour.Segments[previous], false);
                Direction2 outgoing = Tangent(contour.Segments[index], true);
                var node = new CornerNode(contour.Id, index);
                bool isProtected = contour.ProtectedCornerNodes.Contains(index);
                if (incoming.Length == 0 || outgoing.Length == 0)
                {
                    corners.Add(new(node, point, CornerKind.Degenerate, 0, 0, incoming, outgoing,
                        default, keepLeft, isProtected));
                    continue;
                }

                incoming = incoming.Unit;
                outgoing = outgoing.Unit;
                double turn = Math.Atan2(incoming.Cross(outgoing), incoming.Dot(outgoing)) * 180 / Math.PI;
                double materialAngle = 180 - (keepLeft ? turn : -turn);
                CornerKind kind = Math.Abs(turn) < 1e-6 ? CornerKind.Smooth
                    : 180 - Math.Abs(turn) < 1e-6 ? CornerKind.Degenerate
                    : materialAngle > 180 ? CornerKind.Inner : CornerKind.Outer;
                Direction2 bisector = kind is CornerKind.Inner or CornerKind.Outer
                    ? (outgoing + -incoming).Unit : default;
                corners.Add(new(node, point, kind, turn, materialAngle, incoming, outgoing, bisector,
                    keepLeft, isProtected));
            }
        }
    }

    private static Direction2 Tangent(CurveSegment segment, bool atStart)
    {
        if (segment is CubicBezier cubic)
        {
            PointMm anchor = atStart ? cubic.Start : cubic.End;
            PointMm first = atStart ? cubic.Control1 : cubic.Control2;
            PointMm second = atStart ? cubic.Control2 : cubic.Control1;
            // Coincident controls have a zero derivative at the exact end. The first
            // distinct control gives the limiting tangent from the segment interior.
            PointMm target = first != anchor ? first : second;
            if (target != anchor)
                return atStart ? Direction2.Between(anchor, target) : Direction2.Between(target, anchor);
        }

        return Direction2.Between(segment.Start, segment.End);
    }
}
