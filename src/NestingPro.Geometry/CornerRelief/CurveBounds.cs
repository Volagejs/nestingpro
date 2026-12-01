using NestingPro.Core;

namespace NestingPro.Geometry.CornerRelief;

internal static class CurveBounds
{
    public static BoundsMm Of(PartGeometry geometry, CancellationToken token)
    {
        double left = double.PositiveInfinity, bottom = double.PositiveInfinity;
        double right = double.NegativeInfinity, top = double.NegativeInfinity;
        foreach (Contour contour in geometry.OuterContours.Concat(geometry.InnerContours))
        foreach (CurveSegment segment in contour.Segments)
        {
            token.ThrowIfCancellationRequested();
            Include(segment.Start);
            Include(segment.End);
            if (segment is not CubicBezier cubic)
                continue;

            foreach (double t in Extrema(cubic.Start.X, cubic.Control1.X, cubic.Control2.X, cubic.End.X))
                Include(SegmentTrim.Evaluate(cubic, t));
            foreach (double t in Extrema(cubic.Start.Y, cubic.Control1.Y, cubic.Control2.Y, cubic.End.Y))
                Include(SegmentTrim.Evaluate(cubic, t));
        }
        return new BoundsMm(new(left, bottom), new(right, top));

        void Include(PointMm point)
        {
            left = Math.Min(left, point.X);
            right = Math.Max(right, point.X);
            bottom = Math.Min(bottom, point.Y);
            top = Math.Max(top, point.Y);
        }
    }

    private static IEnumerable<double> Extrema(double p0, double p1, double p2, double p3)
    {
        double u = p1 - p0, v = p2 - p1, w = p3 - p2;
        double a = u - 2 * v + w, b = 2 * (v - u);
        if (a == 0)
        {
            if (b != 0 && -u / b is > 0 and < 1)
                yield return -u / b;
            yield break;
        }
        double discriminant = b * b - 4 * a * u;
        if (discriminant < 0)
            yield break;

        double q = -0.5 * (b + Math.CopySign(Math.Sqrt(discriminant), b));
        if (q / a is > 0 and < 1)
            yield return q / a;
        if (q != 0 && u / q is > 0 and < 1)
            yield return u / q;
    }
}
