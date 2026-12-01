using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;

namespace NestingPro.Geometry.CornerRelief;

internal static class FilletConstruction
{
    internal readonly record struct Fit(PointMm Center, PointMm Entry, PointMm Exit,
        double EntryParameter, double ExitParameter, double StartRadians, double SweepRadians);

    public static bool TryFit(DetectedCorner corner, CurveSegment previous, CurveSegment next, double radius,
        bool inverted, double tolerance, CancellationToken token, out Fit fit)
    {
        fit = default;
        Direction2 firstRay = -corner.Incoming;
        Direction2 secondRay = corner.Outgoing;
        double side = Math.Sign(firstRay.Cross(secondRay));
        double halfAngle = Math.Atan2(Math.Abs(firstRay.Cross(secondRay)), firstRay.Dot(secondRay)) / 2;
        double trimDistance = radius / Math.Tan(halfAngle);
        if (side == 0 || !double.IsFinite(trimDistance) || trimDistance <= 0)
            return false;

        CurveSegment first = SegmentTrim.Reverse(previous);
        if (!SegmentTrim.TryExitCircle(first, true, corner.Point, trimDistance, out double a, out _) ||
            !SegmentTrim.TryExitCircle(next, true, corner.Point, trimDistance, out double b, out _))
            return false;

        double extent = Math.Max(Math.Abs(corner.Point.X), Math.Abs(corner.Point.Y));
        double epsilon = Math.Max(8 * (Math.BitIncrement(extent) - extent),
            Math.Min(tolerance / 32, Math.Max(1e-9, radius * 1e-10)));

        if (!TryOffset(first, a, side * radius, corner.Point, out Offset left) ||
            !TryOffset(next, b, -side * radius, corner.Point, out Offset right))
            return false;

        for (int iteration = 0; iteration < 32; iteration++)
        {
            token.ThrowIfCancellationRequested();
            Direction2 residual = left.Center + -right.Center;
            if (residual.Length <= epsilon)
                return Finish(inverted, corner.Point, left, right, 1 - a, b, out fit);

            Direction2 columnA = left.Derivative, columnB = -right.Derivative;
            double determinant = columnA.Cross(columnB);
            if (Math.Abs(determinant) <= columnA.Length * columnB.Length * 1e-12)
                return false;

            double stepA = (-residual).Cross(columnB) / determinant;
            double stepB = columnA.Cross(-residual) / determinant;
            bool advanced = false;
            for (double fraction = 1; fraction >= 1d / 128; fraction /= 2)
            {
                double nextA = a + fraction * stepA, nextB = b + fraction * stepB;
                if (nextA is <= 0 or >= 1 || nextB is <= 0 or >= 1 ||
                    !TryOffset(first, nextA, side * radius, corner.Point, out Offset candidateA) ||
                    !TryOffset(next, nextB, -side * radius, corner.Point, out Offset candidateB) ||
                    (candidateA.Center + -candidateB.Center).Length >= residual.Length)
                    continue;

                (a, b, left, right) = (nextA, nextB, candidateA, candidateB);
                advanced = true;
                break;
            }
            if (!advanced)
                return false;
        }
        return false;
    }

    private static bool TryOffset(CurveSegment segment, double parameter, double distance, PointMm origin, out Offset offset)
    {
        PointMm position = SegmentTrim.Evaluate(segment, parameter);
        (Direction2 velocity, Direction2 acceleration) = SegmentTrim.Derivatives(segment, parameter);
        double speed = velocity.Length;
        if (speed <= 1e-12)
        {
            offset = default;
            return false;
        }

        Direction2 tangent = velocity * (1 / speed);
        Direction2 tangentDerivative = (acceleration + -(tangent * tangent.Dot(acceleration))) * (1 / speed);
        offset = new Offset(position, tangent, Direction2.Between(origin, position) + tangent.Left * distance,
            velocity + tangentDerivative.Left * distance);
        return true;
    }

    private static bool Finish(bool inverted, PointMm corner, Offset a, Offset b, double ta, double tb, out Fit fit)
    {
        fit = default;
        PointMm center = ((a.Center + b.Center) * 0.5).From(corner);
        Direction2 chord = Direction2.Between(a.Point, b.Point);
        if (chord.Length <= 1e-10)
            return false;

        if (inverted)
        {
            Direction2 displacement = Direction2.Between(a.Point, center);
            center = (chord.Unit * (2 * chord.Unit.Dot(displacement)) + -displacement).From(a.Point);
        }

        Direction2 entry = Direction2.Between(center, a.Point);
        Direction2 exit = Direction2.Between(center, b.Point);
        double sweep = Math.Atan2(entry.Cross(exit), entry.Dot(exit));
        if (Math.Abs(sweep) < 1e-8)
            return false;
        if (!inverted && ((entry.Unit.Left * Math.Sign(sweep)).Dot(-a.Tangent) < 1 - 1e-8 ||
            (exit.Unit.Left * Math.Sign(sweep)).Dot(b.Tangent) < 1 - 1e-8))
            return false;

        fit = new Fit(center, a.Point, b.Point, ta, tb, Math.Atan2(entry.Y, entry.X), sweep);
        return true;
    }

    private readonly record struct Offset(PointMm Point, Direction2 Tangent, Direction2 Center, Direction2 Derivative);
}
