using NestingPro.Core;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Validation;
using Xunit;

namespace NestingPro.Tests;

public class ExtraNestingToolsTests
{
    private static readonly TrueShapeOptions Common = new(AllowCommonLine: true);

    [Theory]
    [InlineData(RectangleHeuristic.BestShortSide)]
    [InlineData(RectangleHeuristic.BottomLeft)]
    public void RectanglePresetsApplyGapsAndPaddingAndKeepTheOriginalGeometry(RectangleHeuristic heuristic)
    {
        var preset = new RectanglePreset("shop", Common with { MinimumGapMm = 2, EdgePaddingMm = 1 }, new(heuristic));
        var sheet = Sheet(Box(12, 5));
        NestingPart a = Part(Box(4, 3)), b = Part(Box(4, 3)), c = Part(Box(4, 3));
        var result = RectangleNesting.Place(sheet, [a, b, c], preset.Placement, preset.Packing);

        Verify(sheet, [a, b, c], result, preset.Placement);
        Assert.Equal(new[] { new PointMm(1, 1), new PointMm(7, 1) }, result.Placements.Select(cut => cut.Transform.Translation));
        Assert.Equal(c.Spec.Id, Assert.Single(result.Unplaced).PartId);
    }

    [Fact]
    public void RectangleRotationSupportsSourcePivotsAndGrain()
    {
        var sheet = Sheet(Box(8, 4)) with { GrainDegrees = 90 };
        NestingPart item = Part(Region(Rect(10, 10, 13, 16)), [0, 90]) with { RotationPivot = new(11, 13) };
        item = item with { Spec = item.Spec with { GrainDegrees = 0 } };
        var result = RectangleNesting.Place(sheet, [item], Common);

        Verify(sheet, [item], result, Common);
        RigidTransform transform = Assert.Single(result.Placements).Transform;
        Assert.Equal(90, transform.RotationDegrees);
        Assert.Equal(item.RotationPivot, transform.Pivot);
    }

    [Fact]
    public void RectangleModeChecksTheEntireBoundingBoxAgainstTheActualCustomSheet()
    {
        PartGeometry shape = LShape();
        NestingSheet sheet = Sheet(shape);
        NestingPart l = Part(shape), small = Part(Box(3, 3));
        var trueShape = TrueShapeNesting.Place(sheet, [l], Common);
        var rectangle = RectangleNesting.Place(sheet, [l, small], Common);

        Assert.Single(trueShape.Placements);
        Assert.Equal(small.Spec.Id, Assert.Single(rectangle.Placements).Id);
        Assert.Equal(UnplacedReason.InsufficientSpace, Assert.Single(rectangle.Unplaced).Reason);
        Verify(sheet, [l, small], rectangle, Common);
    }

    [Fact]
    public void RectangleModeFindsSpaceAboveAHoleWhenTheFirstAnchorIsForbidden()
    {
        var sheet = Sheet(Region(Rect(0, 0, 10, 10), Rect(1, 1, 9, 5)));
        NestingPart wide = Part(Box(9, 3));
        var layout = RectangleNesting.Place(sheet, [wide], Common);

        Assert.True(Assert.Single(layout.Placements).Transform.Translation.Y >= 5);
        Verify(sheet, [wide], layout, Common);
    }

    [Fact]
    public void RectangleModeUsesMultiplePhysicalSheets()
    {
        var stock = new SheetStockLibrary();
        var template = Standard(5, 5, 2);
        stock.Set(template);
        MultiSheetPart[] input = [Obj(Part(Box(5, 5))), Obj(Part(Box(5, 5))), Obj(Part(Box(5, 5)))];
        var plan = MultiSheetNesting.Preview(stock.Snapshot(), input, new(Mode: NestingMode.Rectangle, Placement: Common));

        Assert.Equal(2, plan.Sheets.Length);
        Assert.Equal(UnplacedReason.StockUnavailable, Assert.Single(plan.Unplaced).Reason);
        Assert.All(plan.Sheets, sheet => Assert.Equal(template.Id, sheet.StockId));
        VerifyPlan(plan, input, Common);
    }

    [Theory]
    [InlineData(NestingMode.TrueShape)]
    [InlineData(NestingMode.Rectangle)]
    public void FixedPartsAndObstaclesStayAtExactTransformsInBothEngines(NestingMode mode)
    {
        var sheet = Sheet(Box(14, 8));
        var blocked = new RigidTransform(new(5.125001, 1), 0, default);
        NestingPart wall = Part(Box(3, 6)) with { LockedTransform = blocked };
        wall = wall with { Spec = wall.Spec with { IsObstacle = true } };
        var fixedPose = new RigidTransform(new(1, 1), 0, default);
        NestingPart fixedPart = Part(Box(2, 2)) with { LockedTransform = fixedPose };
        NestingPart moving = Part(Box(3, 4));
        var options = Common with { MinimumGapMm = 0.25 };
        TrueShapeResult result = Place(mode, sheet, [moving, wall, fixedPart], options);

        Assert.Equal(blocked, Assert.Single(result.Obstacles).Transform);
        Assert.Equal(fixedPose, result.Placements.Single(part => part.Id == fixedPart.Spec.Id).Transform);
        Assert.Equal(2, result.Placements.Length);
        Assert.Empty(result.Unplaced);
        Verify(sheet, [wall, fixedPart, moving], result, options);
    }

    [Theory]
    [InlineData(NestingMode.TrueShape)]
    [InlineData(NestingMode.Rectangle)]
    public void InvalidFixedPositionsAreRejectedWithoutMovingThem(NestingMode mode)
    {
        NestingSheet sheet = Sheet(Box(10, 10));
        NestingPart locked = Part(Box(3, 3)) with { LockedTransform = new(new(9, 9), 0, default) };
        NestingPart moving = Part(Box(1, 1));
        TrueShapeResult result = Place(mode, sheet, [locked, moving], Common);

        Assert.False(result.Validation.IsValid);
        Assert.Empty(result.Placements);
        Assert.Equal(2, result.Unplaced.Length);
        Assert.All(result.Unplaced, part => Assert.Equal(UnplacedReason.FixedPosition, part.Reason));
    }

    [Fact]
    public void GlobalDefaultsAndColorBatchesKeepExplicitObjectPrecedence()
    {
        MultiSheetPart red = Obj(Part(Box(2, 4)) with
        {
            Spec = new(Guid.NewGuid(), Box(2, 4), default)
        }, new(Color: " Red "));
        MultiSheetPart blue = Obj(Part(Box(1, 1)), new(Color: "blue")) with
        { Settings = new(Approximation: ApproximationProfile.High) };
        var global = new NestingObjectSettings(AllowedAngles: [90], Approximation: ApproximationProfile.Low);
        Assert.Equal(new[] { 90d }, NestingObjects.Resolve(red, global).Part.Spec.AllowedAngles.ToArray());

        var changed = NestingObjects.ApplyToColor([red, blue], "red",
            new(AllowedAngles: [], Approximation: ApproximationProfile.Custom, ToleranceMm: 0.002));
        MultiSheetPart resolved = NestingObjects.Resolve(changed[0], global);
        Assert.Empty(resolved.Part.Spec.AllowedAngles);
        Assert.Equal(0.002, resolved.Part.Spec.ApproximationMm);
        Assert.Equal(0.0005, NestingObjects.Resolve(changed[1], global).Part.Spec.ApproximationMm);
        Assert.Equal(new[] { 0d, 90, 180, 270 }, NestingObjects.AtAngleStep(90).ToArray());
        Assert.Same(blue, changed[1]);
    }

    [Fact]
    public void MultiSheetFixedStockAndProcessSettingsKeepPartsInTheRightGroups()
    {
        var library = new SheetStockLibrary();
        var one = Standard(6, 6);
        var two = Standard(6, 6);
        library.Set(one);
        library.Set(two);
        var obstacle = Obj(Part(Box(2, 6)) with { LockedTransform = new(new(2, 0), 0, default) }) with
        { FixedStockId = one.Id, Settings = new(NestingParticipation.FixedObstacle) };
        var excluded = Obj(Part(Box(6, 6))) with { Settings = new(NestingParticipation.Exclude) };
        var a = Obj(Part(Box(2, 6)));
        var b = Obj(Part(Box(5, 6)));
        var plan = MultiSheetNesting.Preview(library.Snapshot(), [b, obstacle, excluded, a], new(Placement: Common));

        Assert.Equal(2, plan.Sheets.Length);
        Assert.Equal(one.Id, plan.Sheets[0].StockId);
        Assert.Equal(obstacle.Part.Spec.Id, Assert.Single(plan.Sheets[0].Obstacles).Id);
        Assert.Equal(a.Part.Spec.Id, Assert.Single(plan.Sheets[0].Placements).Id);
        Assert.Equal(b.Part.Spec.Id, Assert.Single(plan.Sheets[1].Placements).Id);
        Assert.Equal(excluded.Part.Spec.Id, Assert.Single(plan.ExcludedObjectIds));
        Assert.Empty(plan.Unplaced);
        VerifyPlan(plan, [a, b, excluded, obstacle], Common);
    }

    [Fact]
    public void ObstacleOnlyUnitDoesNotConsumeStockOrBlockOtherUnitsOfTheSameTemplate()
    {
        var library = new SheetStockLibrary();
        var stock = Standard(5, 5, 2);
        StockSnapshot snapshot = library.Set(stock);
        var obstacle = Obj(Part(Box(5, 5)) with { LockedTransform = new(default, 0, default) }, new(Color: "blue")) with
        { FixedStockId = stock.Id, Settings = new(NestingParticipation.FixedObstacle) };
        var item = Obj(Part(Box(5, 5)));
        var preview = MultiSheetNesting.Preview(snapshot, [obstacle, item], new(Placement: Common));

        Assert.Empty(preview.Unplaced);
        Assert.Equal(obstacle.Part.Spec.Id, Assert.Single(preview.ExcludedObjectIds));
        Assert.Equal(item.Part.Spec.Id, Assert.Single(Assert.Single(preview.Sheets).Placements).Id);
        Assert.Equal(1, Assert.Single(library.Approve(preview).Entries).Sheet.Quantity);
    }

    [Fact]
    public void ManualPreviewsDoNotCommitOverlapsOrStaleEditsAndUndoRedoValidMoves()
    {
        NestingSheet sheet = Sheet(Box(15, 10));
        NestingPart a = Part(Box(3, 3)), b = Part(Box(2, 3), [0, 90]);
        var initial = new[] { At(a, sheet, 0, 0), At(b, sheet, 5, 0) };
        var session = new ManualNestingSession([new(sheet)], [Obj(a), Obj(b)], initial,
            new(Placement: Common with { MinimumGapMm = 1 }));

        var overlap = session.Translate([b.Spec.Id], -4, 0);
        Assert.Contains(overlap.Validation.Findings, finding => finding.Code == ValidationCode.Overlap);
        Assert.Throws<InvalidOperationException>(() => session.Commit(overlap));
        Assert.Equal(initial, session.Positions.ToArray());

        var good = session.Translate([b.Spec.Id], 1.25, 2);
        var stale = session.Rotate([b.Spec.Id], 90);
        session.Commit(good);
        Assert.Equal(new PointMm(6.25, 2), session.Positions[1].Transform.Translation);
        Assert.Throws<InvalidOperationException>(() => session.Commit(stale));
        Assert.True(session.Undo());
        Assert.Equal(initial, session.Positions.ToArray());
        Assert.True(session.Redo());
        Assert.Equal(new PointMm(6.25, 2), session.Positions[1].Transform.Translation);

        var badAngle = session.Rotate([b.Spec.Id], 45);
        Assert.Contains(badAngle.Validation.Findings, issue => issue.Code == ValidationCode.Rotation);
        Assert.Contains(session.Rotate([b.Spec.Id], 90).Validation.Findings,
            issue => issue.Code == ValidationCode.PartClearance);
        session.Commit(session.Translate([b.Spec.Id], 1, 0));
        var goodAngle = session.Rotate([b.Spec.Id], 90);
        Assert.True(goodAngle.Validation.IsValid);
        session.Commit(goodAngle);
        session.Commit(session.Rotate([b.Spec.Id], 0, absolute: true));
        Assert.Equal(0, session.Positions[1].Transform.RotationDegrees);
    }

    [Fact]
    public void ManualMultiSelectAlignmentAndCrossSheetMovesAreValidated()
    {
        NestingSheet a = Sheet(Box(14, 14));
        NestingSheet b = Sheet(Box(14, 14));
        NestingPart p = Part(Box(2, 2)), q = Part(Box(2, 2)), reference = Part(Box(1, 1));
        var session = new ManualNestingSession([new(a, new(Color: "blue")), new(b, new(Color: "red"))],
            [Obj(p), Obj(q), Obj(reference, new(Color: "blue"))],
            [At(p, a, 4, 4), At(q, a, 8, 4), At(reference, a, 3, 8)], new(Placement: Common));

        session.Commit(session.Align([p.Spec.Id, q.Spec.Id], ManualAlignment.Left, reference.Spec.Id));
        Assert.Equal(new PointMm(3, 4), session.Positions[0].Transform.Translation);
        Assert.Equal(new PointMm(7, 4), session.Positions[1].Transform.Translation);
        session.Commit(session.Align([p.Spec.Id, q.Spec.Id], ManualAlignment.Bottom));
        session.Commit(session.Translate([p.Spec.Id, q.Spec.Id], 0, 0, b.Id));
        Assert.All(session.Positions.Take(2), position => Assert.Equal(b.Id, position.SheetId));
        var mismatch = session.Translate([reference.Spec.Id], 0, 0, b.Id);
        Assert.Contains(mismatch.Validation.Findings, issue => issue.Code == ValidationCode.StockRestriction);
    }

    [Theory]
    [InlineData(NestingMode.TrueShape)]
    [InlineData(NestingMode.Rectangle)]
    public void ManualLockAndAutomaticRepackKeepThePhysicalPosition(NestingMode mode)
    {
        NestingSheet sheet = Sheet(Box(12, 8));
        NestingPart fixedPart = Part(Box(3, 3)), moving = Part(Box(4, 3));
        var session = new ManualNestingSession([new(sheet)], [Obj(fixedPart), Obj(moving)],
            [At(fixedPart, sheet, 5, 3)], new(Mode: mode, Placement: Common));
        Assert.Equal(moving.Spec.Id, Assert.Single(session.UnplacedObjectIds));
        session.SetLocked([fixedPart.Spec.Id], true);
        var invalid = session.Translate([fixedPart.Spec.Id], 1, 0);
        Assert.Contains(invalid.Validation.Findings, issue => issue.Code == ValidationCode.LockedPosition);
        var repack = session.PreviewAutomatic();
        Assert.True(repack.Validation.IsValid, string.Join(", ", repack.Validation.Findings));
        Assert.Empty(repack.UnplacedObjectIds);
        session.Commit(repack);
        Assert.Equal(2, session.Positions.Length);
        Assert.Equal(At(fixedPart, sheet, 5, 3) with { Locked = true },
            session.Positions.Single(pos => pos.PartId == fixedPart.Spec.Id));
        session.SetLocked([fixedPart.Spec.Id], false);
        Assert.False(session.Positions.Single(pos => pos.PartId == fixedPart.Spec.Id).Locked);
    }

    [Fact]
    public void ManualStockPreviewRecalculatesRemnantsWithoutWritingStock()
    {
        var library = new SheetStockLibrary();
        var standard = Standard(12, 6);
        StockSnapshot snapshot = library.Set(standard);
        MultiSheetPart item = Obj(Part(Box(6, 6)));
        var options = new MultiSheetOptions(Placement: Common);
        var initial = MultiSheetNesting.Preview(snapshot, [item], options);
        Assert.Single(initial.Remnants);
        var editor = ManualNestingSession.FromPreview(initial, [item]);
        editor.Commit(editor.Translate([item.Part.Spec.Id], 3, 0));
        var edited = editor.BuildStockPreview(snapshot, initial);

        Assert.Equal(2, edited.Remnants.Length);
        Assert.All(edited.Remnants, remnant => Assert.Equal(18, remnant.Entry.Measurements.UsableAreaMm2));
        Assert.Same(snapshot, library.Snapshot());
        Assert.Equal(2, library.Approve(edited).Entries.Count(entry => entry.Sheet.Kind == StockSheetKind.Remnant));
        Assert.Throws<StockConflictException>(() => library.Approve(initial));
    }

    [Fact]
    public void StockStatisticsDeductHolesAndMeasurePaddedAreaAndCutLength()
    {
        var library = new SheetStockLibrary();
        StockSnapshot snapshot = library.Set(StockSheet.Rectangle(Guid.NewGuid(), "Test", new(20, 20), 3));
        MultiSheetPart item = Obj(Part(new PartGeometry([Rect(0, 0, 8, 8)], [Rect(2, 2, 6, 6)], ContourFillRule.EvenOdd)));
        var plan = MultiSheetNesting.Preview(snapshot, [item], new(Placement: Common with { EdgePaddingMm = 1 },
            SearchPerSheet: new(MaximumEvaluations: 3)));
        var result = Assert.Single(StockLayoutStatistics.Measure(plan, snapshot, [item], 1));
        Assert.Equal(400, result.TotalAreaMm2);
        Assert.Equal(324, result.UsableAreaMm2);
        Assert.Equal(48, result.PartsAreaMm2);
        Assert.Equal(64, result.EnvelopeAreaMm2);
        Assert.Equal(48, result.CutLengthMm);
        Assert.Equal(276, result.FreeAreaMm2);
        Assert.Equal(2, result.RemainingUnits);
        Assert.Equal(2, result.RemnantCount);
        Assert.Equal(352, result.ReusableAreaMm2);
        Assert.Equal(0, result.WasteAreaMm2);
        Assert.Equal(3, plan.SearchEvaluations);
        Assert.Same(snapshot, library.Snapshot());
    }

    [Theory]
    [InlineData(NestingMode.TrueShape)]
    [InlineData(NestingMode.Rectangle)]
    public void MultiplyGridUsesIndependentSpacingAndAlternatesAllowedRotations(NestingMode mode)
    {
        var stock = new SheetStockLibrary();
        stock.Set(Standard(9, 7));
        NestingPart prototype = Part(Box(2, 2), [0, 180]);
        var result = MultiplyNesting.Preview(stock.Snapshot(), [Obj(prototype)],
            new(CopiesPerSource: 6, Rows: 2, Columns: 3, HorizontalGapMm: 1, VerticalGapMm: 2,
                Arrangement: MultiplyArrangement.AlternatingGrid), new(Mode: mode, Placement: Common));

        Assert.Equal(6, result.PlacedCopyCount);
        Assert.Equal(6, result.Copies.Select(copy => copy.Object.Part.Spec.Id).Distinct().Count());
        Assert.All(result.Copies, copy =>
        {
            Assert.Equal(prototype.Spec.Id, copy.SourceId);
            Assert.Same(prototype.Spec.Geometry, copy.Object.Part.Spec.Geometry);
            Assert.NotEqual(prototype.Spec.Id, copy.Object.Part.Spec.Id);
        });
        var cuts = Assert.Single(result.Plan.Sheets).Placements;
        Assert.Equal(new[] { 0d, 180d, 0d, 180d, 0d, 180d }, cuts.Select(cut => cut.Transform.RotationDegrees));
        Assert.Equal(new[] { 0d, 3d, 6d, 0d, 3d, 6d }, cuts.Select(cut =>
            Math.Min(cut.Transform.Apply(default).X, cut.Transform.Apply(new(2, 2)).X)));
        Assert.Equal(new[] { 0d, 0d, 0d, 4d, 4d, 4d }, cuts.Select(cut =>
            Math.Min(cut.Transform.Apply(default).Y, cut.Transform.Apply(new(2, 2)).Y)));
        VerifyPlan(result.Plan, result.Copies.Select(copy => copy.Object).ToArray(), Common);
    }

    [Fact]
    public void MultiplyMaximumUsesFiniteStockAndReportsConfiguredSearchCap()
    {
        var stock = new SheetStockLibrary();
        stock.Set(Standard(4, 4, 2));
        MultiSheetPart prototype = Obj(Part(Box(2, 2)));
        var snapshot = stock.Snapshot();
        var options = new MultiSheetOptions(Mode: NestingMode.Rectangle, Placement: Common);
        var fitted = MultiplyNesting.Preview(snapshot, [prototype], nesting: options);
        var capped = MultiplyNesting.Preview(snapshot, [prototype], new(MaximumCopies: 3), options);

        Assert.Equal(8, fitted.PlacedCopyCount);
        Assert.Equal(2, fitted.Plan.Sheets.Length);
        Assert.Empty(fitted.Plan.Unplaced);
        Assert.Equal(3, capped.PlacedCopyCount);
        Assert.True(capped.BudgetLimited);
        Assert.Same(snapshot, stock.Snapshot());
        VerifyPlan(fitted.Plan, fitted.Copies.Select(copy => copy.Object).ToArray(), Common);
    }

    [Fact]
    public void MultiplyUsesCompoundGroupGeometryAndRequiresApprovalForMissingRequestedCopies()
    {
        var stock = new SheetStockLibrary();
        stock.Set(Standard(5, 3));
        var group = new PartGeometry([Rect(0, 0, 2, 2), Rect(3, 0, 5, 2)], [], ContourFillRule.EvenOdd);
        NestingPart source = Part(group);
        var result = MultiplyNesting.Preview(stock.Snapshot(), [Obj(source)], new(CopiesPerSource: 3),
            new(Placement: Common));

        Assert.Equal(3, result.Copies.Length);
        Assert.Equal(1, result.PlacedCopyCount);
        Assert.Equal(2, result.Plan.Unplaced.Length);
        Assert.All(result.Copies, copy => Assert.Same(group, copy.Object.Part.Spec.Geometry));
        Assert.Throws<InvalidOperationException>(() => stock.Approve(result.Plan));
        VerifyPlan(result.Plan, result.Copies.Select(copy => copy.Object).ToArray(), Common);
    }

    [Fact]
    public void MultiplyCanUseCustomContainersAndDisablingRotationIsRespected()
    {
        var stock = new SheetStockLibrary();
        MultiSheetPart custom = Obj(Part(LShape())) with { Role = NestingObjectRole.Container };
        MultiSheetPart prototype = Obj(Part(Box(3, 7), [0, 90]));
        MultiSheetPart rotateOnly = Obj(Part(Box(7, 3), [90]));
        var options = new MultiSheetOptions(Mode: NestingMode.Rectangle, Placement: Common);
        var result = MultiplyNesting.Preview(stock.Snapshot(), [prototype], new(CopiesPerSource: 1), options, [custom]);
        var disabled = MultiplyNesting.Preview(stock.Snapshot(), [rotateOnly], new(CopiesPerSource: 1, AutoRotate: false),
            options, [custom]);

        Assert.Equal(1, result.PlacedCopyCount);
        Assert.Equal(custom.Part.Spec.Id, Assert.Single(result.Plan.Sheets).ContainerObjectId);
        Assert.Equal(0, disabled.PlacedCopyCount);
        Assert.Equal(UnplacedReason.Rotation, Assert.Single(disabled.Plan.Unplaced).Reason);
    }

    [Fact]
    public void GridAutoRotationChoosesASmallerCellWhenTwoAnglesFitTheSheet()
    {
        var stock = new SheetStockLibrary();
        stock.Set(Standard(8, 5));
        var prototype = new NestingPart(new(Guid.NewGuid(), Box(2, 4), default));
        var result = MultiplyNesting.Preview(stock.Snapshot(), [Obj(prototype)],
            new(CopiesPerSource: 4, Rows: 2, Columns: 2, Arrangement: MultiplyArrangement.Grid), new(Placement: Common));
        Assert.Equal(4, result.PlacedCopyCount);
        Assert.All(Assert.Single(result.Plan.Sheets).Placements, cut => Assert.Equal(90, cut.Transform.RotationDegrees));
        VerifyPlan(result.Plan, result.Copies.Select(copy => copy.Object).ToArray(), Common);
    }

    private static TrueShapeResult Place(NestingMode mode, NestingSheet sheet, NestingPart[] parts, TrueShapeOptions options) =>
        mode == NestingMode.Rectangle ? RectangleNesting.Place(sheet, parts, options) : TrueShapeNesting.Place(sheet, parts, options);

    private static void Verify(NestingSheet sheet, NestingPart[] input, TrueShapeResult result, TrueShapeOptions options)
    {
        Assert.True(result.Validation.IsValid, string.Join(", ", result.Validation.Findings));
        VerifyCuts(sheet, input, result.Placements.Concat(result.Obstacles).ToArray(), options);
        Assert.Equal(input.Select(part => part.Spec.Id).Order(), result.Placements.Concat(result.Obstacles).Select(cut => cut.Id)
            .Concat(result.Unplaced.Select(item => item.PartId)).Order());
    }

    private static void VerifyPlan(MultiSheetPlan plan, MultiSheetPart[] input, TrueShapeOptions options)
    {
        foreach (MultiSheetLayout layout in plan.Sheets)
            VerifyCuts(layout.Sheet, input.Select(item => item.Part).ToArray(),
                layout.Placements.Concat(layout.Obstacles).ToArray(), options);
        Assert.Equal(input.Select(item => item.Part.Spec.Id).Order(), plan.Sheets.SelectMany(s => s.Placements.Concat(s.Obstacles))
            .Select(cut => cut.Id).Concat(plan.Unplaced.Select(p => p.PartId)).Concat(plan.ExcludedObjectIds)
            .Concat(plan.ContainerObjectIds).Order());
    }

    private static void VerifyCuts(NestingSheet sheet, NestingPart[] input, CutPlacement[] cuts, TrueShapeOptions options)
    {
        var expected = input.Where(part => cuts.Any(cut => cut.Id == part.Spec.Id)).Select(part => part.Spec);
        var validation = PlacementValidation.Validate(sheet.Material, expected, cuts,
            new(options.MinimumGapMm, options.EdgePaddingMm, options.ToleranceMm, sheet.GrainDegrees,
                options.AllowCommonLine, options.AllowInside));
        Assert.True(validation.IsValid, string.Join(", ", validation.Findings));
    }

    private static ManualPosition At(NestingPart part, NestingSheet sheet, double x, double y) =>
        new(part.Spec.Id, sheet.Id, new(new(x, y), 0, part.RotationPivot));
    private static StockSheet Standard(double width, double height, int quantity = 1) =>
        StockSheet.Rectangle(Guid.NewGuid(), Guid.NewGuid().ToString("N"), new(width, height), quantity);
    private static MultiSheetPart Obj(NestingPart part, StockMaterial? material = null) => new(part, material);
    private static NestingSheet Sheet(PartGeometry geometry) => new(Guid.NewGuid(), geometry);
    private static NestingPart Part(PartGeometry geometry, double[]? angles = null) =>
        new(new(Guid.NewGuid(), geometry, angles is null ? [0] : [.. angles]));
    private static PartGeometry Region(Contour outer, params Contour[] holes) => new([outer], [.. holes], ContourFillRule.EvenOdd);
    private static PartGeometry Box(double width, double height) => Region(Rect(0, 0, width, height));
    private static Contour Rect(double x, double y, double r, double t) => Loop(new(x, y), new(r, y), new(r, t), new(x, t));
    private static PartGeometry LShape() => Region(Loop(new(0, 0), new(10, 0), new(10, 4), new(4, 4), new(4, 10), new(0, 10)));
    private static Contour Loop(params PointMm[] points) => new(Guid.NewGuid(), true,
        points.Select((point, index) => new LineSegment(point, points[(index + 1) % points.Length])));
}
