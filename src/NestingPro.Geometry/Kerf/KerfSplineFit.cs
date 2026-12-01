using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;

namespace NestingPro.Geometry.Kerf;

internal static class KerfSplineFit
{
    public static Contour Restore(Guid id, ImmutableArray<PointMm> polygon, double toleranceMm, CancellationToken token)
    {
        // Clipper's points guide the offset. Fit native vectors only within a
        // pointwise error bound, and keep intentional sharp junctions.
        int count = polygon.Length;
        bool[] sharp = Enumerable.Range(0, count).Select(i =>
        {
            var incoming = Direction2.Between(polygon[(i + count - 1) % count], polygon[i]).Unit;
            var outgoing = Direction2.Between(polygon[i], polygon[(i + 1) % count]).Unit;
            return incoming.Dot(outgoing) < Math.Cos(Math.PI / 6);
        }).ToArray();
        int first = Math.Max(0, Array.IndexOf(sharp, true));
        PointMm[] ordered = Enumerable.Range(0, count + 1).Select(i => polygon[(first + i) % count]).ToArray();
        int[] anchors = Enumerable.Range(1, count - 1).Where(i => sharp[(first + i) % count])
            .Prepend(0).Append(count).ToArray();
        if (anchors.Length == 2)
            anchors = [0, count / 2, count];

        var segments = new List<CurveSegment>();
        for (int i = 1; i < anchors.Length; i++)
            Fit(anchors[i - 1], anchors[i]);
        return new Contour(id, true, segments);

        void Fit(int start, int end)
        {
            token.ThrowIfCancellationRequested();
            PointMm origin = ordered[start];
            PointMm destination = ordered[end];
            if (end - start == 1)
            {
                segments.Add(new LineSegment(origin, destination));
                return;
            }

            Direction2[] points = ordered[start..(end + 1)].Select(point => Direction2.Between(origin, point)).ToArray();
            double[] parameters = ChordParameters(points);
            Direction2 target = points[^1];
            double extent = Math.Max(Math.Abs(origin.X), Math.Abs(origin.Y)) + target.Length;
            double rounding = 32 * (Math.BitIncrement(extent) - extent);
            double toleranceSquared = Math.Pow(Math.Max(0, toleranceMm - rounding), 2);
            if (target.Length != 0 && FitsLine(points, parameters, target, toleranceSquared))
            {
                segments.Add(new LineSegment(origin, destination));
                return;
            }

            Direction2 incoming = Tangent(start, true);
            Direction2 outgoing = Tangent(end, false);
            if (TryControls(points, parameters, incoming, outgoing, out var control1, out var control2) &&
                FitsCurve(points, parameters, control1, control2, target, toleranceSquared))
            {
                segments.Add(new CubicBezier(origin, control1.From(origin), control2.From(origin), destination));
                return;
            }

            int middle = (start + end) / 2;
            Fit(start, middle);
            Fit(middle, end);
        }

        Direction2 Tangent(int index, bool fromStart)
        {
            int current = index % count;
            Direction2 incoming = Direction2.Between(ordered[(current + count - 1) % count], ordered[current]).Unit;
            Direction2 outgoing = Direction2.Between(ordered[current], ordered[current + 1]).Unit;
            if (sharp[(first + current) % count])
                return fromStart ? outgoing : incoming;
            return (incoming + outgoing).Unit;
        }
    }

    private static double[] ChordParameters(Direction2[] points)
    {
        var parameters = new double[points.Length];
        for (int i = 1; i < points.Length; i++)
            parameters[i] = parameters[i - 1] + (points[i] + -points[i - 1]).Length;
        double total = parameters[^1];
        for (int i = 1; i < parameters.Length; i++)
            parameters[i] /= total;
        return parameters;
    }

    private static bool FitsLine(Direction2[] points, double[] parameters, Direction2 end, double toleranceSquared)
    {
        for (int i = 1; i < points.Length - 1; i++)
        {
            Direction2 difference = points[i] + -(end * parameters[i]);
            if (difference.Dot(difference) > toleranceSquared)
                return false;
        }
        return true;
    }

    private static bool TryControls(Direction2[] points, double[] parameters, Direction2 incoming, Direction2 outgoing,
        out Direction2 first, out Direction2 second)
    {
        first = default;
        second = default;
        Direction2 end = points[^1];
        double c00 = 0, c01 = 0, c11 = 0, x0 = 0, x1 = 0;
        for (int i = 1; i < points.Length - 1; i++)
        {
            double t = parameters[i], u = 1 - t;
            double b1 = 3 * u * u * t, b2 = 3 * u * t * t;
            Direction2 a = incoming * b1, b = outgoing * -b2;
            Direction2 remainder = points[i] + -(end * (b2 + t * t * t));
            c00 += a.Dot(a);
            c01 += a.Dot(b);
            c11 += b.Dot(b);
            x0 += a.Dot(remainder);
            x1 += b.Dot(remainder);
        }
        double determinant = c00 * c11 - c01 * c01;
        if (!double.IsFinite(determinant) || determinant <= 1e-15)
            return false;

        double alpha = (c11 * x0 - c01 * x1) / determinant;
        double beta = (c00 * x1 - c01 * x0) / determinant;
        if (!(alpha > 0) || !(beta > 0))
            return false;
        first = incoming * alpha;
        second = end + -(outgoing * beta);
        return true;
    }

    private static bool FitsCurve(Direction2[] points, double[] parameters, Direction2 c1, Direction2 c2,
        Direction2 end, double toleranceSquared)
    {
        for (int i = 1; i < points.Length; i++)
        {
            double a = parameters[i - 1], b = parameters[i], duration = (b - a) / 3;
            (Direction2 p0, Direction2 d0) = Evaluate(a);
            (Direction2 p3, Direction2 d3) = Evaluate(b);
            var line = (points[i] + -points[i - 1]) * (1d / 3);

            // This difference is itself a cubic. Subdivision tightens its
            // convex-hull error bound without relying on sampled maxima.
            if (!WithinBound(p0 + -points[i - 1],
                p0 + d0 * duration + -(points[i - 1] + line),
                p3 + -(d3 * duration) + -(points[i] + -line),
                p3 + -points[i], 0))
                return false;
        }
        return true;

        bool Within(Direction2 error) => error.Dot(error) <= toleranceSquared;

        bool WithinBound(Direction2 a, Direction2 b, Direction2 c, Direction2 d, int depth)
        {
            if (!Within(a) || !Within(d))
                return false;
            if (Within(b) && Within(c))
                return true;
            if (depth == 6)
                return false;
            var ab = (a + b) * 0.5;
            var bc = (b + c) * 0.5;
            var cd = (c + d) * 0.5;
            var abc = (ab + bc) * 0.5;
            var bcd = (bc + cd) * 0.5;
            var middle = (abc + bcd) * 0.5;
            return WithinBound(a, ab, abc, middle, depth + 1) &&
                WithinBound(middle, bcd, cd, d, depth + 1);
        }

        (Direction2 Position, Direction2 Derivative) Evaluate(double t)
        {
            double u = 1 - t;
            Direction2 position = c1 * (3 * u * u * t) + c2 * (3 * u * t * t) + end * (t * t * t);
            Direction2 derivative = (c1 * (u * u) + (c2 + -c1) * (2 * u * t) + (end + -c2) * (t * t)) * 3;
            return (position, derivative);
        }
    }
}
