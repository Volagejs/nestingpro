using NestingPro.Core;
using NestingPro.Geometry;

namespace NestingPro.Tests;

public class GeometryTests
{
    [Theory]
    [InlineData(LengthUnit.Millimetre, 1)]
    [InlineData(LengthUnit.Centimetre, 10)]
    [InlineData(LengthUnit.Metre, 1000)]
    [InlineData(LengthUnit.Inch, 25.4)]
    public void ConvertsLengths(LengthUnit unit, double expected) =>
        Assert.Equal(expected, Length.ToMillimetres(1, unit));

    [Fact]
    public void ComputesReducedAndPaddedSheet()
    {
        var sheet = new SheetSize(1490, 2990);
        BoundsMm bounds = sheet.UsableBounds(default, SheetMargins.Uniform(10));
        Assert.Equal(new PointMm(10, 10), bounds.Minimum);
        Assert.Equal(new PointMm(1480, 2980), bounds.Maximum);

        BoundsMm asymmetric = sheet.UsableBounds(new SheetMargins(1, 2, 3, 4), SheetMargins.Uniform(10));
        Assert.Equal(new PointMm(11, 14), asymmetric.Minimum);
        Assert.Equal(new PointMm(1478, 2977), asymmetric.Maximum);
        Assert.Throws<ArgumentException>(() => sheet.UsableBounds(default, SheetMargins.Uniform(750)));
    }

    [Fact]
    public void RejectsNonFiniteCoordinatesAndDisconnectedSegments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PointMm(double.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SheetSize(double.PositiveInfinity, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.ToMillimetres(double.MaxValue, LengthUnit.Metre));
        Assert.Throws<ArgumentException>(() => new Contour(Guid.NewGuid(), true,
            [new LineSegment(new PointMm(0, 0), new PointMm(1, 0))]));
        Assert.Throws<ArgumentException>(() => new Contour(Guid.NewGuid(), false,
            [new LineSegment(new PointMm(0, 0), new PointMm(1, 0)),
             new LineSegment(new PointMm(2, 0), new PointMm(3, 0))]));
    }

    [Fact]
    public void FlatteningHasBoundedErrorAndKeepsOriginalControls()
    {
        var cubic = new CubicBezier(new PointMm(0, 0), new PointMm(0, 100),
            new PointMm(100, 100), new PointMm(100, 0));
        var contour = new Contour(Guid.NewGuid(), false, [cubic]);
        const double tolerance = 0.01;
        var flattened = BezierFlattener.Flatten(contour, tolerance);
        Assert.Equal(cubic.Start, flattened[0]);
        Assert.Equal(cubic.End, flattened[^1]);
        Assert.Same(cubic, contour.Segments[0]);

        for (int i = 0; i <= 1000; i++)
        {
            double t = i / 1000d;
            double u = 1 - t;
            var sample = new PointMm(300 * u * t * t + 100 * t * t * t, 300 * u * t);
            double best = double.PositiveInfinity;
            for (int index = 1; index < flattened.Length; index++)
                best = Math.Min(best, Distance(sample, flattened[index - 1], flattened[index]));
            Assert.InRange(best, 0, tolerance);
        }
    }

    [Fact]
    public void CollinearOvershootRemainsVisibleInPolyline()
    {
        var cubic = new CubicBezier(new PointMm(0, 0), new PointMm(25, 0),
            new PointMm(25, 0), new PointMm(1, 0));
        var contour = new Contour(Guid.NewGuid(), false, [cubic]);
        Assert.Contains(BezierFlattener.Flatten(contour, 0.01), point => point.X > 18);
        Assert.Throws<InvalidOperationException>(() => BezierFlattener.Flatten(contour, 0.01, vertexLimit: 2));

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            BezierFlattener.Flatten(contour, 0.01, cancellation.Token));
    }

    [Theory]
    [InlineData(PolygonOperation.Union, 150)]
    [InlineData(PolygonOperation.Intersection, 50)]
    [InlineData(PolygonOperation.Difference, 50)]
    [InlineData(PolygonOperation.ExclusiveOr, 100)]
    public void PolygonBooleanAreaMatchesKnownOverlap(PolygonOperation operation, double area)
    {
        var a = Rectangle(0, 0, 10, 10);
        var b = Rectangle(5, 0, 15, 10);
        var result = PolygonOperations.Combine(operation, [a], [b], ContourFillRule.NonZero);
        Assert.Equal(area, result.Sum(path => PolygonOperations.SignedArea(path)), 6);
    }

    [Fact]
    public void NegativeOffsetShrinksOuterAndExpandsHole()
    {
        var outer = Rectangle(0, 0, 20, 20);
        var hole = Rectangle(5, 5, 15, 15);
        var result = PolygonOperations.Offset([outer, hole], ContourFillRule.EvenOdd, -1);
        Assert.Equal(2, result.Length);
        var outerResult = Assert.Single(result.Where(path => PolygonOperations.SignedArea(path) > 0));
        var holeResult = Assert.Single(result.Where(path => PolygonOperations.SignedArea(path) < 0));
        Assert.Equal(1, outerResult.Min(point => point.X), 5);
        Assert.Equal(19, outerResult.Max(point => point.X), 5);
        Assert.Equal(4, holeResult.Min(point => point.X), 5);
        Assert.Equal(16, holeResult.Max(point => point.X), 5);
        Assert.Equal(PolygonLocation.Boundary, PolygonOperations.Locate(new PointMm(1, 8), outerResult));
        Assert.Equal(PolygonLocation.Outside, PolygonOperations.Locate(new PointMm(0, 8), outerResult));
        Assert.Equal(PolygonLocation.Inside, PolygonOperations.Locate(new PointMm(2, 8), outerResult));
    }

    private static PointMm[] Rectangle(double x, double y, double right, double top) =>
        [new(x, y), new(right, y), new(right, top), new(x, top)];

    private static double Distance(PointMm point, PointMm a, PointMm b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double t = Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
        return double.Hypot(point.X - (a.X + t * dx), point.Y - (a.Y + t * dy));
    }
}
