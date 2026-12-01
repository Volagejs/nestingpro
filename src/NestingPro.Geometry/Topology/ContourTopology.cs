using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;

namespace NestingPro.Geometry.Topology;

public enum GeometryIssueCode
{
    OpenContour, ZeroLengthEdge, RepeatedVertex, ZeroArea, SelfIntersection,
    CrossingContours, TouchingContours, OverlappingEdges, DuplicateContour, AmbiguousCurveClearance,
    RedundantFillBoundary
}

public sealed record GeometryIssue(GeometryIssueCode Code, Guid ContourId, Guid? OtherContourId = null);
public enum BoundaryRole { Outer, Hole, Redundant }

public sealed record TopologyBoundary(Contour Source, Guid? ParentId, int Depth, BoundaryRole Role);
public sealed record TopologyResult(
    ImmutableArray<TopologyBoundary> Boundaries, ImmutableArray<GeometryIssue> Issues);

public static class ContourTopology
{
    public static TopologyResult Analyze(
        IEnumerable<Contour> contours, ContourFillRule fillRule, double toleranceMm,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contours);
        if (!Enum.IsDefined(fillRule))
            throw new ArgumentOutOfRangeException(nameof(fillRule));
        if (!double.IsFinite(toleranceMm) || toleranceMm < BezierFlattener.MinimumToleranceMm ||
            toleranceMm > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(toleranceMm));

        var issues = new List<GeometryIssue>();
        var seen = new HashSet<Guid>();
        var rings = new List<Ring>();
        foreach (Contour contour in contours)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!seen.Add(contour.Id))
                throw new ArgumentException("Contour identifiers must be unique.", nameof(contours));

            if (!contour.IsClosed)
            {
                issues.Add(new GeometryIssue(GeometryIssueCode.OpenContour, contour.Id));
                continue;
            }

            Path64 path = PolygonGrid.ToPath(BezierFlattener.Flatten(contour, toleranceMm, cancellationToken));
            bool zeroLength = false;
            var vertices = new HashSet<Point64>();
            bool repeated = false;
            for (int i = 0; i < path.Count; i++)
            {
                zeroLength |= path[i] == path[(i + 1) % path.Count];
                repeated |= !vertices.Add(path[i]);
            }

            if (zeroLength)
                issues.Add(new GeometryIssue(GeometryIssueCode.ZeroLengthEdge, contour.Id));
            if (repeated)
                issues.Add(new GeometryIssue(GeometryIssueCode.RepeatedVertex, contour.Id));

            Int128 area = PolygonGrid.SignedTwiceArea(path);
            if (vertices.Count < 3 || area == 0)
                issues.Add(new GeometryIssue(GeometryIssueCode.ZeroArea, contour.Id));

            if (!zeroLength && !repeated && vertices.Count >= 3)
                rings.Add(new Ring(contour, path, area));
        }

        FindBoundaryIssues(rings, toleranceMm, issues, cancellationToken);
        if (issues.Any(issue => issue.Code != GeometryIssueCode.OpenContour))
            return new TopologyResult([], issues.ToImmutableArray());

        // Largest first ensures that every candidate parent has already been classified.
        Ring[] ordered = rings.OrderByDescending(ring => Int128.Abs(ring.Area)).ToArray();
        var index = new RingIndex(ordered, cancellationToken);
        var boundaries = new List<TopologyBoundary>(ordered.Length);
        foreach (Ring ring in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Ring? parent = index.FindParent(ring);
            ring.Depth = parent is null ? 0 : parent.Depth + 1;
            int outsideWinding = parent?.Winding ?? 0;
            ring.Winding = outsideWinding + Int128.Sign(ring.Area);
            BoundaryRole role = fillRule == ContourFillRule.EvenOdd
                ? ring.Depth % 2 == 0 ? BoundaryRole.Outer : BoundaryRole.Hole
                : ClassifyWinding(outsideWinding, ring.Winding);
            if (role == BoundaryRole.Redundant)
                issues.Add(new GeometryIssue(GeometryIssueCode.RedundantFillBoundary, ring.Source.Id));

            boundaries.Add(new TopologyBoundary(ring.Source, parent?.Source.Id, ring.Depth, role));
        }

        return new TopologyResult(boundaries.ToImmutableArray(), issues.ToImmutableArray());
    }

    private static BoundaryRole ClassifyWinding(int outside, int inside)
    {
        if (outside == 0)
            return BoundaryRole.Outer;
        return inside == 0 ? BoundaryRole.Hole : BoundaryRole.Redundant;
    }

    private static void FindBoundaryIssues(
        List<Ring> rings, double toleranceMm, List<GeometryIssue> issues, CancellationToken cancellationToken)
    {
        var edges = new List<GridEdge>();
        for (int ringIndex = 0; ringIndex < rings.Count; ringIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Path64 path = rings[ringIndex].Path;
            for (int i = 0; i < path.Count; i++)
                edges.Add(new GridEdge(ringIndex, i, path.Count, path[i], path[(i + 1) % path.Count]));
        }

        bool hasCurves = rings.Any(ring => ring.HasBezier);
        double clearanceMm = 2 * toleranceMm + 2 / PolygonGrid.Scale;
        long clearanceGrid = hasCurves ? (long)Math.Ceiling(clearanceMm * PolygonGrid.Scale) : 0;
        var reported = new HashSet<(GeometryIssueCode Code, int First, int Second)>();
        GridEdge[] ordered = edges.OrderBy(edge => edge.Bounds.Left).ToArray();
        for (int i = 0; i < ordered.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GridEdge first = ordered[i];
            for (int j = i + 1; j < ordered.Length; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                GridEdge second = ordered[j];
                if (second.Bounds.Left > first.Bounds.Right + clearanceGrid)
                    break;

                bool differentRings = first.Path != second.Path;
                bool needsClearance = differentRings && (rings[first.Path].HasBezier || rings[second.Path].HasBezier);
                long margin = needsClearance ? clearanceGrid : 0;
                if (second.Bounds.Left > first.Bounds.Right + margin ||
                    second.Bounds.Bottom > first.Bounds.Top + margin ||
                    first.Bounds.Bottom > second.Bounds.Top + margin)
                    continue;

                EdgeContact contact = first.Contact(second);
                if (contact == EdgeContact.Touch && first.IsAdjacent(second))
                    continue;

                GeometryIssueCode? code = contact switch
                {
                    EdgeContact.None when needsClearance && WithinClearance(first, second, clearanceMm)
                        => GeometryIssueCode.AmbiguousCurveClearance,
                    EdgeContact.None => null,
                    EdgeContact.Overlap => GeometryIssueCode.OverlappingEdges,
                    _ when !differentRings => GeometryIssueCode.SelfIntersection,
                    EdgeContact.Cross => GeometryIssueCode.CrossingContours,
                    _ => GeometryIssueCode.TouchingContours
                };
                if (code is not GeometryIssueCode issueCode)
                    continue;

                int low = Math.Min(first.Path, second.Path);
                int high = Math.Max(first.Path, second.Path);
                if (!reported.Add((issueCode, low, high)))
                    continue;

                if (issueCode == GeometryIssueCode.OverlappingEdges && differentRings &&
                    SameBoundary(rings[low].Path, rings[high].Path, cancellationToken))
                    issueCode = GeometryIssueCode.DuplicateContour;

                issues.Add(new GeometryIssue(issueCode, rings[low].Source.Id,
                    differentRings ? rings[high].Source.Id : null));
            }
        }
    }

    private static bool SameBoundary(Path64 first, Path64 second, CancellationToken cancellationToken)
    {
        if (first.Count != second.Count)
            return false;
        int start = second.IndexOf(first[0]);
        if (start < 0)
            return false;
        int count = first.Count;
        int direction = second[(start + 1) % count] == first[1] ? 1 : -1;
        for (int i = 1; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (first[i] != second[(start + direction * i + count) % count])
                return false;
        }
        return true;
    }

    private static bool WithinClearance(GridEdge first, GridEdge second, double clearanceMm)
    {
        PointMm a = PolygonGrid.FromGrid(first.A);
        PointMm b = PolygonGrid.FromGrid(first.B);
        PointMm c = PolygonGrid.FromGrid(second.A);
        PointMm d = PolygonGrid.FromGrid(second.B);
        double square = clearanceMm * clearanceMm;
        return BezierFlattener.DistanceSquared(a, c, d) <= square ||
            BezierFlattener.DistanceSquared(b, c, d) <= square ||
            BezierFlattener.DistanceSquared(c, a, b) <= square ||
            BezierFlattener.DistanceSquared(d, a, b) <= square;
    }

    private sealed class Ring(Contour source, Path64 path, Int128 area)
    {
        public Contour Source { get; } = source;
        public Path64 Path { get; } = path;
        public Int128 Area { get; } = area;
        public GridBounds Bounds { get; } = GridBounds.Around(path);
        public bool HasBezier { get; } = source.Segments.Any(segment => segment is CubicBezier);
        public int Depth { get; set; }
        public int Winding { get; set; }
    }

    private sealed class RingIndex
    {
        private readonly Ring[] items;
        private readonly CancellationToken cancellationToken;
        private readonly Node? root;

        public RingIndex(Ring[] rings, CancellationToken cancellationToken)
        {
            items = (Ring[])rings.Clone();
            this.cancellationToken = cancellationToken;
            root = items.Length == 0 ? null : Build(0, items.Length);
        }

        public Ring? FindParent(Ring child) =>
            root is null ? null : Search(root, child, null);

        private Node Build(int start, int count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GridBounds bounds = items[start].Bounds;
            for (int i = start + 1; i < start + count; i++)
                bounds = bounds.Union(items[i].Bounds);

            if (count <= 8)
                return new Node(bounds, start, count, null, null);

            bool splitByX = bounds.Right - bounds.Left >= bounds.Top - bounds.Bottom;
            var comparer = Comparer<Ring>.Create((a, b) => splitByX
                ? (a.Bounds.Left + a.Bounds.Right).CompareTo(b.Bounds.Left + b.Bounds.Right)
                : (a.Bounds.Bottom + a.Bounds.Top).CompareTo(b.Bounds.Bottom + b.Bounds.Top));
            Array.Sort(items, start, count, comparer);
            int half = count / 2;
            return new Node(bounds, start, count, Build(start, half), Build(start + half, count - half));
        }

        private Ring? Search(Node node, Ring child, Ring? best)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!node.Bounds.Encloses(child.Bounds))
                return best;
            if (node.Left is not null && node.Right is not null)
                return Search(node.Right, child, Search(node.Left, child, best));

            Int128 childArea = Int128.Abs(child.Area);
            for (int i = node.Start; i < node.Start + node.Count; i++)
            {
                Ring candidate = items[i];
                Int128 area = Int128.Abs(candidate.Area);
                if (area > childArea && (best is null || area < Int128.Abs(best.Area)) &&
                    candidate.Bounds.Encloses(child.Bounds) &&
                    PolygonOperations.Locate(child.Path[0], candidate.Path) == PolygonLocation.Inside)
                    best = candidate;
            }
            return best;
        }

        private sealed record Node(GridBounds Bounds, int Start, int Count, Node? Left, Node? Right);
    }
}
