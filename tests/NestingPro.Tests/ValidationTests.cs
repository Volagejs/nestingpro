using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Tests;

public sealed class ValidationTests
{
    [Fact]
    public void ReportsSourceRestrictionsAndMisclassifiedHole()
    {
        Contour outer = Box(0, 0, 20, 20);
        Contour labelledHole = Box(2, 2, 5, 5);
        var geometry = new PartGeometry([outer], [labelledHole], ContourFillRule.NonZero);
        var result = GeometryValidator.Validate(Guid.NewGuid(), geometry,
            restrictions: SourceRestrictions.Locked | SourceRestrictions.PowerClip);
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.LockedShape);
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.PowerClip);
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.IncorrectBoundaryRole);
    }

    [Fact]
    public void ReportsTinyHoleAndAnOpenPathWithSelfIntersection()
    {
        Contour outer = Box(0, 0, 20, 20);
        Contour small = Box(2, 2, 0.005, 8);
        Contour open = ContourFrom(false, (23, 0), (25, 2), (23, 2), (25, 0));
        var result = GeometryValidator.Validate(Guid.NewGuid(),
            new PartGeometry([outer, open], [small], ContourFillRule.EvenOdd));
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.SmallHole && issue.SubjectId == small.Id);
        Assert.Contains(result.Findings, issue => issue.ContourIssue == GeometryIssueCode.OpenContour);
        Assert.Contains(result.Findings, issue => issue.ContourIssue == GeometryIssueCode.SelfIntersection);
    }

    [Fact]
    public void DetectsDoubleCutsAcrossSeparateOpenPaths()
    {
        Contour open = ContourFrom(false, (1, 0), (5, 0));
        Contour overlapping = ContourFrom(false, (2, 0), (7, 0));
        var findings = GeometryValidator.Inspect([open, overlapping], ContourFillRule.EvenOdd, 0.001).Issues;
        Assert.Contains(findings, issue => issue.Code == GeometryIssueCode.OverlappingEdges &&
            issue.ContourId == open.Id && issue.OtherContourId == overlapping.Id);
    }

    [Fact]
    public void DetectsMaterialOverlapButAllowsAnIslandInsideAnAvailablePartHole()
    {
        var spec = new CutPartSpec(Guid.NewGuid(), new PartGeometry([Box(0, 0, 20, 20)],
            [Box(4, 4, 12, 12)], ContourFillRule.EvenOdd), [0]);
        var inside = new CutPartSpec(Guid.NewGuid(), Region(Box(0, 0, 3, 3)), [0]);
        var sheet = Region(Box(0, 0, 40, 40));
        var options = new SheetValidationOptions(2, 2);
        Assert.True(PlacementValidation.Validate(sheet, [spec, inside],
            [At(spec, 2, 2), At(inside, 8, 8)], options).IsValid);
        Assert.Contains(PlacementValidation.Validate(sheet, [spec, inside],
            [At(spec, 2, 2), At(inside, 4, 8)], options).Findings,
            issue => issue.Code == ValidationCode.Overlap);
    }

    [Fact]
    public void RealContourGapAndSheetHolesAreChecked()
    {
        var a = new CutPartSpec(Guid.NewGuid(), Region(Box(0, 0, 2, 2)), [0]);
        var b = new CutPartSpec(Guid.NewGuid(), Region(Box(0, 0, 2, 2)), [0]);
        var sheet = new PartGeometry([Box(0, 0, 40, 40)], [Box(20, 20, 5, 5)], ContourFillRule.EvenOdd);
        var options = new SheetValidationOptions(2, 2);

        Assert.True(PlacementValidation.Validate(sheet, [a, b], [At(a, 2, 2), At(b, 6, 2)], options).IsValid);
        Assert.Contains(PlacementValidation.Validate(sheet, [a, b], [At(a, 2, 2), At(b, 5.999, 2)], options).Findings,
            issue => issue.Code == ValidationCode.PartClearance);
        Assert.Contains(PlacementValidation.Validate(sheet, [a, b], [At(a, 1, 2), At(b, 22, 22)], options).Findings,
            issue => issue.Code == ValidationCode.OutsideSheet);
        Assert.Contains(PlacementValidation.Validate(sheet, [a], [At(a, 1, 2)], options).Findings,
            issue => issue.Code == ValidationCode.EdgeClearance);
    }

    [Fact]
    public void SharedEdgeIsReportedWithoutMistakingItForMaterialOverlap()
    {
        var a = new CutPartSpec(Guid.NewGuid(), Region(Box(0, 0, 2, 2)), [0]);
        var b = a with { Id = Guid.NewGuid() };
        var sheet = Region(Box(0, 0, 40, 40));
        CutPlacement[] placements = [At(a, 2, 2), At(b, 4, 2)];
        var result = PlacementValidation.Validate(sheet, [a, b], placements, new(0, 0));
        Assert.Equal(ValidationCode.DuplicateCut, Assert.Single(result.Findings).Code);
        Assert.True(PlacementValidation.Validate(sheet, [a, b], placements, new(0, 0, AllowCommonLine: true)).IsValid);
    }

    [Fact]
    public void RejectsToolRadiusEncroachmentAndInvalidPlacementLedger()
    {
        var a = new CutPartSpec(Guid.NewGuid(), Region(Box(0, 0, 4, 4)), [0], 0,
            [ContourFrom(false, (-0.1, 0), (0, 0))], 1);
        var b = new CutPartSpec(Guid.NewGuid(), Region(Box(0, 0, 1, 1)), [0]);
        var sheet = Region(Box(0, 0, 40, 40));
        var result = PlacementValidation.Validate(sheet, [a, b],
            [At(a, 0.2, 6, 90), At(a, 20, 20), new CutPlacement(Guid.NewGuid(), default)], new(0, 0, SheetGrainDegrees: 0));
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.UnsafeToolpath);
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.Rotation);
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.Grain);
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.UnknownPart);
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.DuplicatePart);
        Assert.Contains(result.Findings, issue => issue.Code == ValidationCode.MissingPart);
    }

    [Fact]
    public void RejectsIntersectingSweptPathsEvenWhenBothNominalPartsAndCutsClearMaterial()
    {
        var material = Region(Box(0, 0, 10, 10));
        var first = new CutPartSpec(Guid.NewGuid(), material, [0], Toolpaths:
            [ContourFrom(false, (12, 3), (12, 8))], ToolRadiusMm: 0.4);
        var second = new CutPartSpec(Guid.NewGuid(), material, [0], Toolpaths:
            [ContourFrom(false, (-1.6, 3), (-1.6, 8))], ToolRadiusMm: 0.4);
        var sheet = Region(Box(0, 0, 50, 50));
        CutPlacement[] positions = [At(first, 10, 10), At(second, 24, 10)];

        var wide = PlacementValidation.Validate(sheet, [first, second], positions, new(0, 0));
        var overlap = Assert.Single(wide.Findings);
        Assert.Equal(ValidationCode.ToolpathSweepOverlap, overlap.Code);
        Assert.Equal(first.Id, overlap.SubjectId);
        Assert.Equal(second.Id, overlap.OtherId);
        Assert.True(PlacementValidation.Validate(sheet,
            [first with { ToolRadiusMm = 0.1 }, second with { ToolRadiusMm = 0.1 }], positions, new(0, 0)).IsValid);
    }

    [Fact]
    public void PermitsLeadJoinButRejectsAnOverlappingIntervalOnTheSamePart()
    {
        var primary = ContourFrom(false, (-4, 3), (0, 3));
        var joining = ContourFrom(false, (-6, 3), (-4, 3));
        var retraced = ContourFrom(false, (-6, 3), (-3, 3));
        var part = new CutPartSpec(Guid.NewGuid(), Region(Box(0, 0, 10, 10)), [0],
            Toolpaths: [primary, joining], ToolRadiusMm: 0.25);
        var sheet = Region(Box(0, 0, 50, 50));
        CutPlacement[] positions = [At(part, 10, 10)];
        Assert.True(PlacementValidation.Validate(sheet, [part], positions, new(0, 0)).IsValid);

        var duplicate = Assert.Single(PlacementValidation.Validate(sheet,
            [part with { Toolpaths = [primary, retraced] }], positions, new(0, 0)).Findings);
        Assert.Equal(ValidationCode.DuplicateCut, duplicate.Code);
        Assert.Equal(primary.Id, duplicate.SubjectId);
        Assert.Equal(retraced.Id, duplicate.OtherId);
    }

    private static CutPlacement At(CutPartSpec part, double x, double y, double angle = 0) =>
        new(part.Id, new RigidTransform(new PointMm(x, y), angle, default));

    [Fact]
    public void ValidatesReportedBézierGeometryAgainstTheOriginalRigidTransform()
    {
        var arc = new CubicBezier(new(0, 0), new(0, 2), new(4, 2), new(4, 0));
        var outline = new Contour(Guid.NewGuid(), true, [arc, new LineSegment(arc.End, arc.Start)]);
        var part = new CutPartSpec(Guid.NewGuid(), Region(outline), [0]);
        var placement = At(part, 5, 5);
        PointMm Move(PointMm p) => new(p.X + 5, p.Y + 5);
        var copy = new CubicBezier(Move(arc.Start), Move(arc.Control1), Move(arc.Control2), Move(arc.End));
        PartGeometry Reported(CubicBezier cubic) => Region(new Contour(outline.Id, true,
            [cubic, new LineSegment(cubic.End, cubic.Start)]));
        var sheet = Region(Box(0, 0, 40, 40));
        Assert.True(PlacementValidation.Validate(sheet, [part], [placement with { ReportedGeometry = Reported(copy) }], new(0, 0)).IsValid);
        var changed = copy with { Control1 = new PointMm(5, 8) };
        var result = PlacementValidation.Validate(sheet, [part], [placement with { ReportedGeometry = Reported(changed) }], new(0, 0));
        Assert.Equal(ValidationCode.GeometryChanged, Assert.Single(result.Findings).Code);
    }

    private static PartGeometry Region(Contour boundary) => new([boundary], [], ContourFillRule.EvenOdd);

    private static Contour Box(double x, double y, double width, double height) =>
        ContourFrom(true, (x, y), (x + width, y), (x + width, y + height), (x, y + height));

    private static Contour ContourFrom(bool closed, params (double X, double Y)[] coordinates)
    {
        PointMm[] points = coordinates.Select(point => new PointMm(point.X, point.Y)).ToArray();
        int count = closed ? points.Length : points.Length - 1;
        return new Contour(Guid.NewGuid(), closed, Enumerable.Range(0, count)
            .Select(i => new LineSegment(points[i], points[(i + 1) % points.Length])));
    }
}
