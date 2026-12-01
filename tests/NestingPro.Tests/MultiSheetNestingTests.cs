using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Validation;
using Xunit;

namespace NestingPro.Tests;

public class MultiSheetNestingTests
{
    private static readonly TrueShapeOptions Touching = new(AllowCommonLine: true);

    [Fact]
    public void SelectedLAndUContainersUseRealBoundariesAndAreNotParts()
    {
        var library = new SheetStockLibrary();
        var l = new PartGeometry([Loop(new(0, 0), new(10, 0), new(10, 4), new(4, 4), new(4, 10), new(0, 10))],
            [], ContourFillRule.EvenOdd);
        var u = new PartGeometry([Loop(new(0, 0), new(12, 0), new(12, 10), new(9, 10), new(9, 3), new(3, 3),
            new(3, 10), new(0, 10))], [Rect(0.7, 4, 2.3, 6)], ContourFillRule.EvenOdd);
        MultiSheetPart sourceL = Item(l, role: NestingObjectRole.Container);
        MultiSheetPart sourceU = Item(u, role: NestingObjectRole.Container);
        MultiSheetPart excluded = Item(Box(1, 1), role: NestingObjectRole.Excluded);
        MultiSheetPart wide = Item(Box(8, 3)), tall = Item(Box(3, 6)), widest = Item(Box(11, 2));
        MultiSheetPart[] requested = [sourceL, wide, sourceU, tall, excluded, widest];
        var options = Touching with { MinimumGapMm = 0.2 };
        var plan = MultiSheetNesting.Preview(library.Snapshot(), requested, new(Placement: options));

        Assert.Equal(new[] { Id(sourceL), Id(sourceU) }, plan.ContainerObjectIds.ToArray());
        Assert.Equal(Id(excluded), Assert.Single(plan.ExcludedObjectIds));
        Assert.Equal(["Sheet 1", "Sheet 2"], plan.Sheets.Select(sheet => sheet.Name));
        Assert.Equal(Id(sourceL), plan.Sheets[0].ContainerObjectId);
        Assert.Equal(Id(sourceU), plan.Sheets[1].ContainerObjectId);
        Assert.Equal([Id(wide), Id(tall)], plan.Sheets[0].Placements.Select(p => p.Id));
        Assert.Equal(Id(widest), Assert.Single(plan.Sheets[1].Placements).Id);
        Assert.Same(l, sourceL.Part.Spec.Geometry);
        Assert.Same(u, sourceU.Part.Spec.Geometry);
        Assert.Empty(plan.Remnants);
        Assert.Equal(0, library.Snapshot().Revision);
        Assert.Empty(plan.Unplaced);
        Verify(plan, requested, options);
    }

    [Fact]
    public void HolesAndCurvedEdgesStayUnavailableInAFullyVerifiedPreview()
    {
        var library = new SheetStockLibrary();
        var frame = Remnant("ring", new([Circle(8)], [Rect(-6, -3, 6, 3)], ContourFillRule.EvenOdd));
        library.Set(frame);
        MultiSheetPart tiny = Item(Box(2, 2));
        MultiSheetPart inHoleOnly = Item(Box(12, 6));
        var options = Touching with { EdgePaddingMm = 0.12 };
        var plan = MultiSheetNesting.Preview(library.Snapshot(), [tiny, inHoleOnly], new(Placement: options));

        MultiSheetLayout sheet = Assert.Single(plan.Sheets);
        Assert.Same(frame.Geometry, sheet.Sheet.Material);
        Assert.Equal(Id(tiny), Assert.Single(sheet.Placements).Id);
        UnnestedPart unplaced = Assert.Single(plan.Unplaced);
        Assert.Equal(Id(inHoleOnly), unplaced.PartId);
        Assert.Equal(UnplacedReason.InsufficientSpace, unplaced.Reason);
        Verify(plan, [tiny, inHoleOnly], options);
    }

    [Theory]
    [InlineData(StockSelection.RemnantsOnly, 1)]
    [InlineData(StockSelection.RemnantsThenStandard, 3)]
    [InlineData(StockSelection.StandardOnly, 2)]
    public void ModesUseOnlyEligibleStockInTheRequestedOrder(StockSelection selection, int expected)
    {
        var library = new SheetStockLibrary();
        StockSheet regular = Standard("standard", 4, 4, 2);
        StockSheet leftover = Remnant("remnant", Box(4, 4));
        library.Set(regular);
        var original = library.Set(leftover);
        MultiSheetPart[] items = [Item(Box(4, 4)), Item(Box(4, 4)), Item(Box(4, 4))];

        var plan = MultiSheetNesting.Preview(original, items, new(Selection: selection, Placement: Touching));

        Assert.Equal(expected, plan.Sheets.Length);
        Assert.Equal(expected, plan.Sheets.Select(sheet => sheet.Sheet.Id).Distinct().Count());
        Assert.Equal(3 - expected, plan.Unplaced.Length);
        Assert.All(plan.Unplaced, item => Assert.Equal(UnplacedReason.StockUnavailable, item.Reason));
        Assert.Equal(selection == StockSelection.StandardOnly ? regular.Id : leftover.Id, plan.Sheets[0].StockId);
        if (selection == StockSelection.RemnantsThenStandard)
            Assert.All(plan.Sheets.Skip(1), layout => Assert.Equal(regular.Id, layout.StockId));
        Assert.Same(original, library.Snapshot());
        Assert.Empty(plan.Remnants);
        Verify(plan, items, Touching);
        var approved = library.Approve(plan, acceptPartial: expected < items.Length);
        Assert.Equal(selection == StockSelection.RemnantsOnly ? 2 : 0, Quantity(approved, regular));
        Assert.Equal(selection == StockSelection.StandardOnly ? 1 : 0, Quantity(approved, leftover));
    }

    [Theory]
    [InlineData(4, 1, UnplacedReason.SheetLimit)]
    [InlineData(4, 0, UnplacedReason.SheetLimit)]
    [InlineData(1, 4, UnplacedReason.StockUnavailable)]
    [InlineData(1, 1, UnplacedReason.StockUnavailable)]
    [InlineData(0, 4, UnplacedReason.StockUnavailable)]
    public void PhysicalAvailabilityAndTheGlobalLimitProduceDistinctReasons(int quantity, int limit, UnplacedReason reason)
    {
        var library = new SheetStockLibrary();
        var stock = Standard("stock", 4, 4, quantity);
        var original = library.Set(stock);
        MultiSheetPart[] parts = [Item(Box(4, 4)), Item(Box(4, 4)), Item(Box(4, 4))];

        var plan = MultiSheetNesting.Preview(original, parts, new(MaximumSheets: limit, Placement: Touching));

        Assert.Equal(Math.Min(quantity, limit), plan.Sheets.Length);
        Assert.NotEmpty(plan.Unplaced);
        Assert.All(plan.Unplaced, item => Assert.Equal(reason, item.Reason));
        Assert.Equal(quantity, Quantity(library.Snapshot(), stock));
        Verify(plan, parts, Touching);
    }

    [Fact]
    public void DiagnosticsDistinguishMaterialColorLayerRotationSizeAndInvalidGeometry()
    {
        var library = new SheetStockLibrary();
        var standard = Standard("plate", 3, 6, 1,
            new("Chromium", 2, "Blue", "Approved"));
        library.Set(standard);
        MultiSheetPart[] parts =
        [
            Item(Box(1, 1), new("Steel")),
            Item(Box(1, 1), new(ThicknessMm: 1)),
            Item(Box(1, 1), new(Color: "Red")),
            Item(Box(1, 1), new(Layer: "Prototype")),
            Item(Box(6, 2)),
            Item(Box(20, 20)),
            Item(new([], [], ContourFillRule.EvenOdd))
        ];
        var plan = MultiSheetNesting.Preview(library.Snapshot(), parts, new(Placement: Touching));

        Assert.Empty(plan.Sheets);
        Assert.Equal([UnplacedReason.Material, UnplacedReason.Material, UnplacedReason.Color, UnplacedReason.Layer,
            UnplacedReason.Rotation, UnplacedReason.TooLarge, UnplacedReason.InvalidGeometry],
            plan.Unplaced.Select(item => item.Reason));
        Assert.Contains(plan.Unplaced[^1].Findings, item => item.Code == ValidationCode.EmptyRegion);
        Verify(plan, parts, Touching);
    }

    [Fact]
    public void MultipleSizesAndMaterialsRespectGrainAndReuseThePerSheetOptimizer()
    {
        var library = new SheetStockLibrary();
        var wood = Standard("wood", 3, 7, 1, new("Oak", 3, "Natural")) with { GrainDegrees = 90 };
        var metal = Standard("metal", 9, 5, 1, new("Steel", 1));
        library.Set(wood);
        library.Set(metal);
        MultiSheetPart wooden = Item(Box(6, 2), new(" oak ", 3, "NATURAL"), [0, 90], grain: 0);
        MultiSheetPart steel = Item(Box(8, 4), new("Steel", 1));

        var plan = MultiSheetNesting.Preview(library.Snapshot(), [steel, wooden],
            new(Placement: Touching, SearchPerSheet: new(MaximumEvaluations: 4, Seed: 9)));

        Assert.Equal([wood.Id, metal.Id], plan.Sheets.Select(sheet => sheet.StockId!.Value));
        Assert.Equal(90, Assert.Single(plan.Sheets[0].Placements).Transform.RotationDegrees);
        Assert.Empty(plan.Unplaced);
        Verify(plan, [steel, wooden], Touching);
    }

    [Fact]
    public void ApprovalRequiresExplicitPartialConsentAndRejectsReplayOrAnOutdatedPreview()
    {
        var library = new SheetStockLibrary();
        var sheet = Standard("one", 4, 4, 1);
        var snapshot = library.Set(sheet);
        MultiSheetPart[] parts = [Item(Box(4, 4)), Item(Box(4, 4))];
        var plan = MultiSheetNesting.Preview(snapshot, parts, new(Placement: Touching));

        Assert.Throws<InvalidOperationException>(() => library.Approve(plan));
        Assert.Same(snapshot, library.Snapshot());
        Assert.Throws<StockConflictException>(() => new SheetStockLibrary().Approve(plan, acceptPartial: true));
        var approved = library.Approve(plan, acceptPartial: true);
        Assert.Equal(snapshot.Revision + 1, approved.Revision);
        Assert.Equal(0, Quantity(approved, sheet));
        Assert.Throws<StockConflictException>(() => library.Approve(plan, acceptPartial: true));

        var replenished = library.Set(sheet);
        var stale = MultiSheetNesting.Preview(replenished, [parts[0]], new(Placement: Touching));
        var updated = library.Set(sheet with { Quantity = 2, Geometry = Box(6, 6) });
        Assert.Throws<StockConflictException>(() => library.Approve(stale));
        Assert.Same(updated, library.Snapshot());
        Assert.Equal(2, Quantity(updated, sheet));

        var noFit = MultiSheetNesting.Preview(updated, [Item(Box(30, 30))], new(Placement: Touching));
        Assert.Throws<InvalidOperationException>(() => library.Approve(noFit, acceptPartial: true));
        Assert.Same(updated, library.Snapshot());
    }

    [Fact]
    public void ApprovedRemainingGeometryCanBeReusedAsPhysicalStock()
    {
        var library = new SheetStockLibrary();
        var source = Standard("warm", 12, 6, 1, new("Steel", 2, "Blue")) with { GrainDegrees = 90 };
        var snapshot = library.Set(source);
        MultiSheetPart cut = Item(Box(6, 6), new("Steel", 2));
        var plan = MultiSheetNesting.Preview(snapshot, [cut], new(Placement: Touching));
        Verify(plan, [cut], Touching);
        var expected = Assert.Single(plan.Remnants);
        Assert.Empty(plan.RemnantFindings);
        Assert.Equal(36, expected.Entry.Measurements.UsableAreaMm2);
        Assert.Equal(6, expected.Entry.Measurements.WidthMm);
        Assert.Equal(6, expected.Entry.Measurements.HeightMm);
        Assert.Equal(source.Id, expected.Entry.Sheet.ParentStockId);
        Assert.Equal(source.Material, expected.Entry.Sheet.Material);
        Assert.Equal(source.GrainDegrees, expected.Entry.Sheet.GrainDegrees);
        Assert.Single(library.Snapshot().Entries);

        var stored = library.Approve(plan);
        Assert.Equal(0, Quantity(stored, source));
        Assert.Equal(1, Quantity(stored, expected.Entry.Sheet));
        Assert.Equal(2, stored.Entries.Length);
        var next = MultiSheetNesting.Preview(stored, [cut],
            new(Selection: StockSelection.RemnantsOnly, Placement: Touching));
        Assert.Equal(expected.Entry.Sheet.Id, Assert.Single(next.Sheets).StockId);
        Assert.Empty(next.Remnants);
        Assert.Equal(0, Quantity(library.Approve(next), expected.Entry.Sheet));

        var belowThreshold = MultiSheetNesting.Preview(snapshot, [cut],
            new(MinimumRemnantAreaMm2: 37, Placement: Touching));
        Assert.Empty(belowThreshold.Remnants);
    }

    [Fact]
    public void ASeveredSheetCreatesSeparateStockPiecesWithTheCorrectTotalArea()
    {
        var library = new SheetStockLibrary();
        var shape = new PartGeometry([Loop(new(0, 0), new(2, 0), new(2, 4), new(8, 4), new(8, 0), new(10, 0),
            new(10, 10), new(8, 10), new(8, 6), new(2, 6), new(2, 10), new(0, 10))], [], ContourFillRule.EvenOdd);
        var source = Remnant("bridge", shape);
        library.Set(source);
        MultiSheetPart part = Item(Box(6, 2));

        var plan = MultiSheetNesting.Preview(library.Snapshot(), [part], new(Placement: Touching));

        Verify(plan, [part], Touching);
        Assert.Equal(3, plan.Remnants.Length);
        Assert.Equal(40, plan.Remnants.Sum(remnant => remnant.Entry.Measurements.UsableAreaMm2));
        Assert.All(plan.Remnants, remnant => Assert.Single(remnant.Entry.Sheet.Geometry.OuterContours));
        Assert.Equal(3, library.Approve(plan).Entries.Count(entry => entry.Sheet.Quantity == 1));
    }

    [Fact]
    public void RemnantsExcludeHolesPlacedPartsAndTheCutterSweep()
    {
        var library = new SheetStockLibrary();
        var donor = Remnant("perforated", new([Rect(0, 0, 12, 8)], [Rect(8, 2, 10, 5)], ContourFillRule.EvenOdd));
        library.Set(donor);
        MultiSheetPart cut = Item(Box(3, 3));
        var trace = new Contour(Guid.NewGuid(), false, [new LineSegment(new(2, 1), new(4, 1))]);
        cut = cut with { Part = cut.Part with { Spec = cut.Part.Spec with { Toolpaths = [trace], ToolRadiusMm = 0.25 } } };
        var options = Touching with { EdgePaddingMm = 0.1 };
        var plan = MultiSheetNesting.Preview(library.Snapshot(), [cut], new(Placement: options));
        Verify(plan, [cut], options);

        var physical = Assert.Single(plan.Sheets);
        var placement = Assert.Single(physical.Placements);
        var origin = placement.Transform.Apply(new(1, 1));
        var kerf = placement.Transform.Apply(new(4.12, 1));
        StockEntry safe = Assert.Single(plan.Remnants).Entry;
        Assert.True(safe.Measurements.UsableAreaMm2 < 81);
        Assert.False(Inside(safe.Sheet.Geometry, origin));
        Assert.False(Inside(safe.Sheet.Geometry, kerf));
        Assert.False(Inside(safe.Sheet.Geometry, new(9, 3)));
        Assert.True(Inside(safe.Sheet.Geometry, new(11, 7)));
    }

    [Fact]
    public void StockRejectsOpenAndTouchingBoundariesWithoutChangingTheCatalog()
    {
        var library = new SheetStockLibrary();
        var snapshot = library.Snapshot();
        var open = new Contour(Guid.NewGuid(), false, [new LineSegment(new(0, 0), new(5, 5))]);
        Assert.Throws<ArgumentException>(() => library.Set(Remnant("open", new([open], [], ContourFillRule.EvenOdd))));
        Assert.Throws<ArgumentException>(() =>
            library.Set(Remnant("touch", new([Rect(0, 0, 10, 10)], [Rect(0, 2, 4, 5)], ContourFillRule.EvenOdd))));
        Assert.Same(snapshot, library.Snapshot());
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MultiSheetNesting.Preview(snapshot, [], cancellationToken: stop.Token));
    }

    [Fact]
    public void StockCodesAreUniqueAndAdministrativeRemovalInvalidatesPreviews()
    {
        var library = new SheetStockLibrary();
        var source = Standard("A-01", 4, 4, 1);
        var snapshot = library.Set(source);
        var preview = MultiSheetNesting.Preview(snapshot, [Item(Box(4, 4))], new(Placement: Touching));
        Assert.Throws<ArgumentException>(() => library.Set(Standard(" a-01 ", 3, 8, 1)));
        Assert.Same(snapshot, library.Snapshot());

        Assert.True(library.Remove(source.Id));
        Assert.False(library.Remove(source.Id));
        Assert.Empty(library.Snapshot().Entries);
        Assert.Equal(snapshot.Revision + 1, library.Snapshot().Revision);
        Assert.Throws<StockConflictException>(() => library.Approve(preview));
    }

    [Fact]
    public async Task JsonLibraryPreservesCurvesAndSerializesConcurrentApprovals()
    {
        string file = Path.Combine(Path.GetTempPath(), $"nestingpro-stock-{Guid.NewGuid():N}.json");
        try
        {
            var first = SheetStockLibrary.Open(file);
            var outer = Circle(10);
            var original = Remnant("original", new([outer], [Rect(-2, -1, 2, 1)], ContourFillRule.EvenOdd))
                with { Material = new("Chrome", 1.5, "Mirror", "Finished"), GrainDegrees = 45 };
            first.Set(original);
            var second = SheetStockLibrary.Open(file);
            var loaded = second.Snapshot();
            StockEntry same = Assert.Single(loaded.Entries);
            Assert.Equal(original.Material, same.Sheet.Material);
            Assert.Equal(original.GrainDegrees, same.Sheet.GrainDegrees);
            Assert.Equal(outer.Id, same.Sheet.Geometry.OuterContours[0].Id);
            Assert.Equal(outer.Segments.ToArray(), same.Sheet.Geometry.OuterContours[0].Segments.ToArray());
            Assert.Equal(outer.ProtectedCornerNodes.Order(), same.Sheet.Geometry.OuterContours[0].ProtectedCornerNodes.Order());
            Assert.Equal(20, same.Measurements.WidthMm);
            Assert.InRange(same.Measurements.UsableAreaMm2, 306.05, 306.25);

            byte[] before = File.ReadAllBytes(file);
            MultiSheetPart part = Item(Box(2, 2));
            var plan = MultiSheetNesting.Preview(loaded, [part], new(Placement: Touching));
            Verify(plan, [part], Touching);
            Assert.Equal(before, File.ReadAllBytes(file));
            Assert.NotEmpty(plan.Remnants);
            Assert.True(plan.Remnants.Sum(remnant => remnant.Entry.Measurements.UsableAreaMm2) < same.Measurements.UsableAreaMm2 - 4);

            bool[] results = await Task.WhenAll(Task.Run(() => Approve(first, plan)), Task.Run(() => Approve(second, plan)));
            Assert.Single(results, value => value);
            var final = SheetStockLibrary.Open(file).Snapshot();
            Assert.Equal(loaded.InventoryId, final.InventoryId);
            Assert.Equal(loaded.Revision + 1, final.Revision);
            Assert.Equal(0, Quantity(final, original));
            Assert.Equal(plan.Remnants.Length, final.Entries.Count(entry => entry.Sheet.ParentStockId == original.Id));
        }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".lock");
        }

        static bool Approve(SheetStockLibrary library, MultiSheetPlan plan)
        {
            try { library.Approve(plan); return true; }
            catch (StockConflictException) { return false; }
        }
    }

    private static void Verify(MultiSheetPlan plan, MultiSheetPart[] input, TrueShapeOptions options)
    {
        Assert.Equal(input.Select(Id).Order(), plan.Sheets.SelectMany(sheet => sheet.Placements).Select(cut => cut.Id)
            .Concat(plan.Unplaced.Select(item => item.PartId)).Concat(plan.ContainerObjectIds)
            .Concat(plan.ExcludedObjectIds).Order());
        foreach (MultiSheetLayout sheet in plan.Sheets)
        {
            Assert.True(sheet.Validation.IsValid);
            var ids = sheet.Placements.Select(p => p.Id).ToHashSet();
            var verified = PlacementValidation.Validate(sheet.Sheet.Material,
                input.Where(item => ids.Contains(Id(item))).Select(item => item.Part.Spec), sheet.Placements,
                new(options.MinimumGapMm, options.EdgePaddingMm, options.ToleranceMm, sheet.Sheet.GrainDegrees,
                    options.AllowCommonLine));
            Assert.True(verified.IsValid, string.Join(", ", verified.Findings));
        }
    }

    private static bool Inside(PartGeometry shape, PointMm point) => shape.OuterContours.Concat(shape.InnerContours)
        .Count(contour => PolygonOperations.Locate(point, BezierFlattener.Flatten(contour, 0.001)) != PolygonLocation.Outside) % 2 == 1;

    private static int Quantity(StockSnapshot snapshot, StockSheet stock) =>
        snapshot.Entries.Single(entry => entry.Sheet.Id == stock.Id).Sheet.Quantity;

    private static StockSheet Standard(string code, double width, double height, int quantity, StockMaterial? material = null) =>
        StockSheet.Rectangle(Guid.NewGuid(), code, new SheetSize(width, height), quantity, material);
    private static StockSheet Remnant(string code, PartGeometry geometry) =>
        new(Guid.NewGuid(), code, StockSheetKind.Remnant, geometry, 1);
    private static Guid Id(MultiSheetPart part) => part.Part.Spec.Id;
    private static MultiSheetPart Item(PartGeometry geometry, StockMaterial? material = null,
        double[]? angles = null, NestingObjectRole role = NestingObjectRole.Part, double? grain = null) =>
        new(new NestingPart(new CutPartSpec(Guid.NewGuid(), geometry, angles is null ? [0] : [.. angles], grain)), material, role);
    private static PartGeometry Box(double width, double height) => new([Rect(0, 0, width, height)], [], ContourFillRule.EvenOdd);
    private static Contour Rect(double left, double bottom, double right, double top) =>
        Loop(new(left, bottom), new(right, bottom), new(right, top), new(left, top));
    private static Contour Loop(params PointMm[] points) =>
        new(Guid.NewGuid(), true, points.Select((point, index) => new LineSegment(point, points[(index + 1) % points.Length])));

    private static Contour Circle(double radius)
    {
        double t = radius * 0.5522847498307936;
        var a = new PointMm(radius, 0);
        var b = new PointMm(0, radius);
        var c = new PointMm(-radius, 0);
        var d = new PointMm(0, -radius);
        return new Contour(Guid.NewGuid(), true, [
            new CubicBezier(a, new(radius, t), new(t, radius), b),
            new CubicBezier(b, new(-t, radius), new(-radius, t), c),
            new CubicBezier(c, new(-radius, -t), new(-t, -radius), d),
            new CubicBezier(d, new(t, -radius), new(radius, -t), a)], ImmutableHashSet.Create(1));
    }
}
