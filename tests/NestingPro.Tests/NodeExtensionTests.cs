using NestingPro.Core;
using NestingPro.Geometry.Kerf;
using NestingPro.Geometry.NodeExtension;
using NestingPro.Geometry.Validation;
using LeadExtension = NestingPro.Geometry.NodeExtension.NodeExtension;

namespace NestingPro.Tests;

public sealed class NodeExtensionTests
{
    [Fact]
    public void StraightLeadInAndCircularLeadOutAreSeparateOpenPaths()
    {
        Contour outer = Box(0, 0, 20, 20);
        var nominal = Region(outer);
        var start = new ToolpathAnchor(outer.Id, 0, 0.5);
        var end = new ToolpathAnchor(outer.Id, 2, 0.5);
        var result = LeadExtension.Create(nominal, new(
            new(start, 4, ExtensionStyle.Straight),
            new(end, 3 * Math.PI / 2, ExtensionStyle.Circular)),
            new(Sheet: Region(Box(-15, -15, 35, 35))));

        Assert.True(result.IsValid, Explain(result));
        Assert.Same(nominal, result.NominalGeometry);
        Assert.Same(outer, Assert.Single(result.NominalGeometry.OuterContours));
        Assert.Equal(2, result.Toolpaths.Length);
        Assert.All(result.Toolpaths, path => Assert.False(path.IsClosed));
        var inLine = Assert.IsType<LineSegment>(Assert.Single(result.LeadIn!.Path.Segments));
        Near(new PointMm(10, -4), inLine.Start);
        Near(new PointMm(10, 0), inLine.End);

        ExtensionPath lead = result.LeadOut!;
        Near(new PointMm(10, 23), lead.ArcCenter!.Value);
        Assert.Equal(3, lead.ArcRadiusMm!.Value, 10);
        var arc = Assert.IsType<CubicBezier>(lead.Path.Segments[0]);
        Near(new PointMm(10, 20), arc.Start);
        Assert.Equal(arc.Start.Y, arc.Control1.Y, 9);
        Assert.True(arc.Control1.X < arc.Start.X);
        Assert.All(lead.Path.Segments, segment => Assert.IsType<CubicBezier>(segment));
        Near(new PointMm(7, 23), lead.Path.Segments[^1].End);
    }

    [Fact]
    public void TangentialStartAndEndUseOutgoingAndIncomingDirectionsAtTheSameVertex()
    {
        Contour outline = Box(0, 0, 20, 20);
        var anchor = new ToolpathAnchor(outline.Id, 0);
        var result = LeadExtension.Create(Region(outline), new(
            new(anchor, 2, ExtensionStyle.Tangential),
            new(anchor, 3, ExtensionStyle.Tangential)));

        Assert.True(result.IsValid, Explain(result));
        Assert.Equal(new PointMm(-2, 0), result.LeadIn!.Path.Segments[0].Start);
        Assert.Equal(new PointMm(0, 0), result.LeadIn.Path.Segments[0].End);
        Assert.Equal(new PointMm(0, 0), result.LeadOut!.Path.Segments[0].Start);
        Assert.Equal(new PointMm(0, -3), result.LeadOut.Path.Segments[0].End);
    }

    [Fact]
    public void CircularLeadInKeepsTheTangentAtEntry()
    {
        Contour outline = Box(0, 0, 20, 20);
        var result = LeadExtension.Create(Region(outline), new(
            new(new ToolpathAnchor(outline.Id, 0, 0.5), 4 * Math.PI / 3,
                ExtensionStyle.Circular, AngleDegrees: 60), null));

        Assert.True(result.IsValid, Explain(result));
        ExtensionPath lead = result.LeadIn!;
        Near(new PointMm(10, -4), lead.ArcCenter!.Value);
        Assert.Equal(4, lead.ArcRadiusMm!.Value, 10);
        Assert.Equal(60, Math.Abs(lead.ArcSweepDegrees!.Value), 10);
        var last = Assert.IsType<CubicBezier>(lead.Path.Segments[^1]);
        Near(new PointMm(10, 0), last.End);
        Assert.Equal(last.End.Y, last.Control2.Y, 9);
        Assert.True(last.Control2.X < last.End.X);
    }

    [Fact]
    public void ABezierAnchorUsesTheTruePointAndProtectsTheOriginalControls()
    {
        var original = new CubicBezier(new(0, 0), new(8, -4), new(12, -4), new(20, 0));
        var shape = new Contour(Guid.NewGuid(), true, [original,
            new LineSegment(original.End, new PointMm(20, 20)),
            new LineSegment(new PointMm(20, 20), new PointMm(0, 20)),
            new LineSegment(new PointMm(0, 20), original.Start)]);
        var result = LeadExtension.Create(Region(shape), new(
            new(new ToolpathAnchor(shape.Id, 0, 0.5), 2, ExtensionStyle.Straight), null));

        Assert.True(result.IsValid, Explain(result));
        Assert.Same(original, result.NominalGeometry.OuterContours[0].Segments[0]);
        var line = Assert.IsType<LineSegment>(Assert.Single(result.LeadIn!.Path.Segments));
        Near(new PointMm(10, -3), line.End);
        Near(new PointMm(10, -5), line.Start);

        var curved = LeadExtension.Create(Region(shape), new(
            new(new ToolpathAnchor(shape.Id, 0, 0.5), 2 * Math.PI, ExtensionStyle.Circular), null));
        Assert.True(curved.IsValid, Explain(curved));
        Assert.Same(original, curved.NominalGeometry.OuterContours[0].Segments[0]);
        Near(new PointMm(10, -3), curved.LeadIn!.Path.Segments[^1].End);
    }

    [Fact]
    public void CircularLeadsFollowRotationAndTranslationOfTheirSource()
    {
        Contour flat = Box(0, 0, 20, 20);
        Contour rotated = Loop(Map(new PointMm(0, 0)), Map(new PointMm(20, 0)),
            Map(new PointMm(20, 20)), Map(new PointMm(0, 20)));
        ExtensionLead request = new(new ToolpathAnchor(flat.Id, 0, 0.5), 4 * Math.PI / 3,
            ExtensionStyle.Circular, AngleDegrees: 60);
        var baseline = LeadExtension.Create(Region(flat), new(request, null));
        var transformed = LeadExtension.Create(Region(rotated), new(request with
        {
            Anchor = request.Anchor with { ContourId = rotated.Id }
        }, null));
        Assert.True(baseline.IsValid, Explain(baseline));
        Assert.True(transformed.IsValid, Explain(transformed));
        Near(Map(baseline.LeadIn!.ArcCenter!.Value), transformed.LeadIn!.ArcCenter!.Value);
        Near(Map(baseline.LeadIn.Path.Segments[^1].End), transformed.LeadIn.Path.Segments[^1].End);

        static PointMm Map(PointMm point) =>
            new PointMm(100 + (3 * point.X - 4 * point.Y) / 5, -100 + (4 * point.X + 3 * point.Y) / 5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UsesHoleWasteSideForEitherWinding(bool reverse)
    {
        var outside = Box(0, 0, 32, 30);
        var hole = Box(4, 4, 20, 19, reverse);
        int edge = Enumerable.Range(0, hole.Segments.Length)
            .Single(index => hole.Segments[index].Start.Y == 4 && hole.Segments[index].End.Y == 4);
        var anchor = new ToolpathAnchor(hole.Id, edge, 0.5);
        var result = LeadExtension.Create(Region(outside, hole), new(
            new(anchor, 4, ExtensionStyle.Straight), null));

        Assert.True(result.IsValid, Explain(result));
        Near(new PointMm(12, 8), result.LeadIn!.Path.Segments[0].Start);
        Near(new PointMm(12, 4), result.LeadIn.Path.Segments[0].End);
    }

    [Fact]
    public void RejectsCrossingMaterialAndAnInteriorTangentThatRetracesTheCut()
    {
        Contour outline = Box(0, 0, 20, 20);
        var nominal = Region(outline);
        var anchor = new ToolpathAnchor(outline.Id, 0, 0.5);
        var next = new ToolpathAnchor(outline.Id, 1, 0.5);
        var wrongSide = LeadExtension.Create(nominal, new(
            new(anchor, 2, ExtensionStyle.Straight, ExtensionSide.Left),
            new(next, 2, ExtensionStyle.Straight)));
        Assert.False(wrongSide.IsValid);
        Assert.Empty(wrongSide.Toolpaths);
        Assert.Contains(wrongSide.Issues, issue => issue.Code == NodeExtensionIssueCode.EntersKeptMaterial &&
            issue.End == ExtensionEnd.Start);

        var overlap = LeadExtension.Create(nominal, new(new(anchor, 2, ExtensionStyle.Tangential), null));
        Assert.False(overlap.IsValid);
        Assert.Contains(overlap.Issues, issue => issue.Code == NodeExtensionIssueCode.EntersKeptMaterial);
    }

    [Fact]
    public void ChecksObstacleAndSheetMarginsWithTheSweptToolRadius()
    {
        Contour outline = Box(0, 0, 20, 20);
        var nominal = Region(outline);
        var settings = new NodeExtensionOptions(new(new ToolpathAnchor(outline.Id, 0, 0.5), 6,
            ExtensionStyle.Straight), null);
        var environment = new ExtensionClearance(Sheet: Region(Box(-5, -6.7, 25, 25)),
            OtherParts: [Region(Box(10.8, -8, 12, -2))], EdgePaddingMm: 0.1, PartGapMm: 0.2);
        var withoutTool = LeadExtension.Create(nominal, settings, environment);
        Assert.True(withoutTool.IsValid, Explain(withoutTool));

        var withTool = LeadExtension.Create(nominal, settings, environment with { ToolRadiusMm = 0.65 });
        Assert.False(withTool.IsValid);
        Assert.Contains(withTool.Issues, issue => issue.Code == NodeExtensionIssueCode.OutsideUsableSheet);
        Assert.Contains(withTool.Issues, issue => issue.Code == NodeExtensionIssueCode.TouchesOtherPart);
        Assert.Empty(withTool.Toolpaths);
    }

    [Fact]
    public void DetectsCrossingThroughAForbiddenSheetHoleBetweenSafeEndpoints()
    {
        Contour outline = Box(0, 0, 20, 20);
        var nominal = Region(outline);
        var settings = new NodeExtensionOptions(new(new ToolpathAnchor(outline.Id, 0, 0.5), 7,
            ExtensionStyle.Straight), null);
        var sheet = new ExtensionClearance(Sheet: Region(Box(-5, -10, 25, 25), Box(9, -5, 11, -3)));
        var result = LeadExtension.Create(nominal, settings, sheet);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == NodeExtensionIssueCode.OutsideUsableSheet);
    }

    [Fact]
    public void PreventsLeadInAndOutFromCuttingTheSameEdgeTwice()
    {
        Contour outline = Box(0, 0, 20, 20);
        var lead = new ExtensionLead(new ToolpathAnchor(outline.Id, 0, 0.5), 3, ExtensionStyle.Straight);
        var result = LeadExtension.Create(Region(outline), new(lead, lead));
        Assert.False(result.IsValid);
        Assert.Equal(NodeExtensionIssueCode.LeadsIntersect, Assert.Single(result.Issues).Code);
        Assert.Empty(result.Toolpaths);
    }

    [Fact]
    public void OriginalContourAndOpenLeadsTravelTogetherThroughPlacementValidation()
    {
        Contour outline = Box(0, 0, 20, 20);
        var nominal = Region(outline);
        var extension = LeadExtension.Create(nominal, new(
            new(new ToolpathAnchor(outline.Id, 0, 0.5), 5, ExtensionStyle.Straight), null));
        var part = new CutPartSpec(Guid.NewGuid(), extension.NominalGeometry, [0, 180], Toolpaths: extension.Toolpaths);
        var sheet = Region(Box(0, 0, 40, 40));
        var transform = new RigidTransform(new PointMm(5, 2), 0, default);
        var placed = new CutPlacement(part.Id, transform);
        Assert.True(PlacementValidation.Validate(sheet, [part with { Toolpaths = [] }], [placed], new(0, 0)).IsValid);
        var validation = PlacementValidation.Validate(sheet, [part], [placed], new(0, 0));
        Assert.Contains(validation.Findings, finding => finding.Code == ValidationCode.UnsafeToolpath);
    }

    [Fact]
    public void KerfLeadAttachesToTheToolCenterAndCarriesItsCutterRadiusIntoPlacement()
    {
        var nominal = Region(Box(0, 0, 20, 20));
        var kerf = KerfCompensation.Apply(nominal, new(new KerfTool.Cnc(2)));
        Assert.True(kerf.IsValid, string.Join(", ", kerf.Findings));
        Contour tool = Assert.Single(kerf.ToolCenterPaths);
        int bottom = Enumerable.Range(0, tool.Segments.Length).Single(index =>
            tool.Segments[index] is LineSegment edge && Math.Abs(edge.Start.Y + 1) < 1e-8 &&
            Math.Abs(edge.End.Y + 1) < 1e-8 && Math.Abs(edge.End.X - edge.Start.X) > 10);
        var request = new NodeExtensionOptions(new(new ToolpathAnchor(tool.Id, bottom, 0.5), 3,
            ExtensionStyle.Straight), null);
        var tightSheet = new ExtensionClearance(Sheet: Region(Box(-10, -4.5, 40, 40)));
        var blocked = LeadExtension.CreateForKerf(kerf, request, tightSheet);
        Assert.Contains(blocked.Issues, issue => issue.Code == NodeExtensionIssueCode.OutsideUsableSheet);
        Assert.Empty(blocked.Toolpaths);

        var sheet = Region(Box(-10, -9, 40, 40));
        var accepted = LeadExtension.CreateForKerf(kerf, request, new(Sheet: sheet));
        Assert.True(accepted.IsValid, Explain(accepted));
        Assert.Same(nominal, accepted.NominalGeometry);
        var lead = Assert.Single(accepted.Toolpaths);
        Near(new PointMm(10, -4), lead.Segments[0].Start);
        Near(new PointMm(10, -1), lead.Segments[^1].End);
        var spec = kerf.ToPlacementSpec(Guid.NewGuid());
        spec = spec with { Toolpaths = spec.Toolpaths.AddRange(accepted.Toolpaths) };
        Assert.True(PlacementValidation.Validate(sheet, [spec], [new(spec.Id, default)], new(0, 0)).IsValid);
    }

    [Fact]
    public void RejectsAKerfLeadThatWouldEnterTheKeptNominalPart()
    {
        var nominal = Region(Box(0, 0, 20, 20));
        var kerf = KerfCompensation.Apply(nominal, new(new KerfTool.Cnc(2), KerfSide.Inside));
        Assert.True(kerf.IsValid, string.Join(", ", kerf.Findings));
        Contour tool = Assert.Single(kerf.ToolCenterPaths);
        var request = new NodeExtensionOptions(new(new ToolpathAnchor(tool.Id, 0, 0.5), 3,
            ExtensionStyle.Straight), null);
        var result = LeadExtension.CreateForKerf(kerf, request);
        Assert.Contains(result.Issues, issue => issue.Code == NodeExtensionIssueCode.EntersKeptMaterial);
        Assert.Empty(result.Toolpaths);
    }

    [Fact]
    public void RejectsUnknownAnchorsInvalidNominalAndCancellation()
    {
        var outer = Box(0, 0, 20, 20);
        var requested = new NodeExtensionOptions(new(new ToolpathAnchor(outer.Id, 9), 3, ExtensionStyle.Straight), null);
        var result = LeadExtension.Create(Region(outer), requested);
        Assert.Equal(NodeExtensionIssueCode.AnchorNotFound, Assert.Single(result.Issues).Code);

        var crossing = Loop(new(0, 0), new(10, 10), new(0, 10), new(10, 0));
        var invalid = LeadExtension.Create(Region(crossing), requested);
        Assert.Equal(NodeExtensionIssueCode.InvalidNominalGeometry, Assert.Single(invalid.Issues).Code);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => LeadExtension.Create(Region(outer), requested,
            cancellationToken: cancellation.Token));
    }

    private static PartGeometry Region(Contour outer, params Contour[] holes) =>
        new([outer], [..holes], ContourFillRule.EvenOdd);

    private static Contour Box(double left, double bottom, double right, double top, bool reverse = false) =>
        reverse ? Loop(new(left, bottom), new(left, top), new(right, top), new(right, bottom))
            : Loop(new(left, bottom), new(right, bottom), new(right, top), new(left, top));

    private static Contour Loop(params PointMm[] vertices) => new(Guid.NewGuid(), true,
        vertices.Select((point, index) => new LineSegment(point, vertices[(index + 1) % vertices.Length])));

    private static void Near(PointMm a, PointMm b) =>
        Assert.InRange(double.Hypot(a.X - b.X, a.Y - b.Y), 0, 1e-8);

    private static string Explain(NodeExtensionResult result) => string.Join(", ", result.Issues);
}
