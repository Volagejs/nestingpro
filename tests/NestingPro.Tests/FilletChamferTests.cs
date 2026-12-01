using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Validation;

namespace NestingPro.Tests;

public sealed class FilletChamferTests
{
    [Fact]
    public void StandardRightAngleFilletHasExactRadiusTangencyAndLocalBounds()
    {
        Contour box = Rectangle(20, 24);
        var geometry = Region(box);
        var result = CornerRelief.Apply(geometry, Fillet(2), [new CornerNode(box.Id, 0)]);
        AppliedRelief fillet = Assert.Single(result.Applied);
        Near(new PointMm(2, 2), fillet.Center);
        Near(new PointMm(0, 2), fillet.Entry);
        Near(new PointMm(2, 0), fillet.Exit);
        Assert.Equal(Math.PI / 2, fillet.SweepRadians, 10);
        AssertTangency(fillet, new(0, -1), new(1, 0));
        Assert.Contains(result.CutGeometry.OuterContours[0].Segments,
            segment => ReferenceEquals(segment, box.Segments[1]));
        Assert.True(GeometryValidator.Validate(Guid.Empty, result.CutGeometry).IsValid);
    }

    [Fact]
    public void InvertedFilletHasSameTrimsAndReversedCurvature()
    {
        Contour contour = Rectangle(20, 24);
        var geometry = Region(contour);
        CornerNode[] selection = [new(contour.Id, 0)];
        var standard = Assert.Single(CornerRelief.Apply(geometry, Fillet(2), selection).Applied);
        var inverted = Assert.Single(CornerRelief.Apply(geometry,
            Fillet(2) with { Method = ReliefMethod.InvertedFillet }, selection).Applied);
        Assert.Equal(standard.Entry, inverted.Entry);
        Assert.Equal(standard.Exit, inverted.Exit);
        Assert.Equal(-standard.SweepRadians, inverted.SweepRadians, 10);
        Near(default, inverted.Center);
        PointMm normalMid = MidpointOfArc(standard);
        PointMm invertedMid = MidpointOfArc(inverted);
        Assert.True(normalMid.X + normalMid.Y < 2);
        Assert.True(invertedMid.X + invertedMid.Y > 2);
    }

    [Fact]
    public void CircularFilletFitsARealCubicAndTheRetainedCurveRemainsBezier()
    {
        var outgoing = new CubicBezier(new(0, 0), new(7, 0), new(14, 2), new(21, 2));
        var upper = new CubicBezier(new(21, 22), new(14, 22), new(7, 25), new(0, 24));
        var contour = new Contour(Guid.NewGuid(), true,
            [outgoing, new LineSegment(outgoing.End, upper.Start), upper, new LineSegment(upper.End, outgoing.Start)]);
        var geometry = Region(contour);
        var result = CornerRelief.Apply(geometry, Fillet(3), [new CornerNode(contour.Id, 0)]);
        var applied = Assert.Single(result.Applied);
        var retained = Assert.IsType<CubicBezier>(result.CutGeometry.OuterContours[0].Segments[0]);
        Assert.Contains(result.CutGeometry.OuterContours[0].Segments, segment => ReferenceEquals(segment, upper));
        AssertTangency(applied, new(0, -1), Unit(retained.Control1.X - retained.Start.X, retained.Control1.Y - retained.Start.Y));
        double t = applied.Exit.X / 21;
        Assert.InRange(t, 0.1, 0.2);
        Assert.Equal(6 * t * t - 4 * t * t * t, applied.Exit.Y, 8);
    }

    [Fact]
    public void FilletOnlyReducesRadiusWhenAuthorized()
    {
        Contour contour = Rectangle(6, 5);
        var source = Region(contour);
        CornerNode[] chosen = [new(contour.Id, 0)];
        var skipped = CornerRelief.Apply(source, Fillet(15), chosen);
        Assert.Empty(skipped.Applied);
        Assert.Same(source, skipped.CutGeometry);

        var reduced = CornerRelief.Apply(source, Fillet(15) with { AllowRadiusReduction = true }, chosen);
        Assert.Equal(3.75, Assert.Single(reduced.Applied).RadiusMm, 10);
        Assert.True(GeometryValidator.Validate(Guid.Empty, reduced.CutGeometry).IsValid);
    }

    [Fact]
    public void FilletSupportsInnerAndOuterCornersInOneBatchAndPreservesTopology()
    {
        Contour outline = Loop(new(0, 0), new(35, 0), new(35, 12), new(12, 12), new(12, 30), new(0, 30));
        Contour hole = Loop(new(4, 4), new(8, 4), new(8, 8), new(4, 8));
        var source = new PartGeometry([outline], [hole], ContourFillRule.EvenOdd);
        var result = CornerRelief.Apply(source, Fillet(0.5) with { Target = ReliefTarget.All });
        Assert.Equal(10, result.Applied.Length);
        Assert.Empty(result.Skipped);
        Assert.Equal(hole.Id, Assert.Single(result.CutGeometry.InnerContours).Id);
        Assert.True(GeometryValidator.Validate(Guid.Empty, result.CutGeometry).IsValid);
    }

    [Theory]
    [InlineData(ChamferMode.Symmetric, 2, 45)]
    [InlineData(ChamferMode.Asymmetric, 4, 63.43494882292201)]
    [InlineData(ChamferMode.DistanceAngle, 3.4641016151377544, 60)]
    public void ChamferAcceptsSymmetricAsymmetricAndDistanceAngleInputs(ChamferMode mode, double b, double angle)
    {
        Contour contour = Rectangle(20, 24);
        var options = new ChamferOptions(mode, 0.2,
            DistanceB: mode == ChamferMode.Asymmetric ? 0.4 : null,
            AngleDegrees: mode == ChamferMode.DistanceAngle ? angle : null, Units: LengthUnit.Centimetre);
        var result = CornerRelief.Chamfer(Region(contour), options, [new CornerNode(contour.Id, 0)]);
        AppliedChamfer chamfer = Assert.Single(result.Applied);
        Near(new PointMm(0, 2), chamfer.Bevel.Start);
        Near(new PointMm(b, 0), chamfer.Bevel.End);
        Assert.Equal(2, chamfer.DistanceAMm, 9);
        Assert.Equal(b, chamfer.DistanceBMm, 9);
        Assert.Equal(angle, chamfer.AngleDegrees, 8);
        Assert.All(result.CutGeometry.OuterContours[0].Segments, segment => Assert.IsType<LineSegment>(segment));
        Assert.Contains(result.CutGeometry.OuterContours[0].Segments, segment => ReferenceEquals(segment, chamfer.Bevel));
        Assert.Contains(result.CutGeometry.OuterContours[0].Segments,
            segment => ReferenceEquals(segment, contour.Segments[2]));
    }

    [Fact]
    public void ChamferAngleMeetsAnActualCubicWithoutChangingItsUnselectedNeighbors()
    {
        var cubic = new CubicBezier(new(0, 0), new(4, 0), new(8, 1), new(12, 3));
        var contour = new Contour(Guid.NewGuid(), true, [cubic,
            new LineSegment(cubic.End, new(12, 10)), new LineSegment(new(12, 10), new(0, 10)),
            new LineSegment(new(0, 10), cubic.Start)]);
        var result = CornerRelief.Chamfer(Region(contour), new(ChamferMode.DistanceAngle, 2, AngleDegrees: 45),
            [new CornerNode(contour.Id, 0)]);
        var bevel = Assert.Single(result.Applied);
        double t = bevel.Exit.X / 12;
        Assert.Equal(3 * t * t, bevel.Exit.Y, 8);
        Assert.Equal(45, bevel.AngleDegrees, 8);
        Assert.IsType<CubicBezier>(result.CutGeometry.OuterContours[0].Segments[0]);
    }

    [Fact]
    public void ShortChamferAndInfeasibleAngleLeaveOriginalGeometryIntact()
    {
        var contour = Rectangle(4, 4);
        var source = Region(contour);
        CornerNode[] selected = [new(contour.Id, 0)];
        foreach (var options in new[]
        {
            new ChamferOptions(ChamferMode.Asymmetric, 2, DistanceB: 5),
            new ChamferOptions(ChamferMode.DistanceAngle, 2, AngleDegrees: 100)
        })
        {
            var result = CornerRelief.Chamfer(source, options, selected);
            Assert.Empty(result.Applied);
            Assert.Same(source, result.CutGeometry);
            Assert.Equal(ReliefSkipReason.NoUniqueIntersection, Assert.Single(result.Skipped).Reason);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => CornerRelief.Chamfer(source, new(ChamferMode.Asymmetric, 2)));
    }

    [Fact]
    public void NewChamferJoinsAreProtectedAcrossSubsequentCornerTools()
    {
        var source = Region(Rectangle(12, 10));
        var first = CornerRelief.Chamfer(source, new(ChamferMode.Symmetric, 0.8));
        Assert.Equal(4, first.Applied.Length);
        var repeat = CornerRelief.Apply(first.CutGeometry, Fillet(0.25));
        Assert.Empty(repeat.Applied);
        Assert.Same(first.CutGeometry, repeat.CutGeometry);
        Assert.All(repeat.Skipped, item => Assert.Equal(ReliefSkipReason.Protected, item.Reason));
    }

    private static CornerReliefOptions Fillet(double radius) =>
        new(ReliefMethod.Fillet, radius, ReliefSizeType.Radius, Target: ReliefTarget.Outer);
    private static PartGeometry Region(Contour contour) => new([contour], [], ContourFillRule.EvenOdd);
    private static Contour Rectangle(double x, double y) => Loop(new(0, 0), new(x, 0), new(x, y), new(0, y));
    private static Contour Loop(params PointMm[] nodes) => new(Guid.NewGuid(), true,
        nodes.Select((node, index) => new LineSegment(node, nodes[(index + 1) % nodes.Length])));

    private static void Near(PointMm expected, PointMm value) =>
        Assert.InRange(double.Hypot(expected.X - value.X, expected.Y - value.Y), 0, 1e-7);

    private static Direction2 Unit(double x, double y) => new(x / double.Hypot(x, y), y / double.Hypot(x, y));

    private static void AssertTangency(AppliedRelief relief, Direction2 incoming, Direction2 outgoing)
    {
        CubicBezier first = relief.Arc[0], last = relief.Arc[^1];
        var a = Unit(first.Control1.X - first.Start.X, first.Control1.Y - first.Start.Y);
        var b = Unit(last.End.X - last.Control2.X, last.End.Y - last.Control2.Y);
        Assert.InRange(double.Hypot(a.X - incoming.X, a.Y - incoming.Y), 0, 1e-7);
        Assert.InRange(double.Hypot(b.X - outgoing.X, b.Y - outgoing.Y), 0, 1e-7);
    }

    private static PointMm MidpointOfArc(AppliedRelief relief)
    {
        double middle = relief.StartRadians + relief.SweepRadians / 2;
        return new PointMm(relief.Center.X + relief.RadiusMm * Math.Cos(middle),
            relief.Center.Y + relief.RadiusMm * Math.Sin(middle));
    }
}
