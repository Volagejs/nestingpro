using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Validation;

namespace NestingPro.Tests;

public sealed class TrueShapeNestingTests
{
    [Fact]
    public void NoFitPolygonUsesTranslationCoordinatesAndRealArea()
    {
        PartGeometry first = Region(Box(0, 0, 10, 8));
        PartGeometry moving = Region(Box(5, 7, 9, 10));
        var nfp = Assert.Single(FitPolygons.NoFit(first, moving));

        Assert.Equal(-9, nfp.Min(point => point.X));
        Assert.Equal(5, nfp.Max(point => point.X));
        Assert.Equal(-10, nfp.Min(point => point.Y));
        Assert.Equal(1, nfp.Max(point => point.Y));
        Assert.Equal(154, PolygonOperations.SignedArea(nfp), 8);
        Assert.Equal(PolygonLocation.Boundary, PolygonOperations.Locate(new PointMm(5, 0), nfp));
        Assert.Equal(PolygonLocation.Outside, PolygonOperations.Locate(new PointMm(5.01, 0), nfp));
    }

    [Fact]
    public void MinimumGapUsesRoundRatherThanRectangularForbiddenCorners()
    {
        PartGeometry square = Region(Box(0, 0, 10, 10));
        var expanded = Assert.Single(FitPolygons.NoFit(square, square, minimumGapMm: 2));
        Assert.Equal(PolygonLocation.Inside, PolygonOperations.Locate(new PointMm(11.3, 11.3), expanded));
        Assert.Equal(PolygonLocation.Outside, PolygonOperations.Locate(new PointMm(11.5, 11.5), expanded));
        Assert.Equal(PolygonLocation.Boundary, PolygonOperations.Locate(new PointMm(12, 0), expanded));
    }

    [Fact]
    public void NoFitPreservesBothHolesAndAllowInsideCanExcludeThem()
    {
        var twoHoles = Region(Box(0, 0, 32, 22), Box(4, 4, 13, 12), Box(17, 4, 27, 15));
        var small = Region(Box(0, 0, 4, 4));
        var canEnter = FitPolygons.NoFit(twoHoles, small);
        var excluded = FitPolygons.NoFit(twoHoles, small, allowInside: false);
        Assert.Equal(2, canEnter.Count(path => PolygonOperations.SignedArea(path) < 0));
        Assert.Single(excluded);
        foreach (PointMm inside in new PointMm[] { new(6, 6), new(20, 7) })
        {
            Assert.False(InFilledRegion(canEnter, inside));
            Assert.True(InFilledRegion(excluded, inside));
        }
    }

    [Fact]
    public void AllowsPartInCurvedOAndPreservesTheOriginalCubic()
    {
        var sheet = Sheet(Box(0, 0, 42, 42));
        Contour outside = Circle(20, 20, 20);
        var ring = Part(Region(outside, Circle(20, 20, 11)));
        var inside = Part(Region(Box(0, 0, 13, 13)));
        var result = TrueShapeNesting.Place(sheet, [ring, inside], new(MinimumGapMm: 0.5));

        AssertValid(sheet, [ring, inside], result, new(MinimumGapMm: 0.5));
        Assert.Equal(2, result.Placements.Length);
        Assert.Empty(result.Unplaced);
        var center = result.Placements[0].Transform.Apply(new PointMm(20, 20));
        foreach (CurveSegment side in inside.Spec.Geometry.OuterContours[0].Segments)
        {
            var point = result.Placements[1].Transform.Apply(side.Start);
            Assert.True(double.Hypot(point.X - center.X, point.Y - center.Y) < 10.5);
        }
        Assert.Same(outside, ring.Spec.Geometry.OuterContours[0]);
        Assert.All(outside.Segments, segment => Assert.IsType<CubicBezier>(segment));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExactPartInPartUsesDegenerateAnchorsAndRespectsAllowInside(bool allowInside)
    {
        var sheet = Sheet(Box(0, 0, 30, 30));
        var ring = Part(Region(Box(0, 0, 30, 30), Box(9, 9, 21, 21)));
        var inside = Part(Region(Box(0, 0, 12, 12)));
        var options = new TrueShapeOptions(AllowInside: allowInside, AllowCommonLine: true);
        var result = TrueShapeNesting.Place(sheet, [ring, inside], options);

        AssertValid(sheet, [ring, inside], result, options);
        if (allowInside)
        {
            Assert.Equal(2, result.Placements.Length);
            Assert.Equal(new PointMm(9, 9), result.Placements[1].Transform.Translation);
        }
        else
        {
            Assert.Single(result.Placements);
            Assert.Equal(UnplacedReason.InsufficientSpace, Assert.Single(result.Unplaced).Reason);
        }
    }

    [Fact]
    public void ExactHoleFitPreservesPositiveClearance()
    {
        var sheet = Sheet(Box(0, 0, 30, 30));
        var ring = Part(Region(Box(0, 0, 30, 30), Box(9, 9, 21, 21)));
        var center = Part(Region(Box(0, 0, 8, 8)));
        var options = new TrueShapeOptions(MinimumGapMm: 2);
        var result = TrueShapeNesting.Place(sheet, [ring, center], options);
        AssertValid(sheet, [ring, center], result, options);
        Assert.Equal(2, result.Placements.Length);
        Assert.Equal(new PointMm(11, 11), result.Placements[1].Transform.Translation);
    }

    [Fact]
    public void ConcaveNotchStaysUsableWithoutPartInPart()
    {
        var sheet = Sheet(Box(0, 0, 20, 20));
        var l = Part(Region(Loop(new(0, 0), new(20, 0), new(20, 6),
            new(6, 6), new(6, 20), new(0, 20))));
        var small = Part(Region(Box(0, 0, 10, 10)));
        var options = new TrueShapeOptions(MinimumGapMm: 2, AllowInside: false);
        var result = TrueShapeNesting.Place(sheet, [l, small], options);
        AssertValid(sheet, [l, small], result, options);
        Assert.Equal(2, result.Placements.Length);
        Assert.Equal(new PointMm(8, 8), result.Placements[1].Transform.Translation);
    }

    [Fact]
    public void InnerFitRejectsTheOpenNotchOfAUShapedSheet()
    {
        var material = Region(Loop(new(0, 0), new(30, 0), new(30, 24), new(20, 24),
            new(20, 8), new(10, 8), new(10, 24), new(0, 24)));
        var square = Region(Box(0, 0, 4, 4));
        InnerFitSpace ifp = FitPolygons.InnerFit(material, square);
        Assert.NotNull(ifp.TranslationBounds);
        Assert.True(InFilledRegion(ifp.Boundaries, new PointMm(1, 12)));
        Assert.True(InFilledRegion(ifp.Boundaries, new PointMm(21, 12)));
        Assert.False(InFilledRegion(ifp.Boundaries, new PointMm(12, 12)));
        Assert.True(InFilledRegion(ifp.Boundaries, new PointMm(12, 1)));
    }

    [Fact]
    public void InnerFitRespectsCurvedMissingCornersAndDeliversAUsablePlacement()
    {
        var corner = new CubicBezier(new(26, 10), new(25, 17), new(17, 25), new(10, 26));
        var contour = new Contour(Guid.NewGuid(), true, [
            new LineSegment(new(0, 0), new(26, 0)), new LineSegment(new(26, 0), corner.Start),
            corner, new LineSegment(corner.End, new(0, 26)), new LineSegment(new(0, 26), new(0, 0))]);
        var sheet = Sheet(contour);
        var part = Part(Region(Box(0, 0, 8, 8)));
        var ifp = FitPolygons.InnerFit(sheet.Material, part.Spec.Geometry, edgePaddingMm: 1);
        Assert.True(InFilledRegion(ifp.Boundaries, new PointMm(2, 2)));
        Assert.False(InFilledRegion(ifp.Boundaries, new PointMm(16, 16)));

        var options = new TrueShapeOptions(EdgePaddingMm: 1);
        var result = TrueShapeNesting.Place(sheet, [part], options);
        AssertValid(sheet, [part], result, options);
        Assert.Single(result.Placements);
    }

    [Fact]
    public void SheetHolesRemainUnavailableEvenWhenInsidePartNestingIsAllowed()
    {
        var sheet = Sheet(Box(0, 0, 20, 20), Box(6, 6, 14, 14));
        var large = Part(Region(Box(0, 0, 10, 10)));
        var small = Part(Region(Box(0, 0, 5, 5)));
        var result = TrueShapeNesting.Place(sheet, [large, small], new(AllowInside: true));
        AssertValid(sheet, [large, small], result);
        Assert.Equal(large.Spec.Id, Assert.Single(result.Unplaced).PartId);
        Assert.Equal(UnplacedReason.InsufficientSpace, result.Unplaced[0].Reason);
        Assert.Equal(small.Spec.Id, Assert.Single(result.Placements).Id);
    }

    [Fact]
    public void DisconnectedSheetMaterialUsesEachIslandWithoutFillingTheGap()
    {
        var sheet = new NestingSheet(Guid.NewGuid(),
            new PartGeometry([Box(0, 0, 10, 10), Box(16, 0, 26, 10)], [], ContourFillRule.EvenOdd));
        var first = Part(Region(Box(0, 0, 10, 10)));
        var second = Part(first.Spec.Geometry);
        var result = TrueShapeNesting.Place(sheet, [first, second]);

        AssertValid(sheet, [first, second], result);
        Assert.Empty(result.Unplaced);
        Assert.Equal(new[] { new PointMm(0, 0), new PointMm(16, 0) },
            result.Placements.Select(placement => placement.Transform.Translation));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NonZeroPartHoleKeepsItsIndependentMaterialIsland(bool allowInside)
    {
        var sheet = Sheet(Box(0, 0, 32, 20));
        Contour hole = Loop(new(4, 4), new(4, 16), new(28, 16), new(28, 4));
        var compound = Part(new PartGeometry([Box(0, 0, 32, 20), Box(12, 6, 20, 14)],
            [hole], ContourFillRule.NonZero));
        var center = Part(Region(Box(0, 0, 4, 4)));
        var options = new TrueShapeOptions(MinimumGapMm: 1, AllowInside: allowInside);
        var result = TrueShapeNesting.Place(sheet, [compound, center], options);

        AssertValid(sheet, [compound, center], result, options);
        Assert.Equal(allowInside ? 2 : 1, result.Placements.Length);
        if (allowInside)
            Assert.Equal(new PointMm(5, 5), result.Placements[1].Transform.Translation);
        else
            Assert.Equal(UnplacedReason.InsufficientSpace, Assert.Single(result.Unplaced).Reason);
    }

    [Fact]
    public void UnequalRectanglesPreserveBothExactEdgePaddingAndPartGap()
    {
        var sheet = Sheet(Box(0, 0, 42, 30));
        var first = Part(Region(Box(0, 0, 9, 10)));
        var second = Part(Region(Box(0, 0, 11, 10)));
        var options = new TrueShapeOptions(MinimumGapMm: 2, EdgePaddingMm: 10);
        var result = TrueShapeNesting.Place(sheet, [first, second], options);
        AssertValid(sheet, [first, second], result, options);
        Assert.Equal(2, result.Placements.Length);
        Assert.Equal(new PointMm(10, 10), result.Placements[0].Transform.Translation);
        Assert.Equal(new PointMm(21, 10), result.Placements[1].Transform.Translation);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void EqualPartsTouchAtZeroSpacingOnlyWithExplicitCommonLineOptIn(bool allowCommonLine, int expected)
    {
        var sheet = Sheet(Box(0, 0, 20, 10));
        var first = Part(Region(Box(0, 0, 10, 10)));
        var second = Part(first.Spec.Geometry);
        var third = Part(first.Spec.Geometry);
        var options = new TrueShapeOptions(AllowCommonLine: allowCommonLine);
        var result = TrueShapeNesting.Place(sheet, [first, second, third], options);
        AssertValid(sheet, [first, second, third], result, options);
        Assert.Equal(expected, result.Placements.Length);
        Assert.Equal(3 - expected, result.Unplaced.Length);
        if (allowCommonLine)
            Assert.Equal(new PointMm(10, 0), result.Placements[1].Transform.Translation);
    }

    [Fact]
    public void PositiveSpaceAvoidsDuplicateCutsWithoutCommonLineMode()
    {
        var sheet = Sheet(Box(0, 0, 21, 10));
        var first = Part(Region(Box(0, 0, 10, 10)));
        var second = Part(first.Spec.Geometry);
        var result = TrueShapeNesting.Place(sheet, [first, second]);
        AssertValid(sheet, [first, second], result);
        Assert.Equal(2, result.Placements.Length);
        Assert.InRange(result.Placements[1].Transform.Translation.X, 10.00001, 10.001);
    }

    [Fact]
    public void ChecksNinetyDegreeRotationGrainAndTheSourcePivot()
    {
        var sheet = new NestingSheet(Guid.NewGuid(), Region(Box(0, 0, 9, 5)), GrainDegrees: 90);
        var geometry = Region(Box(3, 3, 8, 12));
        var fitting = new NestingPart(new CutPartSpec(Guid.NewGuid(), geometry, [0, 90], GrainDegrees: 0),
            new PointMm(3, 3));
        var other = new NestingPart(new CutPartSpec(Guid.NewGuid(), geometry, [0], GrainDegrees: 0));
        var result = TrueShapeNesting.Place(sheet, [other, fitting]);
        AssertValid(sheet, [other, fitting], result);
        var placed = Assert.Single(result.Placements);
        Assert.Equal(90, placed.Transform.RotationDegrees);
        Assert.Equal(new PointMm(3, 3), placed.Transform.Pivot);
        Assert.Equal(new PointMm(9, 0), placed.Transform.Apply(new PointMm(3, 3)));
        Assert.Equal(UnplacedReason.Rotation, Assert.Single(result.Unplaced).Reason);
    }

    [Fact]
    public void FitsAnAsymmetricContourOnlyAtOneHundredEightyDegrees()
    {
        Contour left = Loop(new(0, 0), new(20, 0), new(20, 5), new(5, 5), new(5, 15), new(0, 15));
        var right = Loop(new(20, 15), new(0, 15), new(0, 10), new(15, 10), new(15, 0), new(20, 0));
        var sheet = Sheet(right);
        var part = new NestingPart(new CutPartSpec(Guid.NewGuid(), Region(left), [0, 180]));
        var result = TrueShapeNesting.Place(sheet, [part]);
        AssertValid(sheet, [part], result);
        Assert.Equal(180, Assert.Single(result.Placements).Transform.RotationDegrees);
    }

    [Fact]
    public void ToolpathSweptAreaContributesToTheInnerFit()
    {
        var geometry = Region(Box(0, 0, 6, 8));
        var sheet = Sheet(Box(0, 0, 30, 25));
        var lead = new Contour(Guid.NewGuid(), false, [new LineSegment(new(-4, 3), new(0, 3))]);
        var part = new NestingPart(new CutPartSpec(Guid.NewGuid(), geometry, [0], Toolpaths: [lead], ToolRadiusMm: 1));
        var options = new TrueShapeOptions(EdgePaddingMm: 1);
        var result = TrueShapeNesting.Place(sheet, [part], options);
        AssertValid(sheet, [part], result, options);
        CutPlacement placed = Assert.Single(result.Placements);
        Assert.InRange(placed.Transform.Apply(lead.Segments[0].Start).X, 2, 2.01);
    }

    [Fact]
    public void ReportsSourceErrorsTooLargeAndComputationalBudgetsWithoutLosingIds()
    {
        var sheet = Sheet(Box(0, 0, 25, 20));
        var open = new Contour(Guid.NewGuid(), false, [new LineSegment(new(0, 0), new(4, 4))]);
        var invalid = Part(Region(open));
        var tooLarge = Part(Region(Box(0, 0, 26, 21)));
        var l = Part(Region(Loop(new(0, 0), new(16, 0), new(16, 6),
            new(6, 6), new(6, 15), new(0, 15))));
        var other = Part(Region(Box(0, 0, 4, 5)));
        var options = new TrueShapeOptions(MaximumConvexPairs: 1);
        var result = TrueShapeNesting.Place(sheet, [invalid, tooLarge, l, other], options);

        AssertValid(sheet, [invalid, tooLarge, l, other], result, options);
        Assert.Equal(l.Spec.Id, Assert.Single(result.Placements).Id);
        Assert.Equal(new[] { UnplacedReason.InvalidGeometry, UnplacedReason.TooLarge, UnplacedReason.SearchLimit },
            result.Unplaced.Select(item => item.Reason));
        Assert.NotEmpty(result.Unplaced[0].Findings);
        Assert.Throws<ArgumentException>(() => TrueShapeNesting.Place(sheet, [l, l]));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => TrueShapeNesting.Place(sheet, [l],
            cancellationToken: cancellation.Token));
    }

    private static void AssertValid(NestingSheet sheet, NestingPart[] requested, TrueShapeResult result,
        TrueShapeOptions? options = null)
    {
        options ??= new TrueShapeOptions();
        Assert.True(result.Validation.IsValid, string.Join(", ", result.Validation.Findings));
        Assert.Equal(sheet.Id, result.SheetId);
        Guid[] covered = result.Placements.Select(item => item.Id).Concat(result.Unplaced.Select(item => item.PartId)).ToArray();
        Assert.Equal(requested.Select(part => part.Spec.Id).Order(), covered.Order());
        var placed = requested.Where(part => result.Placements.Any(item => item.Id == part.Spec.Id)).Select(part => part.Spec);
        RegionValidation independent = PlacementValidation.Validate(sheet.Material, placed, result.Placements,
            new(options.MinimumGapMm, options.EdgePaddingMm, options.ToleranceMm, sheet.GrainDegrees, options.AllowCommonLine));
        Assert.True(independent.IsValid, string.Join(", ", independent.Findings));
    }

    private static bool InFilledRegion(ImmutableArray<ImmutableArray<PointMm>> paths, PointMm point) =>
        paths.Count(path => PolygonOperations.Locate(point, path) == PolygonLocation.Inside) % 2 == 1;

    private static NestingPart Part(PartGeometry geometry) => new(new CutPartSpec(Guid.NewGuid(), geometry, [0]));
    private static NestingSheet Sheet(Contour outer, params Contour[] holes) => new(Guid.NewGuid(), Region(outer, holes));
    private static PartGeometry Region(Contour outer, params Contour[] holes) => new([outer], [.. holes], ContourFillRule.EvenOdd);
    private static Contour Box(double left, double bottom, double right, double top) =>
        Loop(new(left, bottom), new(right, bottom), new(right, top), new(left, top));
    private static Contour Loop(params PointMm[] points) => new(Guid.NewGuid(), true,
        points.Select((point, index) => new LineSegment(point, points[(index + 1) % points.Length])));

    private static Contour Circle(double x, double y, double radius)
    {
        double tangent = radius * 0.5522847498307936;
        var a = new PointMm(x + radius, y);
        var b = new PointMm(x, y + radius);
        var c = new PointMm(x - radius, y);
        var d = new PointMm(x, y - radius);
        return new Contour(Guid.NewGuid(), true, [
            new CubicBezier(a, new(x + radius, y + tangent), new(x + tangent, y + radius), b),
            new CubicBezier(b, new(x - tangent, y + radius), new(x - radius, y + tangent), c),
            new CubicBezier(c, new(x - radius, y - tangent), new(x - tangent, y - radius), d),
            new CubicBezier(d, new(x + tangent, y - radius), new(x + radius, y - tangent), a)]);
    }
}
