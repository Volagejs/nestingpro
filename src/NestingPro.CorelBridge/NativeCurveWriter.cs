using System.Collections.Immutable;
using NestingPro.Core;

namespace NestingPro.CorelBridge;

internal static class NativeCurveWriter
{
    // CorelDRAW 2021 stores vector coordinates on a 0.0001 mm grid.
    public const double CoordinateStepMm = 0.0001;
    public static object Prepare(object application, object document, ImmutableArray<Contour> contours, double scale)
    {
        dynamic curve = ((dynamic)application).CreateCurve((dynamic)document);
        foreach (Contour contour in contours)
        {
            PointMm start = contour.Segments[0].Start;
            dynamic path = curve.CreateSubPath(start.X / scale, start.Y / scale);
            for (int i = 0; i < contour.Segments.Length; i++)
            {
                CurveSegment segment = contour.Segments[i];
                if (segment is CubicBezier cubic)
                    path.AppendCurveSegment2(cubic.End.X / scale, cubic.End.Y / scale, cubic.Control1.X / scale,
                        cubic.Control1.Y / scale, cubic.Control2.X / scale, cubic.Control2.Y / scale, false);
                else if (segment is LineSegment)
                {
                    if (!contour.IsClosed || i != contour.Segments.Length - 1)
                        path.AppendLineSegment(segment.End.X / scale, segment.End.Y / scale, false);
                }
                else
                    throw new ArgumentException("Unsupported native vector segment.", nameof(contours));
            }
            if (contour.IsClosed)
                path.Closed = true;
        }
        return (object)curve;
    }

    public static ImmutableArray<Contour> Transform(IEnumerable<Contour> contours, RigidTransform transform, PointMm offset)
    {
        return contours.Select(contour => new Contour(contour.Id, contour.IsClosed, contour.Segments.Select(segment => segment switch
        {
            LineSegment line => (CurveSegment)new LineSegment(Map(line.Start), Map(line.End)),
            CubicBezier curve => new CubicBezier(Map(curve.Start), Map(curve.Control1), Map(curve.Control2), Map(curve.End)),
            _ => throw new ArgumentException("Unsupported vector segment.", nameof(contours))
        }), contour.ProtectedCornerNodes)).ToImmutableArray();

        PointMm Map(PointMm point)
        {
            PointMm world = transform.Apply(point);
            return new PointMm(world.X + offset.X, world.Y + offset.Y);
        }
    }

    public static bool Matches(ImmutableArray<Contour> expected, ImmutableArray<Contour> actual,
        double tolerance = CoordinateStepMm / 2 + 1e-8)
    {
        if (expected.Length != actual.Length)
            return false;
        for (int path = 0; path < expected.Length; path++)
        {
            Contour a = expected[path], b = actual[path];
            if (a.IsClosed != b.IsClosed || a.Segments.Length != b.Segments.Length)
                return false;
            if (a.IsClosed)
            {
                bool same = false;
                for (int start = 0; !same && start < b.Segments.Length; start++)
                    if (SameSegment(a.Segments[0], b.Segments[start]))
                        same = a.Segments.Select((segment, i) => SameSegment(segment, b.Segments[(i + start) % b.Segments.Length])).All(x => x);
                if (!same)
                    return false;
            }
            else if (!a.Segments.Zip(b.Segments).All(pair => SameSegment(pair.First, pair.Second)))
                return false;
        }
        return true;

        bool SameSegment(CurveSegment a, CurveSegment b) => a.GetType() == b.GetType() &&
            Near(a.Start, b.Start) && Near(a.End, b.End) &&
            (a is not CubicBezier x || b is CubicBezier y && Near(x.Control1, y.Control1) && Near(x.Control2, y.Control2));
        bool Near(PointMm a, PointMm b) => Math.Abs(a.X - b.X) <= tolerance && Math.Abs(a.Y - b.Y) <= tolerance;
    }
}
