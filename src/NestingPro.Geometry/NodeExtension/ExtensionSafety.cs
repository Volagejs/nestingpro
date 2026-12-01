using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Topology;

namespace NestingPro.Geometry.NodeExtension;

internal sealed class ExtensionSafety
{
    private readonly PartGeometry nominal;
    private readonly Region? sheet;
    private readonly Region[] obstacles;
    private readonly Region? keptNominal;
    private readonly double tolerance;
    private readonly CancellationToken token;
    private readonly Dictionary<Guid, Polyline> leads = new();

    public ExtensionSafety(PartGeometry nominal, PartGeometry? sheet, ImmutableArray<PartGeometry> obstacles,
        double tolerance, CancellationToken token, PartGeometry? keptNominal = null)
    {
        this.nominal = nominal;
        this.tolerance = tolerance;
        this.token = token;
        this.sheet = sheet is null ? null : ReadRegion(sheet);
        this.obstacles = obstacles.Select(geometry => ReadRegion(geometry)).ToArray();
        this.keptNominal = keptNominal is null ? null : ReadRegion(keptNominal);
    }

    public bool InOwnWaste(ExtensionPath extension)
    {
        Polyline lead = ReadLead(extension);
        PointMm anchor = Attachment(extension);
        Point64 attachment = PolygonGrid.ToGrid(anchor);
        Region owner = ReadRegion(nominal, extension.Anchor, anchor);
        if (keptNominal is not null && (!Located(lead, keptNominal, PolygonLocation.Outside) ||
            TooClose(lead, keptNominal.Boundaries, 0, null)))
            return false;
        if (!Located(lead, owner, PolygonLocation.Outside, attachment))
            return false;
        return !TooClose(lead, owner.Boundaries, 0, attachment, AttachmentSupports(extension, anchor));
    }

    private HashSet<(Point64 A, Point64 B)> AttachmentSupports(ExtensionPath extension, PointMm anchor)
    {
        Contour outline = nominal.OuterContours.Concat(nominal.InnerContours)
            .Single(contour => contour.Id == extension.Anchor.ContourId);
        var supports = new HashSet<(Point64, Point64)>();
        if (extension.ArcCenter is null)
            return supports;

        bool hole = nominal.InnerContours.Any(contour => contour.Id == outline.Id);
        var polygon = BezierFlattener.Flatten(outline, tolerance, token);
        bool materialLeft = (PolygonOperations.SignedArea(polygon) > 0) ^ hole;
        int index = extension.Anchor.SegmentIndex;
        int count = outline.Segments.Length;
        double t = extension.Anchor.Parameter;
        if (t < 1)
            AddIfSupporting(outline.Segments[index], anchor, outline.Segments[index].End);
        if (t > 0)
            AddIfSupporting(outline.Segments[index], outline.Segments[index].Start, anchor);
        if (t == 0)
        {
            CurveSegment previous = outline.Segments[(index + count - 1) % count];
            AddIfSupporting(previous, previous.Start, anchor);
        }
        if (t == 1)
        {
            CurveSegment next = outline.Segments[(index + 1) % count];
            AddIfSupporting(next, anchor, next.End);
        }
        return supports;

        void AddIfSupporting(CurveSegment segment, PointMm from, PointMm to)
        {
            if (segment is not LineSegment || from == to)
                return;
            Direction2 left = Direction2.Between(segment.Start, segment.End).Unit.Left;
            Direction2 waste = materialLeft ? -left : left;
            if (Direction2.Between(anchor, extension.ArcCenter.Value).Dot(waste) <= 0)
                return;

            // A tangent circular entrance approaches its supporting straight
            // edge with quadratically vanishing clearance. Prove the Bézier
            // controls stay on the waste side so this approach stays valid.
            double magnitude = Math.Max(Math.Abs(anchor.X), Math.Abs(anchor.Y));
            double epsilon = Math.Max(1e-10, (Math.BitIncrement(magnitude) - magnitude) * 8);
            int length = extension.Path.Segments.Length;
            for (int i = 0; i < length; i++)
            {
                var cubic = (CubicBezier)extension.Path.Segments[i];
                bool startAttachment = extension.End == ExtensionEnd.End && i == 0;
                bool endAttachment = extension.End == ExtensionEnd.Start && i == length - 1;
                if ((!startAttachment && (!StrictlyWaste(cubic.Start) || !StrictlyWaste(cubic.Control1))) ||
                    (!endAttachment && (!StrictlyWaste(cubic.End) || !StrictlyWaste(cubic.Control2))) ||
                    (startAttachment && SignedDistance(cubic.Control1) < -epsilon) ||
                    (endAttachment && SignedDistance(cubic.Control2) < -epsilon))
                    return;
            }
            supports.Add((PolygonGrid.ToGrid(from), PolygonGrid.ToGrid(to)));

            bool StrictlyWaste(PointMm point) => SignedDistance(point) > epsilon;
            double SignedDistance(PointMm point) => Direction2.Between(anchor, point).Dot(waste);
        }
    }

    public bool InUsableSheet(ExtensionPath extension, double margin)
    {
        if (sheet is null)
            return true;
        Polyline lead = ReadLead(extension);
        return Located(lead, sheet, PolygonLocation.Inside) && !TooClose(lead, sheet.Boundaries, margin, null);
    }

    public bool AwayFromOtherParts(ExtensionPath extension, double margin)
    {
        Polyline lead = ReadLead(extension);
        return obstacles.All(obstacle => Located(lead, obstacle, PolygonLocation.Outside) &&
            !TooClose(lead, obstacle.Boundaries, margin, null));
    }

    public bool LeadsIntersect(ExtensionPath first, ExtensionPath second)
    {
        PointMm start = Attachment(first), end = Attachment(second);
        Point64? common = first.Anchor.ContourId == second.Anchor.ContourId && start == end
            ? PolygonGrid.ToGrid(start) : null;
        return TooClose(ReadLead(first), [ReadLead(second)], 0, common);
    }

    private Polyline ReadLead(ExtensionPath extension)
    {
        if (!leads.TryGetValue(extension.Path.Id, out Polyline? line))
        {
            line = ReadPolyline(extension.Path);
            leads.Add(extension.Path.Id, line);
        }
        return line;
    }

    private Region ReadRegion(PartGeometry geometry, ToolpathAnchor? anchor = null, PointMm attachment = default)
    {
        var bounds = new List<Polyline>();
        var paths = new List<Path64>();
        foreach (Contour original in geometry.OuterContours.Concat(geometry.InnerContours))
        {
            token.ThrowIfCancellationRequested();
            Contour contour = original;
            if (anchor is { Parameter: > 0 and < 1 } node && node.ContourId == original.Id)
            {
                CurveSegment segment = original.Segments[node.SegmentIndex];
                var segments = contour.Segments.ToBuilder();
                segments[node.SegmentIndex] = SegmentTrim.Slice(segment, 0, node.Parameter, segment.Start, attachment);
                segments.Insert(node.SegmentIndex + 1, SegmentTrim.Slice(segment, node.Parameter, 1, attachment, segment.End));
                contour = new Contour(original.Id, true, segments);
            }
            Polyline boundary = ReadPolyline(contour);
            bounds.Add(boundary);
            var path = new Path64(boundary.Points);
            path.RemoveAt(path.Count - 1);
            paths.Add(path);
        }
        return new Region(bounds.ToArray(), paths.ToArray());
    }

    private Polyline ReadPolyline(Contour contour)
    {
        var points = new List<Point64>();
        foreach (PointMm point in BezierFlattener.Flatten(contour, tolerance, token))
        {
            Point64 grid = PolygonGrid.ToGrid(point);
            if (points.Count == 0 || points[^1] != grid)
                points.Add(grid);
        }
        if (points.Count < (contour.IsClosed ? 4 : 2))
            throw new InvalidOperationException("The toolpath or region collapsed at calculation precision.");

        var edges = new GridEdge[points.Count - 1];
        for (int i = 0; i < edges.Length; i++)
            edges[i] = new GridEdge(0, i, edges.Length, points[i], points[i + 1]);
        GridBounds bounds = GridBounds.Around(new Path64(points));
        double error = contour.Segments.Any(segment => segment is CubicBezier) ? tolerance : 0;
        return new Polyline(points.ToArray(), edges, bounds, error);
    }

    private bool Located(Polyline path, Region region, PolygonLocation location, Point64? attachment = null)
    {
        // With every boundary crossing rejected separately, each edge can only
        // stay in one region. Interior samples also catch an edge whose endpoints
        // touch the same boundary (for example, a lead lying along it).
        foreach (Point64 point in path.Points)
        {
            token.ThrowIfCancellationRequested();
            if (point != attachment && Locate(region, point) != location)
                return false;
        }
        foreach (GridEdge edge in path.Edges)
        {
            token.ThrowIfCancellationRequested();
            // Endpoints one grid unit apart were already classified.
            Point64 midpoint = new((edge.A.X + edge.B.X) / 2, (edge.A.Y + edge.B.Y) / 2);
            if (midpoint != edge.A && midpoint != edge.B && Locate(region, midpoint) != location)
                return false;
        }
        return true;
    }

    private static PolygonLocation Locate(Region region, Point64 point)
    {
        bool inside = false;
        foreach (Path64 path in region.Paths)
        {
            PolygonLocation location = PolygonOperations.Locate(point, path);
            if (location == PolygonLocation.Boundary)
                return location;
            if (location == PolygonLocation.Inside)
                inside = !inside;
        }
        return inside ? PolygonLocation.Inside : PolygonLocation.Outside;
    }

    private bool TooClose(Polyline path, IEnumerable<Polyline> boundaries, double margin, Point64? attachment,
        HashSet<(Point64 A, Point64 B)>? attachmentSupports = null)
    {
        foreach (Polyline boundary in boundaries)
        {
            double threshold = margin + path.ErrorMm + boundary.ErrorMm + 2 / PolygonGrid.Scale;
            if (!path.Bounds.IsNear(boundary.Bounds, threshold))
                continue;
            foreach (GridEdge a in path.Edges)
            foreach (GridEdge b in boundary.Edges)
            {
                token.ThrowIfCancellationRequested();
                if (attachmentSupports?.Contains((b.A, b.B)) == true)
                    continue;
                if (!a.Bounds.IsNear(b.Bounds, threshold))
                    continue;

                EdgeContact contact = a.Bounds.IsNear(b.Bounds, 0) ? a.Contact(b) : EdgeContact.None;
                // A single shared endpoint is intentional. Overlap, crossing and
                // contact anywhere else are rejected even at zero clearance.
                if (contact == EdgeContact.Touch && attachment is Point64 node &&
                    (a.A == node || a.B == node) && (b.A == node || b.B == node))
                    continue;
                if (contact != EdgeContact.None || DistanceSquared(a, b) <= threshold * threshold)
                    return true;
            }
        }
        return false;
    }

    private static double DistanceSquared(GridEdge a, GridEdge b)
    {
        PointMm p = PolygonGrid.FromGrid(a.A), q = PolygonGrid.FromGrid(a.B);
        PointMm r = PolygonGrid.FromGrid(b.A), s = PolygonGrid.FromGrid(b.B);
        return Math.Min(Math.Min(BezierFlattener.DistanceSquared(p, r, s), BezierFlattener.DistanceSquared(q, r, s)),
            Math.Min(BezierFlattener.DistanceSquared(r, p, q), BezierFlattener.DistanceSquared(s, p, q)));
    }

    private static PointMm Attachment(ExtensionPath extension) => extension.End == ExtensionEnd.Start
        ? extension.Path.Segments[^1].End : extension.Path.Segments[0].Start;

    private sealed record Polyline(Point64[] Points, GridEdge[] Edges, GridBounds Bounds, double ErrorMm);
    private sealed record Region(Polyline[] Boundaries, Path64[] Paths);
}
