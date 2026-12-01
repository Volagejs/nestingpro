using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;

namespace NestingPro.Geometry.CornerRelief;

internal sealed class WebClearance
{
    private readonly double tolerance;
    private readonly double minimumWeb;
    private readonly CancellationToken token;
    private readonly Boundary[] source;
    private readonly List<Boundary> acceptedArcs = [];

    public WebClearance(IEnumerable<Contour> contours, double tolerance, double minimumWeb, CancellationToken token)
    {
        this.tolerance = tolerance;
        this.minimumWeb = minimumWeb;
        this.token = token;
        source = contours.SelectMany(contour => contour.Segments.Select((segment, index) =>
            Approximate(contour.Id, index, [segment]))).ToArray();
    }

    public bool TryAdd(AppliedCorner relief, int segmentCount)
    {
        int previous = (relief.Node.Index + segmentCount - 1) % segmentCount;
        Boundary arc = Approximate(relief.Node.ContourId, relief.Node.Index, relief.Replacement, relief.MaxCurveErrorMm);
        foreach (Boundary boundary in source.Concat(acceptedArcs))
        {
            token.ThrowIfCancellationRequested();
            if (!boundary.IsRelief && arc.ContourId == boundary.ContourId &&
                (boundary.Index == relief.Node.Index || boundary.Index == previous))
                continue;

            double distance = minimumWeb + arc.ErrorMm + boundary.ErrorMm + 2 / PolygonGrid.Scale;
            if (!arc.Bounds.IsNear(boundary.Bounds, distance))
                continue;

            if (TooClose(arc.Edges, boundary.Edges, distance))
                return false;
        }

        acceptedArcs.Add(arc);
        return true;
    }

    private Boundary Approximate(Guid id, int index, IEnumerable<CurveSegment> segments, double? radiusError = null)
    {
        var path = new Contour(id, false, segments);
        Point64[] points = BezierFlattener.Flatten(path, tolerance, token).Select(PolygonGrid.ToGrid).ToArray();
        GridEdge[] edges = Enumerable.Range(1, points.Length - 1)
            .Select(i => new GridEdge(0, i - 1, int.MaxValue, points[i - 1], points[i])).ToArray();
        GridBounds bounds = edges.Select(edge => edge.Bounds).Aggregate((a, b) => a.Union(b));
        double error = path.Segments.Any(segment => segment is CubicBezier) ? tolerance + (radiusError ?? 0) : 0;
        return new Boundary(id, index, bounds, edges, error, radiusError.HasValue);
    }

    private bool TooClose(GridEdge[] a, GridEdge[] b, double distance)
    {
        double squared = distance * distance;
        foreach (GridEdge first in a)
        foreach (GridEdge second in b)
        {
            token.ThrowIfCancellationRequested();
            if (!first.Bounds.IsNear(second.Bounds, distance))
                continue;
            if (first.Bounds.IsNear(second.Bounds, 0) && first.Contact(second) != EdgeContact.None)
                return true;

            PointMm p = PolygonGrid.FromGrid(first.A), q = PolygonGrid.FromGrid(first.B);
            PointMm r = PolygonGrid.FromGrid(second.A), s = PolygonGrid.FromGrid(second.B);
            if (BezierFlattener.DistanceSquared(p, r, s) < squared || BezierFlattener.DistanceSquared(q, r, s) < squared ||
                BezierFlattener.DistanceSquared(r, p, q) < squared || BezierFlattener.DistanceSquared(s, p, q) < squared)
                return true;
        }
        return false;
    }

    private sealed record Boundary(Guid ContourId, int Index, GridBounds Bounds,
        GridEdge[] Edges, double ErrorMm, bool IsRelief);
}
