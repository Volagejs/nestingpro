using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;

namespace NestingPro.Geometry.CornerRelief;

internal static class ChamferConstruction
{
    internal readonly record struct Fit(LineSegment Bevel, double EntryParameter, double ExitParameter,
        double DistanceA, double DistanceB, double AngleDegrees);

    public static bool TryFit(DetectedCorner corner, CurveSegment previous, CurveSegment next,
        ChamferMode mode, double distanceA, double distanceB, double angleDegrees, out Fit fit)
    {
        fit = default;
        if (!SegmentTrim.TryExitCircle(previous, false, corner.Point, distanceA, out double ta, out PointMm entry))
            return false;

        Direction2 tangent = SegmentTrim.Derivatives(previous, ta).First;
        if (tangent.Length <= 1e-12)
            return false;
        tangent = tangent.Unit;
        PointMm exit;
        double tb;
        if (mode == ChamferMode.DistanceAngle)
        {
            double angle = Math.CopySign(angleDegrees * Math.PI / 180, corner.SignedTurnDegrees);
            (double sin, double cos) = Math.SinCos(angle);
            Direction2 ray = tangent * cos + tangent.Left * sin;
            if (!SegmentTrim.TryIntersectRay(next, entry, ray, out tb, out exit))
                return false;
        }
        else if (!SegmentTrim.TryExitCircle(next, true, corner.Point, distanceB, out tb, out exit))
        {
            return false;
        }

        Direction2 bevel = Direction2.Between(entry, exit);
        if (bevel.Length <= 1e-10)
            return false;
        double actualAngle = Math.Atan2(Math.Abs(tangent.Cross(bevel)), tangent.Dot(bevel)) * 180 / Math.PI;
        if (mode == ChamferMode.DistanceAngle && Math.Abs(actualAngle - angleDegrees) > 1e-5)
            return false;
        fit = new Fit(new LineSegment(entry, exit), ta, tb,
            Direction2.Between(corner.Point, entry).Length, Direction2.Between(corner.Point, exit).Length, actualAngle);
        return true;
    }
}
