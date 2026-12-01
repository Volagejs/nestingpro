using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;

namespace NestingPro.Geometry.CornerRelief;

internal static class SegmentTrim
{
    private static readonly int[] CubicCoefficients = [1, 3, 3, 1];
    private static readonly int[] SquaredCoefficients = [1, 6, 15, 20, 15, 6, 1];

    public static bool TryExitCircle(CurveSegment segment, bool fromStart, PointMm center, double radius,
        out double parameter, out PointMm intersection, bool allowNode = false)
    {
        parameter = 0;
        intersection = default;
        if (segment is not (CubicBezier or LineSegment))
            return false;

        PointMm origin = fromStart ? segment.Start : segment.End;
        PointMm end = fromStart ? segment.End : segment.Start;
        double extent = Math.Max(Math.Abs(origin.X), Math.Abs(origin.Y));
        double epsilon = Math.Max(Math.Max(1e-10, radius * 1e-10), 4 * (Math.BitIncrement(extent) - extent));
        Direction2 fromCenter = Direction2.Between(center, origin);
        bool atCircle = Math.Abs(fromCenter.Length - radius) <= epsilon;
        if (fromCenter.Length > radius + epsilon ||
            Direction2.Between(center, end).Length <= radius + epsilon)
            return false;

        double t;
        if (segment is LineSegment)
        {
            Direction2 chord = Direction2.Between(origin, end);
            double projection = fromCenter.Dot(chord.Unit);
            if (allowNode && atCircle && projection >= -epsilon)
            {
                parameter = fromStart ? 0 : 1;
                intersection = origin;
                return true;
            }
            double delta = projection * projection + (radius - fromCenter.Length) * (radius + fromCenter.Length);
            if (delta < 0)
                return false;
            t = (-projection + Math.Sqrt(delta)) / chord.Length;
        }
        else if (segment is CubicBezier cubic)
        {
            // The squared distance is a degree-six Bézier polynomial. A single
            // Bernstein sign variation certifies one interior exit. Tangencies and
            // multiple crossings are left unchanged.
            var controls = fromStart
                ? new[] { cubic.Start, cubic.Control1, cubic.Control2, cubic.End }
                : [cubic.End, cubic.Control2, cubic.Control1, cubic.Start];
            Direction2[] vectors = controls.Select(point => Direction2.Between(center, point) * (1 / radius)).ToArray();
            double[] coefficients = BernsteinSquaredDistance(vectors);
            if (atCircle)
                coefficients[0] = 0;
            if (allowNode && atCircle && coefficients.All(value => value >= 0))
            {
                parameter = fromStart ? 0 : 1;
                intersection = origin;
                return true;
            }
            int sign = 0;
            int changes = 0;
            foreach (double value in coefficients)
            {
                if (value == 0)
                    continue;
                int current = Math.Sign(value);
                if (sign == 0 && current > 0)
                    return false;
                if (sign != 0 && sign != current)
                    changes++;
                sign = current;
            }
            if (changes != 1 || sign != 1)
                return false;

            double low = 0, high = 1;
            for (int i = 0; i < 52; i++)
            {
                double middle = (low + high) / 2;
                PointMm position = Evaluate(segment, fromStart ? middle : 1 - middle);
                if (Direction2.Between(center, position).Length < radius)
                    low = middle;
                else
                    high = middle;
            }
            t = (low + high) / 2;
        }
        else
        {
            return false;
        }

        if (!double.IsFinite(t) || t <= 0 || t >= 1)
            return false;
        parameter = fromStart ? t : 1 - t;
        if (parameter <= 0 || parameter >= 1)
            return false;
        intersection = Evaluate(segment, parameter);
        return true;
    }

    private static double[] BernsteinSquaredDistance(Direction2[] points)
    {
        var values = new double[7];
        for (int i = 0; i < points.Length; i++)
        for (int j = 0; j < points.Length; j++)
            values[i + j] += points[i].Dot(points[j])
                * CubicCoefficients[i] * CubicCoefficients[j] / SquaredCoefficients[i + j];
        for (int i = 0; i < values.Length; i++)
            values[i] -= 1;
        return values;
    }

    public static CurveSegment Slice(CurveSegment segment, double start, double end, PointMm a, PointMm b)
    {
        if (start == 0 && end == 1)
            return segment;
        if (segment is LineSegment)
            return new LineSegment(a, b);

        var cubic = (CubicBezier)segment;
        if (end < 1)
            cubic = Split(cubic, end).First;
        if (start > 0)
            cubic = Split(cubic, start / end).Second;
        // Callers share the mathematically identical trim endpoints with the arc.
        // Fixing the endpoints avoids a floating point gap after two subdivisions.
        return new CubicBezier(a, cubic.Control1, cubic.Control2, b);
    }

    public static PointMm Evaluate(CurveSegment segment, double t) => segment is CubicBezier cubic
        ? Split(cubic, t).First.End
        : Mix(segment.Start, segment.End, t);

    public static (Direction2 First, Direction2 Second) Derivatives(CurveSegment segment, double t)
    {
        if (segment is not CubicBezier cubic)
            return (Direction2.Between(segment.Start, segment.End), default);

        double u = 1 - t;
        Direction2 a = Direction2.Between(cubic.Start, cubic.Control1);
        Direction2 b = Direction2.Between(cubic.Control1, cubic.Control2);
        Direction2 c = Direction2.Between(cubic.Control2, cubic.End);
        return (a * (3 * u * u) + b * (6 * u * t) + c * (3 * t * t),
            (b + -a) * (6 * u) + (c + -b) * (6 * t));
    }

    public static CurveSegment Reverse(CurveSegment segment) => segment is CubicBezier cubic
        ? new CubicBezier(cubic.End, cubic.Control2, cubic.Control1, cubic.Start)
        : new LineSegment(segment.End, segment.Start);

    public static bool TryIntersectRay(CurveSegment segment, PointMm origin, Direction2 ray,
        out double parameter, out PointMm intersection)
    {
        parameter = 0;
        intersection = default;
        PointMm[] controls = segment is CubicBezier cubic
            ? [cubic.Start, cubic.Control1, cubic.Control2, cubic.End] : [segment.Start, segment.End];
        double[] coefficients = controls.Select(point => ray.Cross(Direction2.Between(origin, point))).ToArray();
        if (coefficients[0] == 0 || coefficients[^1] == 0 ||
            Math.Sign(coefficients[0]) == Math.Sign(coefficients[^1]))
            return false;

        int lastSign = Math.Sign(coefficients[0]);
        int variations = 0;
        foreach (double coefficient in coefficients)
        {
            if (coefficient == 0)
                continue;
            int sign = Math.Sign(coefficient);
            if (sign != lastSign)
                variations++;
            lastSign = sign;
        }
        if (variations != 1)
            return false;

        double low = 0, high = 1;
        bool positive = coefficients[0] > 0;
        for (int i = 0; i < 52; i++)
        {
            double middle = (low + high) / 2;
            if ((ray.Cross(Direction2.Between(origin, Evaluate(segment, middle))) > 0) == positive)
                low = middle;
            else
                high = middle;
        }

        parameter = (low + high) / 2;
        intersection = Evaluate(segment, parameter);
        return parameter is > 0 and < 1 && ray.Dot(Direction2.Between(origin, intersection)) > 0;
    }

    private static (CubicBezier First, CubicBezier Second) Split(CubicBezier curve, double t)
    {
        PointMm p01 = Mix(curve.Start, curve.Control1, t);
        PointMm p12 = Mix(curve.Control1, curve.Control2, t);
        PointMm p23 = Mix(curve.Control2, curve.End, t);
        PointMm p012 = Mix(p01, p12, t);
        PointMm p123 = Mix(p12, p23, t);
        PointMm point = Mix(p012, p123, t);
        return (new CubicBezier(curve.Start, p01, p012, point), new CubicBezier(point, p123, p23, curve.End));
    }

    private static PointMm Mix(PointMm a, PointMm b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}
