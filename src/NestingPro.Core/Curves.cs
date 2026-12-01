using System.Collections.Immutable;

namespace NestingPro.Core;

public readonly record struct PointMm
{
    // Keeps integer clipping and floating-point subdivision within a documented range.
    public const double CoordinateLimit = 1_000_000_000;

    public PointMm(double x, double y)
    {
        Validate(x, nameof(x));
        Validate(y, nameof(y));
        X = x;
        Y = y;
    }

    public double X { get; }
    public double Y { get; }

    private static void Validate(double value, string name)
    {
        if (!double.IsFinite(value) || Math.Abs(value) > CoordinateLimit)
            throw new ArgumentOutOfRangeException(name, "Coordinate is outside the supported millimetre range.");
    }
}

public abstract record CurveSegment(PointMm Start, PointMm End);
public sealed record LineSegment(PointMm Start, PointMm End) : CurveSegment(Start, End);
public sealed record CubicBezier(PointMm Start, PointMm Control1, PointMm Control2, PointMm End)
    : CurveSegment(Start, End);

public sealed class Contour
{
    public Contour(Guid id, bool closed, IEnumerable<CurveSegment> segments)
        : this(id, closed, segments, null)
    {
    }

    public Contour(Guid id, bool closed, IEnumerable<CurveSegment> segments, ImmutableHashSet<int>? protectedCornerNodes)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("A contour needs an identifier.", nameof(id));

        Segments = segments.ToImmutableArray();
        if (Segments.IsEmpty || Segments.Any(segment => segment is null))
            throw new ArgumentException("A contour needs valid segments.", nameof(segments));

        for (int i = 1; i < Segments.Length; i++)
        {
            if (Segments[i - 1].End != Segments[i].Start)
                throw new ArgumentException("Contour segments must share endpoints.", nameof(segments));
        }

        if (closed && Segments[^1].End != Segments[0].Start)
            throw new ArgumentException("A closed contour must return to its start point.", nameof(segments));

        Id = id;
        IsClosed = closed;
        ProtectedCornerNodes = protectedCornerNodes ?? ImmutableHashSet<int>.Empty;
        if (ProtectedCornerNodes.Any(index => index < 0 || index >= Segments.Length))
            throw new ArgumentOutOfRangeException(nameof(protectedCornerNodes));
    }

    public Guid Id { get; }
    public bool IsClosed { get; }
    public ImmutableArray<CurveSegment> Segments { get; }
    public ImmutableHashSet<int> ProtectedCornerNodes { get; }
}

public enum ContourFillRule { EvenOdd, NonZero }

public enum LengthUnit { Millimetre, Centimetre, Metre, Inch }

public static class Length
{
    public static double ToMillimetres(double value, LengthUnit unit)
    {
        double converted = unit switch
        {
            LengthUnit.Millimetre => value,
            LengthUnit.Centimetre => value * 10,
            LengthUnit.Metre => value * 1000,
            LengthUnit.Inch => value * 25.4,
            _ => throw new ArgumentOutOfRangeException(nameof(unit))
        };

        if (!double.IsFinite(converted))
            throw new ArgumentOutOfRangeException(nameof(value), "Length must convert to a finite value.");

        return converted;
    }
}
