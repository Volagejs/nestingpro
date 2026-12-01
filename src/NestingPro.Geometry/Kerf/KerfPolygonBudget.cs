using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;

namespace NestingPro.Geometry.Kerf;

internal static class KerfPolygonBudget
{
    public static double Estimate(IReadOnlyList<PointMm> closedLoop, double radius, double arcTolerance,
        CancellationToken token)
    {
        // The maximum chord angle follows from the circle's sagitta. Count
        // every turn as a round join to bound offset allocation before Clipper.
        int count = closedLoop[0] == closedLoop[^1] ? closedLoop.Count - 1 : closedLoop.Count;
        double chordAngle = 4 * Math.Asin(Math.Sqrt(Math.Min(1, arcTolerance / (2 * radius))));
        double total = 0;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            Direction2 before = Direction2.Between(closedLoop[(i + count - 1) % count], closedLoop[i]);
            Direction2 after = Direction2.Between(closedLoop[i], closedLoop[(i + 1) % count]);
            double turn = Math.Atan2(Math.Abs(before.Cross(after)), before.Dot(after));
            total += 3 + Math.Ceiling(turn / chordAngle);
            if (total > BezierFlattener.DefaultVertexLimit)
                break;
        }
        return total;
    }
}
