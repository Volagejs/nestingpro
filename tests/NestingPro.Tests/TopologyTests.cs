using NestingPro.Core;
using NestingPro.Geometry;
using NestingPro.Geometry.Topology;
using NestingPro.SmartDivide;

namespace NestingPro.Tests;

public class TopologyTests
{
    [Fact]
    public void Divides888AndRetainsAllNineOriginalContours()
    {
        var source = Enumerable.Range(0, 3).SelectMany(i =>
            new[] { Square(i * 20, 0, 10), Square(i * 20 + 4, 2, 2), Square(i * 20 + 4, 6, 2) }).ToArray();
        var result = PhysicalPartDivider.Divide(source, ContourFillRule.EvenOdd);
        Assert.True(result.CanDivide);
        Assert.Equal(3, result.Parts.Length);
        Assert.All(result.Parts, part => Assert.Equal(2, part.InnerContours.Length));
    }

    [Fact]
    public void KeepsOneThousandIndependentContoursAndTheirHoles()
    {
        var source = Enumerable.Range(0, 1000).SelectMany(i =>
            new[] { Square(i * 20, 0, 10), Square(i * 20 + 4, 2, 2) }).ToArray();
        var result = PhysicalPartDivider.Divide(source, ContourFillRule.EvenOdd);
        Assert.True(result.CanDivide);
        Assert.Equal(1000, result.Parts.Length);
        Assert.All(result.Parts, part => Assert.Single(part.InnerContours));
    }

    [Fact]
    public void DividesAboIntoThreePhysicalPartsWithSevenOriginalContours()
    {
        Contour a = Ring((0, 0), (10, 0), (5, 10));
        Contour aHole = Ring((4, 2), (6, 2), (5, 4));
        Contour b = Square(20, 0, 10);
        Contour bHole1 = Square(22, 2, 2);
        Contour bHole2 = Square(22, 6, 2);
        Contour o = RoundedLoop(40, 0, 10);
        Contour oHole = RoundedLoop(42, 2, 5);
        Contour[] inputs = [bHole2, oHole, a, bHole1, o, aHole, b];

        PhysicalPartDivision result = PhysicalPartDivider.Divide(inputs, ContourFillRule.EvenOdd);
        Assert.True(result.CanDivide);
        Assert.Empty(result.Issues);
        Assert.Equal(3, result.Parts.Length);
        Assert.Same(aHole, Assert.Single(Assert.Single(result.Parts, part => part.OuterContours[0] == a).InnerContours));
        Assert.Equal(2, Assert.Single(result.Parts, part => part.OuterContours[0] == b).InnerContours.Length);
        Assert.Same(oHole, Assert.Single(Assert.Single(result.Parts, part => part.OuterContours[0] == o).InnerContours));
        var output = result.Parts.SelectMany(part => part.OuterContours.Concat(part.InnerContours)).ToArray();
        Assert.Equal(7, output.Length);
        Assert.All(inputs, original => Assert.Contains(output, contour => ReferenceEquals(contour, original)));

        double expectedArea = Area(a) + Area(b) + Area(o) - Area(aHole) - Area(bHole1) - Area(bHole2) - Area(oHole);
        double outputArea = result.Parts.Sum(part => part.OuterContours.Sum(Area) - part.InnerContours.Sum(Area));
        Assert.Equal(expectedArea, outputArea, 8);
    }

    [Theory]
    [InlineData(ContourFillRule.EvenOdd)]
    [InlineData(ContourFillRule.NonZero)]
    public void ComputesDirectOwnershipAcrossFourAlternatingLevels(ContourFillRule rule)
    {
        Contour outer = Square(0, 0, 30);
        Contour hole = Square(4, 4, 22, reverse: true);
        Contour island = Square(8, 8, 14);
        Contour innerHole = Square(12, 12, 6, reverse: true);
        TopologyResult topology = ContourTopology.Analyze([innerHole, island, outer, hole], rule, 0.01);
        Assert.Empty(topology.Issues);
        Assert.Equal(new[] { 0, 1, 2, 3 }, topology.Boundaries.Select(item => item.Depth));
        Assert.Equal(new Guid?[] { null, outer.Id, hole.Id, island.Id },
            topology.Boundaries.Select(item => item.ParentId));
        var result = PhysicalPartDivider.Divide([innerHole, island, outer, hole], rule);
        Assert.Collection(result.Parts,
            part => { Assert.Same(outer, Assert.Single(part.OuterContours)); Assert.Same(hole, Assert.Single(part.InnerContours)); },
            part => { Assert.Same(island, Assert.Single(part.OuterContours)); Assert.Same(innerHole, Assert.Single(part.InnerContours)); });
    }

    [Fact]
    public void SameDirectionNonZeroContourIsNotAHole()
    {
        Contour outer = Square(0, 0, 20, reverse: true);
        Contour inner = Square(5, 5, 5, reverse: true);
        TopologyResult topology = ContourTopology.Analyze([outer, inner], ContourFillRule.NonZero, 0.01);
        Assert.Equal(BoundaryRole.Redundant, topology.Boundaries[1].Role);
        var result = PhysicalPartDivider.Divide([outer, inner], ContourFillRule.NonZero);
        Assert.False(result.CanDivide);
        Assert.Empty(result.Parts);
        Assert.Contains(result.Issues, issue => issue.Code == GeometryIssueCode.RedundantFillBoundary);
    }

    [Fact]
    public void ConcaveNotchDoesNotCreateAHole()
    {
        Contour outline = Ring((0, 0), (10, 0), (10, 10), (7, 10), (7, 3), (3, 3), (3, 10), (0, 10));
        Contour inOpenNotch = Square(4, 5, 2);
        var result = PhysicalPartDivider.Divide([outline, inOpenNotch], ContourFillRule.EvenOdd);
        Assert.Equal(2, result.Parts.Length);
        Assert.All(result.Parts, part => Assert.Empty(part.InnerContours));
    }

    [Fact]
    public void RejectsContiguousOrIntersectingContoursAndSelfIntersections()
    {
        Contour rectangle = Square(0, 0, 10);
        AssertIssue(GeometryIssueCode.TouchingContours, rectangle, Square(10, 10, 1));
        AssertIssue(GeometryIssueCode.CrossingContours, rectangle, Square(9, 9, 2));
        AssertIssue(GeometryIssueCode.OverlappingEdges, rectangle, Square(10, 0, 10));
        AssertIssue(GeometryIssueCode.DuplicateContour, rectangle, Ring((10, 10), (10, 0), (0, 0), (0, 10)));
        AssertIssue(GeometryIssueCode.SelfIntersection, Ring((0, 0), (4, 4), (0, 4), (4, 0)));
        AssertIssue(GeometryIssueCode.ZeroLengthEdge, Ring((0, 0), (0, 0), (4, 0), (0, 4)));
        AssertIssue(GeometryIssueCode.RepeatedVertex, Ring((0, 0), (4, 0), (4, 4), (4, 0), (0, 4)));
    }

    [Fact]
    public void SpatialIndexFindsNearestParentAmongSeparateParts()
    {
        Contour[] outlines = Enumerable.Range(0, 64).Select(i => Square(i * 20, 0, 10)).ToArray();
        Contour[] holes = Enumerable.Range(0, 64).Select(i => Square(i * 20 + 3, 3, 4)).ToArray();
        var result = ContourTopology.Analyze(holes.Concat(outlines), ContourFillRule.EvenOdd, 0.01);
        Assert.Empty(result.Issues);
        var byId = result.Boundaries.ToDictionary(boundary => boundary.Source.Id);
        for (int i = 0; i < holes.Length; i++)
        {
            Assert.Null(byId[outlines[i].Id].ParentId);
            Assert.Equal(outlines[i].Id, byId[holes[i].Id].ParentId);
        }
    }

    [Fact]
    public void PreservesOpenPathsAndKeepsNearbyIndependentStraightParts()
    {
        var open = new Contour(Guid.NewGuid(), false, [new LineSegment(new(0, 0), new(1, 1))]);
        var result = PhysicalPartDivider.Divide([Square(0, 0, 1), Square(1.001, 0, 1), open],
            ContourFillRule.EvenOdd);
        Assert.True(result.CanDivide);
        Assert.Equal(2, result.Parts.Length);
        Assert.Same(open, Assert.Single(result.UnchangedOpenContours));
        Assert.Equal(GeometryIssueCode.OpenContour, Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void RejectsBoundariesWithinTheBezierApproximationError()
    {
        Contour loop = RoundedLoop(0, 0, 10);
        Contour close = Square(4, -1.005, 1);
        var result = PhysicalPartDivider.Divide([loop, close], ContourFillRule.EvenOdd);
        Assert.False(result.CanDivide);
        Assert.Contains(result.Issues, issue => issue.Code == GeometryIssueCode.AmbiguousCurveClearance);
    }

    [Fact]
    public void SupportsCancellationAndRejectsDuplicateIdentifiers()
    {
        Contour contour = Square(0, 0, 10);
        Assert.Throws<ArgumentException>(() => ContourTopology.Analyze([contour, contour], ContourFillRule.EvenOdd, 0.01));
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            ContourTopology.Analyze([contour], ContourFillRule.EvenOdd, 0.01, source.Token));
    }

    [Theory]
    [InlineData("Ö", 2)]
    [InlineData("Ü", 2)]
    [InlineData("İ", 1)]
    [InlineData("Ç", 1)]
    public void CharacterPreserveUsesConfirmedAssociations(string character, int accents)
    {
        Contour body = Square(0, 0, 10);
        Contour hole = Square(3, 3, 4);
        Contour[] marks = Enumerable.Range(0, accents)
            .Select(i => Square(2 + 4 * i, character == "Ç" ? -2 : 12, 1)).ToArray();
        Contour neighbour = Square(11, 12, 1);
        Guid characterId = Guid.NewGuid();
        var associations = marks.Append(body).ToDictionary(contour => contour.Id, _ => characterId);

        var result = CharacterPreserver.Preserve(marks.Append(body).Append(hole).Append(neighbour),
            ContourFillRule.EvenOdd, associations);

        CharacterParts group = Assert.Single(result.Characters);
        Assert.Equal(characterId, group.CharacterId);
        Assert.Equal(accents + 1, group.Parts.Length);
        var bodyPart = Assert.Single(group.Parts, part => part.OuterContours[0] == body);
        Assert.Same(hole, Assert.Single(bodyPart.InnerContours));
        Assert.Same(neighbour, Assert.Single(Assert.Single(result.PartsWithoutCharacter).OuterContours));
    }

    [Fact]
    public void RepairsOnlySuggestStrictContainmentAndReportAppearanceDifferences()
    {
        var red = new SourceAppearance("red", null, "RGB", "Cut");
        var otherLayer = red with { Layer = "Accent" };
        var outer = new SeparatedContour(1, Square(0, 0, 10), red);
        var contained = new SeparatedContour(2, Square(2, 2, 5), otherLayer);
        var separate = new SeparatedContour(3, Square(20, 0, 10), red);
        RepairAnalysis preview = BrokenCurveAnalysis.Analyze([contained, outer, separate]);
        Assert.Empty(preview.Issues);
        var candidate = Assert.Single(preview.Candidates);
        Assert.Same(outer, candidate.Outline);
        Assert.Same(contained, candidate.PotentialHole);
        Assert.True(candidate.AppearanceDiffers);

        var crossing = new SeparatedContour(4, Square(9, 9, 3), red);
        preview = BrokenCurveAnalysis.Analyze([outer, contained, crossing]);
        Assert.Empty(preview.Candidates);
        Assert.Contains(preview.Issues, issue => issue.Code == GeometryIssueCode.CrossingContours);
    }

    private static double Area(Contour c) =>
        Math.Abs(PolygonOperations.SignedArea(BezierFlattener.Flatten(c, 0.01)));

    private static void AssertIssue(GeometryIssueCode expected, params Contour[] contours)
    {
        var result = PhysicalPartDivider.Divide(contours, ContourFillRule.EvenOdd);
        Assert.False(result.CanDivide);
        Assert.Empty(result.Parts);
        Assert.Contains(result.Issues, issue => issue.Code == expected);
    }

    private static Contour RoundedLoop(double x, double y, double size)
    {
        var left = new PointMm(x, y + size / 2);
        var bottom = new PointMm(x + size / 2, y);
        var right = new PointMm(x + size, y + size / 2);
        var top = new PointMm(x + size / 2, y + size);
        return new Contour(Guid.NewGuid(), true,
            [new CubicBezier(left, new(x, y + size / 5), new(x + size / 5, y), bottom),
             new CubicBezier(bottom, new(x + size * 0.8, y), new(x + size, y + size / 5), right),
             new CubicBezier(right, new(x + size, y + size * 0.8), new(x + size * 0.8, y + size), top),
             new CubicBezier(top, new(x + size / 5, y + size), new(x, y + size * 0.8), left)]);
    }

    private static Contour Square(double x, double y, double size, bool reverse = false) =>
        reverse
            ? Ring((x, y), (x, y + size), (x + size, y + size), (x + size, y))
            : Ring((x, y), (x + size, y), (x + size, y + size), (x, y + size));

    private static Contour Ring(params (double X, double Y)[] coordinates)
    {
        PointMm[] points = coordinates.Select(point => new PointMm(point.X, point.Y)).ToArray();
        var segments = points.Select((point, i) => new LineSegment(point, points[(i + 1) % points.Length]));
        return new Contour(Guid.NewGuid(), true, segments);
    }
}
