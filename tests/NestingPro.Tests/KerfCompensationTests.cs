using NestingPro.Core;
using NestingPro.Geometry;
using NestingPro.Geometry.Kerf;
using NestingPro.Geometry.Validation;

namespace NestingPro.Tests;

public sealed class KerfCompensationTests
{
    [Fact]
    public void AutomaticOffsetsOuterContourAndHoleToOppositeGeometricSides()
    {
        Contour outer = Rectangle(0, 0, 20, 20);
        Contour hole = Rectangle(5, 5, 15, 15, reverse: true);
        var original = new PartGeometry([outer], [hole], ContourFillRule.NonZero);
        KerfResult result = KerfCompensation.Apply(original, new(new KerfTool.Laser(2)));

        Assert.True(result.IsValid, string.Join(", ", result.Findings));
        Assert.Same(original, result.NominalGeometry);
        Assert.Equal(1, result.ToolRadiusMm);
        var cut = result.CompensatedGeometry!;
        Contour outside = Assert.Single(cut.OuterContours);
        Contour inside = Assert.Single(cut.InnerContours);
        Assert.Equal(outer.Id, outside.Id);
        Assert.Equal(hole.Id, inside.Id);
        Assert.True(PolygonOperations.SignedArea(BezierFlattener.Flatten(inside, 0.001)) < 0);
        Assert.Equal(-1, MinimumX(outside), 3);
        Assert.Equal(6, MinimumX(inside), 3);
        Assert.Equal(0, MinimumX(outer));
        Assert.Equal(5, MinimumX(hole));
        Assert.All(result.ToolCenterPaths, path => Assert.True(path.IsClosed));
    }

    [Theory]
    [InlineData(KerfSide.Inside, 1, 6)]
    [InlineData(KerfSide.Outside, -1, 4)]
    [InlineData(KerfSide.Center, 0, 5)]
    public void ManualSideUsesTheInteriorOfEachLoop(KerfSide side, double expectedOuter, double expectedHole)
    {
        var geometry = new PartGeometry([Rectangle(0, 0, 20, 20)], [Rectangle(5, 5, 15, 15)], ContourFillRule.EvenOdd);
        KerfResult result = KerfCompensation.Apply(geometry, new(new KerfTool.Cnc(2), side));
        Assert.True(result.IsValid, string.Join(", ", result.Findings));
        Assert.Equal(expectedOuter, MinimumX(result.CompensatedGeometry!.OuterContours[0]), 3);
        Assert.Equal(expectedHole, MinimumX(result.CompensatedGeometry.InnerContours[0]), 3);
        if (side == KerfSide.Center)
            Assert.Same(geometry.OuterContours[0], result.ToolCenterPaths[0]);
    }

    [Fact]
    public void ReportsVanishedHoleAndRefusesToProducePartialPaths()
    {
        var hole = Rectangle(5, 5, 6, 6);
        var original = new PartGeometry([Rectangle(0, 0, 20, 20)], [hole], ContourFillRule.EvenOdd);
        KerfResult result = KerfCompensation.Apply(original, new(new KerfTool.Cnc(2)));

        Assert.False(result.IsValid);
        Assert.Null(result.CompensatedGeometry);
        Assert.Empty(result.ToolCenterPaths);
        Assert.Contains(result.Findings, finding => finding.ContourId == hole.Id && finding.Code == KerfProblem.BoundaryVanished);
        Assert.Throws<InvalidOperationException>(() => result.ToPlacementSpec(Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => result.GetSweptArea());
    }

    [Fact]
    public void FlagsNarrowBridgeSplitAndIntersectingExpandedOutlines()
    {
        var dumbbell = Polygon(new(0, 0), new(4, 0), new(4, 1.5), new(8, 1.5), new(8, 0), new(12, 0),
            new(12, 4), new(8, 4), new(8, 2.5), new(4, 2.5), new(4, 4), new(0, 4));
        var nominal = new PartGeometry([dumbbell], [], ContourFillRule.EvenOdd);
        var shrink = KerfCompensation.Apply(nominal, new(new KerfTool.Cnc(2), KerfSide.Inside));
        Assert.Contains(shrink.Findings, issue => issue.Code == KerfProblem.BoundarySplit && issue.ContourId == dumbbell.Id);

        nominal = new PartGeometry([Rectangle(0, 0, 10, 10), Rectangle(11, 0, 21, 10)], [], ContourFillRule.EvenOdd);
        var grow = KerfCompensation.Apply(nominal, new(new KerfTool.Cnc(2)));
        Assert.Contains(grow.Findings, issue => issue.Code == KerfProblem.InvalidOffsetGeometry);
        Assert.Empty(grow.ToolCenterPaths);
    }

    [Fact]
    public void RecalculationAlwaysStartsFromOriginalGeometry()
    {
        var original = new PartGeometry([Rectangle(0, 0, 20, 20)], [], ContourFillRule.EvenOdd);
        var first = KerfCompensation.Apply(original, new(new KerfTool.Laser(2)));
        var repeated = first.Recalculate(first.Settings);
        var smaller = first.Recalculate(new(new KerfTool.Laser(1)));

        Assert.True(first.IsValid);
        Assert.True(repeated.IsValid);
        Assert.True(smaller.IsValid);
        Assert.Same(original, repeated.NominalGeometry);
        Assert.Equal(MinimumX(first.ToolCenterPaths[0]), MinimumX(repeated.ToolCenterPaths[0]));
        Assert.Equal(-0.5, MinimumX(smaller.ToolCenterPaths[0]), 3);
    }

    [Fact]
    public void CurvedOffsetProducesNativeCurvesWithinTheAnalyticRadiusBudget()
    {
        Contour circle = Circle(10);
        var nominal = new PartGeometry([circle], [], ContourFillRule.EvenOdd);
        var result = KerfCompensation.Apply(nominal, new(new KerfTool.Laser(2), ToleranceMm: 0.02));
        Assert.True(result.IsValid, string.Join(", ", result.Findings));
        var path = Assert.Single(result.ToolCenterPaths);
        var calculationOnly = Assert.Single(PolygonOperations.Offset(
            [BezierFlattener.Flatten(circle, 0.0025)], ContourFillRule.EvenOdd, 1, 0.0025));
        Assert.Contains(path.Segments, segment => segment is CubicBezier);
        Assert.True(path.Segments.Length < calculationOnly.Length);
        Assert.All(BezierFlattener.Flatten(path, 0.001), p => Assert.InRange(double.Hypot(p.X, p.Y), 10.98, 11.02));
        Assert.Same(circle, result.NominalGeometry.OuterContours[0]);
        Assert.Same(circle, KerfCompensation.Apply(nominal, new(new KerfTool.Laser(2), KerfSide.Center)).ToolCenterPaths[0]);
    }

    [Fact]
    public void ReusesTheValidatedSourcePrecisionForNarrowCurvedClearance()
    {
        Contour hole = Circle(1);
        var nominal = new PartGeometry([Rectangle(-1.004, -3, 3, 3)], [hole], ContourFillRule.EvenOdd);
        var result = KerfCompensation.Apply(nominal, new(new KerfTool.Cnc(0.2)));
        Assert.True(result.IsValid, string.Join(", ", result.Findings));
        Assert.Equal(hole.Id, Assert.Single(result.CompensatedGeometry!.InnerContours).Id);
    }

    [Fact]
    public void BoundsExtremeArcAllocationBeforeOffsetting()
    {
        Contour boundary = Rectangle(0, 0, 30, 30);
        var nominal = new PartGeometry([boundary], [], ContourFillRule.EvenOdd);
        var result = KerfCompensation.Apply(nominal, new(new KerfTool.Cnc(1e9), ToleranceMm: 0.00008));
        var finding = Assert.Single(result.Findings);
        Assert.Equal(KerfProblem.PrecisionLimit, finding.Code);
        Assert.Equal(boundary.Id, finding.ContourId);
        Assert.Empty(result.ToolCenterPaths);
    }

    [Fact]
    public void SweptAreaIsAStrokeAndPlacementChecksTheToolRadius()
    {
        var nominal = new PartGeometry([Rectangle(0.8, 4, 21, 20)], [], ContourFillRule.EvenOdd);
        var tool = KerfCompensation.Apply(nominal, new(new KerfTool.Laser(1)));
        Assert.True(tool.IsValid, string.Join(", ", tool.Findings));
        var sweep = tool.GetSweptArea();
        Assert.True(Inside(new PointMm(-0.15, 10)));
        Assert.False(Inside(new PointMm(10, 10)));

        var sheet = new PartGeometry([Rectangle(0, 0, 30, 30)], [], ContourFillRule.EvenOdd);
        var id = Guid.NewGuid();
        CutPlacement[] placement = [new(id, default)];
        Assert.True(PlacementValidation.Validate(sheet, [new CutPartSpec(id, nominal, [])],
            placement, new(0, 0)).IsValid);
        var checkedPath = PlacementValidation.Validate(sheet, [tool.ToPlacementSpec(id)], placement, new(0, 0));
        Assert.Contains(checkedPath.Findings, finding => finding.Code == ValidationCode.UnsafeToolpath);

        bool Inside(PointMm point) =>
            sweep.Count(loop => PolygonOperations.Locate(point, loop) == PolygonLocation.Inside) % 2 == 1;
    }

    [Fact]
    public void RejectsUnusableSettingsAndHonorsCancellation()
    {
        var nominal = new PartGeometry([Rectangle(0, 0, 30, 30)], [], ContourFillRule.EvenOdd);
        Assert.Throws<ArgumentOutOfRangeException>(() => KerfCompensation.Apply(nominal, new(new KerfTool.Laser(0))));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            KerfCompensation.Apply(nominal, new(new KerfTool.Cnc(1), ToleranceMm: double.NaN)));
        Assert.Throws<OperationCanceledException>(() =>
            KerfCompensation.Apply(nominal, new(new KerfTool.Laser(1)), new CancellationToken(true)));
    }

    private static double MinimumX(Contour contour) => BezierFlattener.Flatten(contour, 0.0001).Min(p => p.X);

    private static Contour Rectangle(double x0, double y0, double x1, double y1, bool reverse = false)
    {
        PointMm[] points = [new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1)];
        return Polygon(reverse ? points.Reverse().ToArray() : points);
    }

    private static Contour Polygon(params PointMm[] points) => new(Guid.NewGuid(), true,
        Enumerable.Range(0, points.Length).Select(i => new LineSegment(points[i], points[(i + 1) % points.Length])));

    private static Contour Circle(double radius)
    {
        double h = radius * 4 / 3 * Math.Tan(Math.PI / 8);
        PointMm east = new(radius, 0), north = new(0, radius), west = new(-radius, 0), south = new(0, -radius);
        return new(Guid.NewGuid(), true,
            [new CubicBezier(east, new(radius, h), new(h, radius), north),
             new CubicBezier(north, new(-h, radius), new(-radius, h), west),
             new CubicBezier(west, new(-radius, -h), new(-h, -radius), south),
             new CubicBezier(south, new(h, -radius), new(radius, -h), east)]);
    }
}
