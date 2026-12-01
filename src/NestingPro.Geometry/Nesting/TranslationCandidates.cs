using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;

namespace NestingPro.Geometry.Nesting;

internal sealed class TranslationCandidates(GridBounds domain, int maximumCandidates, double tolerance, CancellationToken token)
{
    private readonly HashSet<Point64> seen = [];
    private readonly List<Point64> batch = [];
    public bool Truncated { get; private set; }

    public Point64[] PositiveArea(Paths64 feasible)
    {
        Path64 window = NestingPolygons.Box(domain);
        AddRing(window);
        Add(new Point64((domain.Left + domain.Right) / 2, (domain.Bottom + domain.Top) / 2));
        foreach (Path64 ring in feasible)
        {
            token.ThrowIfCancellationRequested();
            AddRing(ring);
            if (Truncated)
                break;
        }
        return TakeOrdered();
    }

    public Point64[] Boundaries(IReadOnlyList<Paths64> excluded)
    {
        var edges = new List<GridEdge>();
        int index = 0;
        AddEdges(NestingPolygons.Box(domain));
        foreach (Path64 ring in excluded.SelectMany(paths => paths))
        {
            token.ThrowIfCancellationRequested();
            if (!GridBounds.Around(ring).IsNear(domain, 0))
                continue;
            AddRing(ring);
            AddEdges(ring);
            if (Truncated)
                return TakeOrdered();
        }

        // Closed polygon clipping drops isolated feasible anchors and line
        // intervals. Keep intersection witnesses from the original constraints.
        GridEdge[] ordered = edges.OrderBy(edge => edge.Bounds.Left).ToArray();
        int examined = 0;
        for (int i = 0; i < ordered.Length && !Truncated; i++)
        {
            GridEdge a = ordered[i];
            for (int j = i + 1; j < ordered.Length && ordered[j].Bounds.Left <= a.Bounds.Right; j++)
            {
                token.ThrowIfCancellationRequested();
                if (++examined > maximumCandidates * 32)
                {
                    Truncated = true;
                    break;
                }

                GridEdge b = ordered[j];
                if (a.Path == b.Path || !a.Bounds.IsNear(b.Bounds, 0) ||
                    a.Contact(b) == EdgeContact.None)
                    continue;

                AddIntersection(a, b);
                if (Truncated)
                    break;
            }
        }

        return TakeOrdered();

        void AddEdges(Path64 path)
        {
            for (int i = 0; i < path.Count; i++)
            {
                var edge = new GridEdge(index, i, path.Count, path[i], path[(i + 1) % path.Count]);
                if (edge.A != edge.B && edge.Bounds.IsNear(domain, 0))
                    edges.Add(edge);
            }
            index++;
        }
    }

    public Point64[] Contacts(Footprint moving, IEnumerable<(Paths64 Boundary, long Margin)> contacts)
    {
        // Exact fits can vanish when the forbidden cells are regularized, even
        // at a hole's exact dimensions. Recover their vertex-alignment witnesses.
        Point64[] movingVertices = moving.Paths.SelectMany(path => path).Distinct().ToArray();
        int examined = 0;
        foreach (var (boundaries, margin) in contacts)
        foreach (Point64 stationary in boundaries.SelectMany(path => path))
        foreach (Point64 source in movingVertices)
        {
            token.ThrowIfCancellationRequested();
            if (Truncated || ++examined > maximumCandidates * 32)
            {
                Truncated = true;
                return TakeOrdered();
            }

            long x = stationary.X - source.X, y = stationary.Y - source.Y;
            if (x < domain.Left - margin || x > domain.Right + margin ||
                y < domain.Bottom - margin || y > domain.Top + margin)
                continue;

            Neighbors(new Point64(x, y), margin);
        }

        return TakeOrdered();
    }

    private void AddRing(Path64 ring)
    {
        for (int i = 0; i < ring.Count && !Truncated; i++)
        {
            token.ThrowIfCancellationRequested();
            Point64 a = ring[i], b = ring[(i + 1) % ring.Count];
            long nudge = Math.Max(1, NestingPolygons.Margin(tolerance / 4) + 1);
            Neighbors(a, 1);
            Neighbors(new Point64((a.X + b.X) / 2, (a.Y + b.Y) / 2), nudge);
        }
    }

    private void AddIntersection(GridEdge a, GridEdge b)
    {
        long dx = a.B.X - a.A.X, dy = a.B.Y - a.A.Y;
        long ex = b.B.X - b.A.X, ey = b.B.Y - b.A.Y;
        Int128 determinant = NestingPolygons.Cross(dx, dy, ex, ey);
        if (determinant == 0)
        {
            foreach (Point64 endpoint in new[] { a.A, a.B, b.A, b.B })
                if (Contains(a.Bounds, endpoint) && Contains(b.Bounds, endpoint))
                    Neighbors(endpoint, 1);
            return;
        }

        Int128 numerator = NestingPolygons.Cross(b.A.X - a.A.X, b.A.Y - a.A.Y, ex, ey);
        double t = (double)numerator / (double)determinant;
        Neighbors(new Point64((long)Math.Round(a.A.X + t * dx), (long)Math.Round(a.A.Y + t * dy)), 1);
    }

    private void Neighbors(Point64 center, long delta)
    {
        Add(center);
        if (delta == 0)
            return;
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            if (x != 0 || y != 0)
                Add(new Point64(center.X + x * delta, center.Y + y * delta));
    }

    private void Add(Point64 point)
    {
        if (!Contains(domain, point) || seen.Contains(point))
            return;
        if (seen.Count == maximumCandidates)
        {
            Truncated = true;
            return;
        }
        seen.Add(point);
        batch.Add(point);
    }

    private Point64[] TakeOrdered()
    {
        Point64[] ordered = batch.OrderBy(point => point.Y).ThenBy(point => point.X).ToArray();
        batch.Clear();
        return ordered;
    }

    private static bool Contains(GridBounds bounds, Point64 point) =>
        point.X >= bounds.Left && point.X <= bounds.Right && point.Y >= bounds.Bottom && point.Y <= bounds.Top;
}
