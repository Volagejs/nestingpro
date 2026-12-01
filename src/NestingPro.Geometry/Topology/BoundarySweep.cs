using Clipper2Lib;

namespace NestingPro.Geometry.Topology;

internal readonly record struct GridBounds(long Left, long Bottom, long Right, long Top)
{
    public static GridBounds Between(Point64 a, Point64 b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    public static GridBounds Around(Path64 path) =>
        new(path.Min(p => p.X), path.Min(p => p.Y), path.Max(p => p.X), path.Max(p => p.Y));

    public bool Encloses(GridBounds other) =>
        Left <= other.Left && Bottom <= other.Bottom && Right >= other.Right && Top >= other.Top;

    public GridBounds Union(GridBounds other) =>
        new(Math.Min(Left, other.Left), Math.Min(Bottom, other.Bottom),
            Math.Max(Right, other.Right), Math.Max(Top, other.Top));

    public bool IsNear(GridBounds other, double marginMm)
    {
        double margin = marginMm * PolygonGrid.Scale;
        return Left <= other.Right + margin && other.Left <= Right + margin &&
            Bottom <= other.Top + margin && other.Bottom <= Top + margin;
    }
}

internal enum EdgeContact { None, Touch, Cross, Overlap }

internal readonly record struct GridEdge(int Path, int Index, int PathLength, Point64 A, Point64 B)
{
    public GridBounds Bounds { get; } = GridBounds.Between(A, B);

    public bool IsAdjacent(GridEdge other)
    {
        int distance = Math.Abs(Index - other.Index);
        return Path == other.Path && (distance == 1 || distance == PathLength - 1);
    }

    public EdgeContact Contact(GridEdge other)
    {
        int ab1 = Orientation(A, B, other.A);
        int ab2 = Orientation(A, B, other.B);
        int cd1 = Orientation(other.A, other.B, A);
        int cd2 = Orientation(other.A, other.B, B);

        if (ab1 * ab2 < 0 && cd1 * cd2 < 0)
            return EdgeContact.Cross;

        if (ab1 == 0 && ab2 == 0 && cd1 == 0 && cd2 == 0)
        {
            GridBounds bounds = other.Bounds;
            bool positive = Math.Min(Bounds.Right, bounds.Right) > Math.Max(Bounds.Left, bounds.Left)
                || Math.Min(Bounds.Top, bounds.Top) > Math.Max(Bounds.Bottom, bounds.Bottom);
            if (positive)
                return EdgeContact.Overlap;
            return HasPoint(other.A) || HasPoint(other.B) || other.HasPoint(A)
                ? EdgeContact.Touch : EdgeContact.None;
        }

        if ((ab1 == 0 && HasPoint(other.A)) || (ab2 == 0 && HasPoint(other.B)) ||
            (cd1 == 0 && other.HasPoint(A)) || (cd2 == 0 && other.HasPoint(B)))
            return EdgeContact.Touch;

        return EdgeContact.None;
    }

    private bool HasPoint(Point64 point) => Bounds.Encloses(GridBounds.Between(point, point));

    private static int Orientation(Point64 a, Point64 b, Point64 p) =>
        Int128.Sign((Int128)(b.X - a.X) * (p.Y - a.Y) - (Int128)(b.Y - a.Y) * (p.X - a.X));
}
