using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;

namespace NestingPro.Geometry.CornerRelief;

public enum TBoneDirection
{
    Automatic, AlongFirstEdge, AlongSecondEdge, AlongShortestEdge, AlongLongestEdge, ManualDirection
}

internal static class TBoneConstruction
{
    private const double ManualDirectionTolerance = Math.PI / 180 * 0.01;

    public static IEnumerable<(PointMm Center, bool AllowEntryAtNode, bool AllowExitAtNode)> Centers(
        DetectedCorner corner, Contour contour, double radius, TBoneDirection direction,
        double? manualDirectionDegrees, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Direction2 first = -corner.Incoming;
        Direction2 second = corner.Outgoing;
        switch (direction)
        {
            case TBoneDirection.AlongFirstEdge:
                return Candidates(true);
            case TBoneDirection.AlongSecondEdge:
                return Candidates(false);
            case TBoneDirection.ManualDirection:
                if (manualDirectionDegrees is not double degrees || !double.IsFinite(degrees))
                    return [];

                (double sin, double cos) = Math.SinCos(Math.IEEERemainder(degrees, 360) * Math.PI / 180);
                var manual = new Direction2(cos, sin);
                double firstAngle = AngleTo(manual, first);
                double secondAngle = AngleTo(manual, second);
                return Math.Min(firstAngle, secondAngle) <= ManualDirectionTolerance
                    ? Candidates(firstAngle <= secondAngle) : [];
            case TBoneDirection.Automatic:
            case TBoneDirection.AlongShortestEdge:
            case TBoneDirection.AlongLongestEdge:
                int index = corner.Node.Index;
                int previous = index == 0 ? contour.Segments.Length - 1 : index - 1;
                double firstLength = Length(contour.Id, contour.Segments[previous], token);
                double secondLength = Length(contour.Id, contour.Segments[index], token);
                bool firstChoice = direction == TBoneDirection.AlongShortestEdge
                    ? firstLength <= secondLength : firstLength >= secondLength;
                return Candidates(firstChoice, direction == TBoneDirection.Automatic);
            default:
                throw new ArgumentOutOfRangeException(nameof(direction));
        }

        IEnumerable<(PointMm Center, bool AllowEntryAtNode, bool AllowExitAtNode)> Candidates(
            bool firstChoice, bool allowFallback = false)
        {
            if (TryCenter(corner.Point, firstChoice ? first : second, radius, out PointMm center))
                yield return (center, !firstChoice, firstChoice);
            if (allowFallback && TryCenter(corner.Point, firstChoice ? second : first, radius, out center))
                yield return (center, firstChoice, !firstChoice);
        }
    }

    private static double AngleTo(Direction2 a, Direction2 b) => Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b)));

    private static bool TryCenter(PointMm point, Direction2 ray, double radius, out PointMm center)
    {
        double x = point.X + radius * ray.X;
        double y = point.Y + radius * ray.Y;
        if (Math.Abs(x) <= PointMm.CoordinateLimit && Math.Abs(y) <= PointMm.CoordinateLimit)
        {
            center = new PointMm(x, y);
            return true;
        }

        center = default;
        return false;
    }

    private static double Length(Guid contourId, CurveSegment segment, CancellationToken token)
    {
        if (segment is LineSegment)
            return Direction2.Between(segment.Start, segment.End).Length;

        // Compare the curved segments themselves. A chord can rank a bowed segment
        // below a straight neighbor even when its actual cut length is longer.
        var openPath = new Contour(contourId, false, [segment]);
        var points = BezierFlattener.Flatten(openPath, 0.001, token);
        double length = 0;
        for (int i = 1; i < points.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            length += Direction2.Between(points[i - 1], points[i]).Length;
        }
        return length;
    }
}
