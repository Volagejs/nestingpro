using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Validation;

namespace NestingPro.Tests;

public sealed class TBoneTests
{
    [Theory]
    [InlineData(TBoneDirection.AlongFirstEdge, 15, 17)]
    [InlineData(TBoneDirection.AlongSecondEdge, 17, 15)]
    [InlineData(TBoneDirection.AlongShortestEdge, 17, 15)]
    [InlineData(TBoneDirection.AlongLongestEdge, 15, 17)]
    [InlineData(TBoneDirection.Automatic, 15, 17)]
    public void RightAngleUsesAnIncidentEdgeAndKeepsOneJoinAtTheOriginalNode(
        TBoneDirection direction, double centerX, double centerY)
    {
        Contour hole = Polygon(new(15, 15), new(40, 15), new(40, 45), new(15, 45));
        PartGeometry geometry = Material(hole);
        var result = CornerRelief.Apply(geometry, Options(direction), [new CornerNode(hole.Id, 0)]);
        AppliedRelief relief = Assert.Single(result.Applied);
        Assert.Equal(new PointMm(centerX, centerY), relief.Center);
        Assert.Equal(2, relief.RadiusMm, 9);
        Assert.Equal(Math.PI, Math.Abs(relief.SweepRadians), 9);
        if (centerX == 15)
        {
            Assert.Equal(new PointMm(15, 19), relief.Entry);
            Assert.Equal(new PointMm(15, 15), relief.Exit);
            Assert.Contains(relief.Arc, curve => curve.Start.X < 14 || curve.End.X < 14);
        }
        else
        {
            Assert.Equal(new PointMm(15, 15), relief.Entry);
            Assert.Equal(new PointMm(19, 15), relief.Exit);
            Assert.Contains(relief.Arc, curve => curve.Start.Y < 14 || curve.End.Y < 14);
        }

        Contour output = Assert.Single(result.CutGeometry.InnerContours);
        Assert.True(output.IsClosed);
        Assert.Equal(hole.Id, output.Id);
        Assert.Same(geometry.OuterContours[0], result.CutGeometry.OuterContours[0]);
        Assert.True(GeometryValidator.Validate(output.Id, result.CutGeometry).IsValid);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    public void ObliqueCornersChooseFarCircleExitOnTheOppositeEdgeOnlyWhenItExists(double angle)
    {
        var vertex = new PointMm(25, 25);
        double angleRadians = angle * Math.PI / 180;
        Contour hole = Polygon(vertex, new(50, 25),
            new(25 + 25 * Math.Cos(angleRadians), 25 + 25 * Math.Sin(angleRadians)));
        var result = CornerRelief.Apply(Material(hole), Options(TBoneDirection.AlongFirstEdge), [new CornerNode(hole.Id, 0)]);
        AppliedRelief relief = Assert.Single(result.Applied);
        Assert.Equal(4, Distance(vertex, relief.Entry), 8);
        Assert.Equal(Math.Max(0, 4 * Math.Cos(angleRadians)), Distance(vertex, relief.Exit), 8);
        Assert.Equal(2, Distance(vertex, relief.Center), 8);
        Assert.True(GeometryValidator.Validate(hole.Id, result.CutGeometry).IsValid);
    }

    [Fact]
    public void ManualDirectionCommitsToMatchingRayAndSkipsTheBisector()
    {
        Contour hole = Polygon(new(15, 15), new(40, 15), new(40, 45), new(15, 45));
        PartGeometry geometry = Material(hole);
        var node = new CornerNode(hole.Id, 0);
        var options = Options(TBoneDirection.ManualDirection);
        var matched = CornerRelief.Apply(geometry, options with { ManualDirectionDegrees = 450.005 }, [node]);
        Assert.Equal(new PointMm(15, 17), Assert.Single(matched.Applied).Center);

        var unmatched = CornerRelief.Apply(geometry, options with { ManualDirectionDegrees = 45 }, [node]);
        Assert.Empty(unmatched.Applied);
        Assert.Single(unmatched.Skipped);
        Assert.Same(geometry, unmatched.CutGeometry);
    }

    [Fact]
    public void LongestEdgeUsesBowedCubicLengthAndPreservesUneditedSegments()
    {
        PointMm[] points = [new(20, 20), new(30, 20), new(30, 50), new(5, 50), new(5, 20), new(14, 20)];
        var edges = points.Take(points.Length - 1)
            .Select((point, i) => (CurveSegment)new LineSegment(point, points[i + 1])).ToList();
        // The first edge's six-millimetre chord is shorter than its neighbor's
        // ten-millimetre line. The actual bowed Bézier is longer than both.
        edges.Add(new CubicBezier(points[^1], new(8, 30), new(20, 30), points[0]));
        Contour hole = new(Guid.NewGuid(), true, edges);
        var result = CornerRelief.Apply(Material(hole), Options(TBoneDirection.AlongLongestEdge) with { Size = 0.5 },
            [new CornerNode(hole.Id, 0)]);
        Assert.Equal(new PointMm(20, 20.5), Assert.Single(result.Applied).Center);
        Contour output = Assert.Single(result.CutGeometry.InnerContours);
        Assert.Contains(output.Segments, segment => ReferenceEquals(edges[1], segment));
        Assert.True(GeometryValidator.Validate(hole.Id, result.CutGeometry).IsValid);
    }

    [Fact]
    public void ReapplyingAtThePreservedJoinDoesNotGrowTheCut()
    {
        Contour hole = Polygon(new(15, 15), new(40, 15), new(40, 45), new(15, 45));
        var node = new CornerNode(hole.Id, 0);
        var settings = Options(TBoneDirection.AlongFirstEdge);
        var first = CornerRelief.Apply(Material(hole), settings, [node]);
        Assert.Single(first.Applied);
        Assert.Equal(hole.Segments[0].Start, first.CutGeometry.InnerContours[0].Segments[0].Start);

        var repeated = CornerRelief.Apply(first.CutGeometry, settings, [node]);
        Assert.Empty(repeated.Applied);
        Assert.Equal(ReliefSkipReason.Protected, Assert.Single(repeated.Skipped).Reason);
        Assert.Same(first.CutGeometry, repeated.CutGeometry);
    }

    [Fact]
    public void MirroringAndReversingWindingKeepTheSamePhysicalEdge()
    {
        PointMm[] source = [new(15, 15), new(40, 15), new(40, 45), new(15, 45)];
        Contour hole = Polygon(source);
        var settings = Options(TBoneDirection.AlongLongestEdge);
        AppliedRelief first = Assert.Single(CornerRelief.Apply(Material(hole), settings,
            [new CornerNode(hole.Id, 0)]).Applied);

        PointMm[] reflected = [source[0], source[3], source[2], source[1]];
        Contour mirroredHole = Polygon(reflected.Select(point => new PointMm(60 - point.X, point.Y)).ToArray());
        AppliedRelief mirrored = Assert.Single(CornerRelief.Apply(Material(mirroredHole), settings,
            [new CornerNode(mirroredHole.Id, 0)]).Applied);
        Assert.Equal(new PointMm(60 - first.Center.X, first.Center.Y), mirrored.Center);
        Assert.Equal(Math.Abs(first.SweepRadians), Math.Abs(mirrored.SweepRadians), 8);
        Assert.Equal(mirroredHole.Segments[0].Start, mirrored.Entry);
    }

    private static CornerReliefOptions Options(TBoneDirection direction) =>
        new(ReliefMethod.TBone, 2, ReliefSizeType.Radius, Direction: direction);

    private static PartGeometry Material(Contour opening) =>
        new([Polygon(new(0, 0), new(70, 0), new(70, 70), new(0, 70))], [opening], ContourFillRule.EvenOdd);

    private static Contour Polygon(params PointMm[] points) =>
        new(Guid.NewGuid(), true, points.Select((point, i) => new LineSegment(point, points[(i + 1) % points.Length])));

    private static double Distance(PointMm first, PointMm second) =>
        double.Hypot(first.X - second.X, first.Y - second.Y);
}
