using NestingPro.Core;
using NestingPro.Geometry;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Validation;
using NestingPro.SmartDivide;
using NestingPro.TestData;

namespace NestingPro.Tests;

public sealed class ProductionIntegrationTests
{
    [Fact]
    public void RectanglePlaces1024DistinctConcavePartsWithOriginalCurvesAcrossMultipleSheets()
    {
        MultiSheetPart[] parts = SyntheticDrawings.Parts(1024);
        StockSnapshot stock = SyntheticDrawings.Stock(parts.Length, smallSheets: false);
        var options = new MultiSheetOptions(RetainRemnants: false, Placement: SyntheticDrawings.Clearance,
            Mode: NestingMode.Rectangle);
        MultiSheetPlan plan = MultiSheetNesting.Preview(stock, parts, options);
        Assert.Empty(plan.Unplaced);
        Assert.True(plan.Sheets.Length > 1);

        var byId = parts.ToDictionary(part => part.Part.Spec.Id, part => part.Part.Spec);
        Assert.Equal(byId.Keys.Order(), plan.Sheets.SelectMany(sheet => sheet.Placements).Select(item => item.Id).Order());
        foreach (var sheet in plan.Sheets)
        {
            var validation = PlacementValidation.Validate(sheet.Sheet.Material, sheet.Placements.Select(item => byId[item.Id]),
                sheet.Placements, new(2, 3, 0.02));
            Assert.True(validation.IsValid, string.Join(", ", validation.Findings));
        }
        var statistics = StockLayoutStatistics.Measure(plan, stock, parts, 3);
        Assert.Equal(1024, statistics.Sum(row => row.Placed));
        Assert.All(statistics, row => Assert.InRange(row.UsableUse, 0.01, 1));
        Assert.Equal(341, parts.Count(part => part.Part.Spec.Geometry.OuterContours[0].Segments.Any(segment => segment is CubicBezier)));
        Assert.All(parts, part => Assert.Equal(2, part.Part.Spec.Geometry.InnerContours.Length));
    }

    [Fact]
    public void PhysicalDivisionPreservesAll10000ContourInstancesCoordinatesAndOwners()
    {
        Contour[] drawing = SyntheticDrawings.Compound(10_000);
        var result = PhysicalPartDivider.Divide(drawing, ContourFillRule.EvenOdd);
        Assert.Empty(result.Issues);
        Assert.Equal(3334, result.Parts.Length);
        var byOuter = result.Parts.ToDictionary(part => Assert.Single(part.OuterContours).Id);
        for (int index = 0; index < drawing.Length; index += 3)
        {
            PartGeometry part = byOuter[drawing[index].Id];
            Assert.Same(drawing[index], Assert.Single(part.OuterContours));
            int holes = Math.Min(2, drawing.Length - index - 1);
            Assert.Equal(holes, part.InnerContours.Length);
            foreach (var original in drawing.Skip(index + 1).Take(holes))
                Assert.Same(original, part.InnerContours.Single(hole => hole.Id == original.Id));
        }
        double area = result.Parts.Sum(part => Area(part.OuterContours[0]) - part.InnerContours.Sum(Area));
        Assert.Equal(3333 * (432 - 72 - 96) + 432, area);

        static double Area(Contour contour) => Math.Abs(PolygonOperations.SignedArea(BezierFlattener.Flatten(contour, 0.01)));
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void DividedIslandCanOnlyBeNestedInsideItsOriginalHoleWhenPermitted(bool allowInside, int placedCount)
    {
        Contour ring = SyntheticDrawings.Box(Guid.NewGuid(), 0, 0, 20, 20);
        Contour hole = SyntheticDrawings.Box(Guid.NewGuid(), 2, 2, 18, 18);
        Contour island = SyntheticDrawings.Box(Guid.NewGuid(), 7, 7, 10, 10);
        var split = PhysicalPartDivider.Divide([island, hole, ring], ContourFillRule.EvenOdd);
        Assert.Empty(split.Issues);
        Assert.Same(hole, Assert.Single(split.Parts.Single(part => part.OuterContours[0].Id == ring.Id).InnerContours));
        NestingPart[] parts = split.Parts.Select(part => new NestingPart(new(part.OuterContours[0].Id, part, [0]))).ToArray();
        var sheet = new NestingSheet(Guid.NewGuid(), new(
            [SyntheticDrawings.Box(Guid.NewGuid(), 0, 0, 20, 20)], [], ContourFillRule.EvenOdd));
        var settings = new TrueShapeOptions(MinimumGapMm: 2, AllowInside: allowInside);
        var layout = TrueShapeNesting.Place(sheet, parts, settings);
        Assert.Equal(placedCount, layout.Placements.Length);
        Assert.Contains(layout.Placements, placement => placement.Id == ring.Id);
        var specs = parts.Where(part => layout.Placements.Any(position => position.Id == part.Spec.Id)).Select(part => part.Spec);
        Assert.True(PlacementValidation.Validate(sheet.Material, specs, layout.Placements,
            new(2, 0, AllowInside: allowInside)).IsValid);
    }

    [Fact]
    public void GridAlignedMovesAcceptExactlyTwoMillimetresAndRejectOneGridStepLess()
    {
        var sheet = new PartGeometry([SyntheticDrawings.Box(Guid.NewGuid(), 0, 0, 100, 100)], [], ContourFillRule.EvenOdd);
        var geometry = new PartGeometry([SyntheticDrawings.Box(Guid.NewGuid(), 0, 0, 10, 10)], [], ContourFillRule.EvenOdd);
        var a = new CutPartSpec(Guid.NewGuid(), geometry, [0, 90]);
        var b = a with { Id = Guid.NewGuid() };
        var first = new CutPlacement(a.Id, new(new(15, 18.54004), 90, default));
        // The first rotated box ends at X=15; the second starts at X=17.
        var second = new CutPlacement(b.Id, new(new(27, 18.54004), 90, default));
        var verified = PlacementValidation.Validate(sheet, [a, b], [first, second], new(2, 1));
        Assert.True(verified.IsValid, string.Join(", ", verified.Findings));

        var tooClose = second with { Transform = second.Transform with { Translation = new(26.99999, 18.54004) } };
        var rejected = PlacementValidation.Validate(sheet, [a, b], [first, tooClose], new(2, 1));
        Assert.Contains(rejected.Findings, finding => finding.Code == ValidationCode.PartClearance);
    }

    [Fact]
    public void CachedRepeatedGeometryStaysIndependentOfPhysicalSheetIdentity()
    {
        MultiSheetPart[] parts = SyntheticDrawings.Parts(30, repeatedContour: true);
        StockSnapshot stock = SyntheticDrawings.Stock(parts.Length, smallSheets: true);
        var clearance = SyntheticDrawings.RepeatedClearance;
        var plan = MultiSheetNesting.Preview(stock, parts, new(RetainRemnants: false, Placement: clearance));
        Assert.Empty(plan.Unplaced);
        Assert.True(plan.Sheets.Length > 1);
        Assert.Equal(plan.Sheets.Length, plan.Sheets.Select(item => item.Sheet.Id).Distinct().Count());

        var byId = parts.ToDictionary(item => item.Part.Spec.Id, item => item.Part.Spec);
        foreach (var layout in plan.Sheets)
        {
            var specs = layout.Placements.Select(position => byId[position.Id]);
            Assert.True(PlacementValidation.Validate(layout.Sheet.Material, specs, layout.Placements,
                new(2, 3, clearance.ToleranceMm)).IsValid);
        }
    }

    [Fact]
    public void ReusingSheetGeometryDoesNotReuseGrainRestrictionsAcrossStockOffers()
    {
        var library = new SheetStockLibrary();
        var first = StockSheet.Rectangle(Guid.NewGuid(), "A", new(25, 25), 1, new("A"), grainDegrees: 0);
        library.Set(first);
        StockSnapshot stock = library.Set(first with
        {
            Id = Guid.NewGuid(), StockCode = "B", Material = new("B"), GrainDegrees = 90
        });
        MultiSheetPart[] parts = SyntheticDrawings.Parts(2);
        for (int i = 0; i < parts.Length; i++)
            parts[i] = parts[i] with
            {
                Material = new(i == 0 ? "A" : "B"),
                Part = parts[i].Part with { Spec = parts[i].Part.Spec with { GrainDegrees = 0 } }
            };
        var plan = MultiSheetNesting.Preview(stock, parts, new(RetainRemnants: false, Placement: SyntheticDrawings.Clearance));
        Assert.Empty(plan.Unplaced);
        Assert.Equal(2, plan.Sheets.Length);
        foreach (var sheet in plan.Sheets)
            Assert.Equal(sheet.Sheet.GrainDegrees, Assert.Single(sheet.Placements).Transform.RotationDegrees);
    }
}
