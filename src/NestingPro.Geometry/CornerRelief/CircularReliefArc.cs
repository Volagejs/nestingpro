using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;

namespace NestingPro.Geometry.CornerRelief;

internal static class CircularReliefArc
{
    public static bool TryCreate(PointMm center, PointMm entry, PointMm exit, double radius,
        Direction2 bisector, CornerKind kind, double toleranceMm,
        out ImmutableArray<CubicBezier> arc, out double start, out double sweep, out double error)
    {
        arc = [];
        error = 0;
        Direction2 fromCenter = Direction2.Between(center, entry);
        Direction2 toCenter = Direction2.Between(center, exit);
        start = Math.Atan2(fromCenter.Y, fromCenter.X);
        double end = Math.Atan2(toCenter.Y, toCenter.X);
        sweep = (end - start + 2 * Math.PI) % (2 * Math.PI);
        if (sweep < 1e-8 || sweep > 2 * Math.PI - 1e-8)
            return false;

        double midpointAlignment = At(start + sweep / 2).Dot(bisector);
        // An inner relief expands the opening toward the kept material, away
        // from the narrow wedge. For an outer tip the narrow wedge is material.
        if (Math.Abs(midpointAlignment) < 1e-8)
            return false;
        if ((midpointAlignment > 0) != (kind == CornerKind.Outer))
            sweep -= 2 * Math.PI;

        return TryCreateSweep(center, entry, exit, radius, start, sweep, toleranceMm, out arc, out error);
    }

    internal static bool TryCreateSweep(PointMm center, PointMm entry, PointMm exit, double radius,
        double start, double sweep, double toleranceMm, out ImmutableArray<CubicBezier> arc, out double error)
    {
        arc = [];
        error = 0;
        if (!double.IsFinite(radius) || radius <= 0 || !double.IsFinite(start) ||
            !double.IsFinite(sweep) || Math.Abs(sweep) < 1e-8 || Math.Abs(sweep) >= 2 * Math.PI ||
            !double.IsFinite(toleranceMm) || toleranceMm <= 0)
            return false;

        Direction2 fromCenter = Direction2.Between(center, entry);
        Direction2 toCenter = Direction2.Between(center, exit);
        Direction2 idealEntry = At(start) * radius;
        Direction2 idealExit = At(start + sweep) * radius;
        double snapError = Math.Max((fromCenter + -idealEntry).Length, (toCenter + -idealExit).Length);
        double extent = Math.Max(Math.Abs(center.X), Math.Abs(center.Y)) + 2 * radius;
        double roundoff = (Math.BitIncrement(extent) - extent) * 8;
        int count = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2)));
        while (count <= 1024)
        {
            error = RadialErrorBound(radius, Math.Abs(sweep) / count) + snapError + roundoff;
            if (error <= toleranceMm / 4)
                break;
            count *= 2;
        }
        if (count > 1024)
            return false;

        double increment = sweep / count;
        double handle = 4d / 3 * radius * Math.Tan(increment / 4);
        var curves = ImmutableArray.CreateBuilder<CubicBezier>(count);
        PointMm p0 = entry;
        for (int i = 1; i <= count; i++)
        {
            Direction2 a = At(start + (i - 1) * increment);
            Direction2 b = At(start + i * increment);
            PointMm p3 = i == count ? exit : (b * radius).From(center);
            curves.Add(new CubicBezier(p0, (a.Left * handle).From(p0), (-b.Left * handle).From(p3), p3));
            p0 = p3;
        }
        arc = curves.MoveToImmutable();
        return true;
    }

    private static double RadialErrorBound(double radius, double angle)
    {
        // For the tangent cubic with the exact circle midpoint, squared radial
        // drift equals |d|² [t(1-t)]²(t-1/2)², where d is its cubic coefficient.
        // The scalar factor reaches its maximum 1/432 at t(1-t) = 1/6.
        double half = angle / 2;
        double sin = Math.Sin(half);
        double cos = Math.Cos(half);
        double handle = 4d / 3 * Math.Tan(angle / 4);
        double cubicCoefficient = 4 * sin - 6 * handle * cos;
        double delta = cubicCoefficient * cubicCoefficient / 432;
        return radius * delta / (Math.Sqrt(1 + delta) + 1);
    }

    private static Direction2 At(double radians)
    {
        (double sin, double cos) = Math.SinCos(radians);
        return new Direction2(cos, sin);
    }
}
