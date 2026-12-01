using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Validation;
using NestingPro.SmartDivide;

namespace NestingPro.Tests;

public sealed class CornerReliefTests
{
    [Fact]
    public void ClassifiesCutSideAndHoleIndependentlyOfWinding()
    {
        Contour outer = Box(0, 0, 60, 60);
        Contour hole = Box(15, 15, 45, 45);
        foreach (Contour orientation in new[] { hole, Reverse(hole) })
        {
            var geometry = Board(outer, orientation);
            CornerAnalysis result = CornerDetector.Detect(geometry);
            Assert.True(result.Validation.IsValid);
            Assert.All(result.Corners.Where(corner => corner.Node.ContourId == outer.Id),
                corner => Assert.Equal(CornerKind.Outer, corner.Kind));
            Assert.All(result.Corners.Where(corner => corner.Node.ContourId == hole.Id), corner =>
            {
                Assert.Equal(CornerKind.Inner, corner.Kind);
                Assert.Equal(270, corner.MaterialAngleDegrees, 8);
                Assert.Equal(90, Math.Abs(corner.SignedTurnDegrees), 8);
            });

            CornerAnalysis inverse = CornerDetector.Detect(geometry, CutSide.KeepComplement);
            Assert.All(inverse.Corners.Where(corner => corner.Node.ContourId == hole.Id),
                corner => Assert.Equal(CornerKind.Outer, corner.Kind));
        }

        var winding = new PartGeometry([outer], [Reverse(hole)], ContourFillRule.NonZero);
        Assert.True(CornerDetector.Detect(winding).Validation.IsValid);
        Assert.False(CornerDetector.Detect(winding with { InnerContours = [hole] }).Validation.IsValid);
    }

    [Fact]
    public void DogBoneRoundsAllFourHoleCornersAndKeepsOuterContour()
    {
        Contour outer = Box(0, 0, 60, 60);
        var geometry = Board(outer, Box(15, 15, 45, 45));
        CornerReliefResult result = CornerRelief.Apply(geometry, Options(ReliefMethod.DogBone));
        Assert.Equal(4, result.Applied.Length);
        Assert.Empty(result.Skipped);
        Assert.Same(outer, Assert.Single(result.CutGeometry.OuterContours));
        Assert.Same(geometry, result.NominalGeometry);
        Assert.Equal(result.NominalBounds, result.CutBounds);

        Contour cut = Assert.Single(result.CutGeometry.InnerContours);
        Assert.Equal(geometry.InnerContours[0].Id, cut.Id);
        Assert.True(cut.IsClosed);
        Assert.Equal(4, cut.Segments.Count(segment => segment is LineSegment));
        Assert.True(GeometryValidator.Validate(Guid.NewGuid(), result.CutGeometry).IsValid);
        Assert.All(result.Applied, applied =>
        {
            Assert.Equal(applied.OriginalCorner, applied.Center);
            Assert.Equal(2.75, applied.RadiusMm);
            Assert.Equal(1.5 * Math.PI, Math.Abs(applied.SweepRadians), 12);
            AssertArc(applied, 0.01);
        });
    }

    [Fact]
    public void ExtendNodesMatchesOutwardArcAndUsesDifferentGeometryAtSameRadius()
    {
        var source = Board(Box(0, 0, 60, 60), Box(15, 15, 45, 45));
        var selected = new CornerNode(source.InnerContours[0].Id, 0);
        AppliedRelief dog = Assert.Single(CornerRelief.Apply(source, Options(ReliefMethod.DogBone), [selected]).Applied);
        CornerReliefResult result = CornerRelief.Apply(source, Options(ReliefMethod.ExtendNodes), [selected]);
        AppliedRelief extended = Assert.Single(result.Applied);

        double offset = 2.75 / Math.Sqrt(2);
        Near(new PointMm(15 + offset, 15 + offset), extended.Center);
        Near(new PointMm(15, 15 + 2 * offset), extended.Entry);
        Near(new PointMm(15 + 2 * offset, 15), extended.Exit);
        Assert.Equal(Math.PI, Math.Abs(extended.SweepRadians), 12);
        Assert.NotEqual(dog.Center, extended.Center);
        PointMm[] samples = extended.Arc.SelectMany(Samples).ToArray();
        Assert.Contains(samples, point => point.X < 14.3);
        Assert.Contains(samples, point => point.Y < 14.3);
        AssertArc(extended, 0.01);

        Contour original = source.InnerContours[0], cut = result.CutGeometry.InnerContours[0];
        Assert.Contains(cut.Segments, segment => ReferenceEquals(segment, original.Segments[1]));
        Assert.Contains(cut.Segments, segment => ReferenceEquals(segment, original.Segments[2]));
        Assert.DoesNotContain(cut.Segments, segment => segment.Start == extended.OriginalCorner);
    }

    [Fact]
    public void RadiusDiameterToolDiameterUnitsAndClearanceAreExplicit()
    {
        var source = Board(Box(0, 0, 60, 60), Box(15, 15, 45, 45));
        var only = new CornerNode(source.InnerContours[0].Id, 0);
        var options = Options(ReliefMethod.ExtendNodes);
        var diameter = CornerRelief.Apply(source, options with { SizeType = ReliefSizeType.Diameter }, [only]);
        var toolDiameter = CornerRelief.Apply(source, options with
        {
            Size = 0.275, Units = LengthUnit.Centimetre, SizeType = ReliefSizeType.ToolDiameter, ClearanceMm = 0.25
        }, [only]);
        Assert.Equal(1.375, Assert.Single(diameter.Applied).RadiusMm, 12);
        Assert.Equal(1.625, Assert.Single(toolDiameter.Applied).RadiusMm, 12);
        Assert.Throws<ArgumentOutOfRangeException>(() => CornerRelief.Apply(source, options with { ExtensionOffsetMm = 1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => CornerRelief.Apply(source, options with { Size = double.NaN }));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(60)]
    [InlineData(90)]
    [InlineData(120)]
    public void ProcessesNonRightAnglesWithAnalyticLineIntersections(double openingAngle)
    {
        double half = openingAngle * Math.PI / 360;
        var vertex = new PointMm(25, 25);
        Contour opening = Loop(vertex, new(25 + 22 * Math.Cos(half), 25 - 22 * Math.Sin(half)),
            new(25 + 22 * Math.Cos(half), 25 + 22 * Math.Sin(half)));
        var source = Board(Box(0, 0, 65, 65), opening);
        var only = new CornerNode(opening.Id, 0);
        var detected = Assert.Single(CornerDetector.Detect(source).Corners, corner => corner.Node == only);
        Assert.Equal(360 - openingAngle, detected.MaterialAngleDegrees, 10);
        Assert.Equal(180 - openingAngle, Math.Abs(detected.SignedTurnDegrees), 10);
        var result = CornerRelief.Apply(source, Options(ReliefMethod.ExtendNodes), [only]);
        var applied = Assert.Single(result.Applied);
        Assert.Equal(2 * applied.RadiusMm * Math.Cos(half), Distance(vertex, applied.Entry), 9);
        Assert.Equal(2 * applied.RadiusMm * Math.Cos(half), Distance(vertex, applied.Exit), 9);
        AssertArc(applied, 0.01);
        var dogBone = Assert.Single(CornerRelief.Apply(source, Options(ReliefMethod.DogBone), [only]).Applied);
        Assert.Equal(dogBone.RadiusMm, Distance(vertex, dogBone.Entry), 9);
        AssertArc(dogBone, 0.01);
    }

    [Fact]
    public void FiltersByTurnAndSelectedNodeInsteadOfMaterialAngle()
    {
        Contour outer = Loop(new(0, 0), new(20, 0), new(40, 1), new(40, 30), new(0, 30));
        var shallow = new CornerNode(outer.Id, 1);
        var invalid = new CornerNode(outer.Id, 90);
        var options = Options(ReliefMethod.DogBone) with { Target = ReliefTarget.Outer };
        var result = CornerRelief.Apply(Board(outer), options, [shallow, invalid]);
        Assert.Empty(result.Applied);
        Assert.Contains(result.Skipped, skip => skip.Node == shallow && skip.Reason == ReliefSkipReason.AngleOrTarget);
        Assert.Contains(result.Skipped, skip => skip.Node == invalid && skip.Reason == ReliefSkipReason.UnknownNode);
        var allowed = CornerRelief.Apply(Board(outer), options with { MinTurnDegrees = 2, MaxTurnDegrees = 5 }, [shallow]);
        Assert.Single(allowed.Applied);
    }

    [Fact]
    public void DetectsReflexNodesOnLAndUAndSupportsOuterTipRelief()
    {
        Contour l = Loop(new(0, 0), new(45, 0), new(45, 15), new(15, 15), new(15, 45), new(0, 45));
        Contour u = Loop(new(0, 0), new(45, 0), new(45, 45), new(32, 45), new(32, 15), new(13, 15), new(13, 45), new(0, 45));
        Assert.Single(CornerRelief.Apply(Board(l), Options(ReliefMethod.DogBone)).Applied);
        Assert.Equal(2, CornerRelief.Apply(Board(u), Options(ReliefMethod.ExtendNodes)).Applied.Length);

        Contour diamond = Loop(new(0, 20), new(20, 0), new(40, 20), new(20, 40));
        var output = CornerRelief.Apply(Board(diamond), Options(ReliefMethod.DogBone) with { Target = ReliefTarget.Outer },
            [new CornerNode(diamond.Id, 0)]);
        var outside = Assert.Single(output.Applied);
        Assert.Equal(Math.PI / 2, Math.Abs(outside.SweepRadians), 10);
        Assert.Equal(0, output.NominalBounds!.Value.Minimum.X);
        Assert.True(output.CutBounds!.Value.Minimum.X > 1.9);
        var complement = CornerRelief.Apply(Board(diamond), Options(ReliefMethod.ExtendNodes) with
        { CutSide = CutSide.KeepComplement }, [new CornerNode(diamond.Id, 0)]);
        var extension = Assert.Single(complement.Applied);
        Assert.Contains(extension.Arc.SelectMany(Samples), p => p.Y - 20 > p.X + 0.25);
    }

    [Fact]
    public void CubicIntersectionTrimsWithDeCasteljauAndPreservesOtherNativeSegments()
    {
        var original = new CubicBezier(new(20, 20), new(28, 20), new(36, 24), new(44, 24));
        var untouched = new CubicBezier(new(44, 44), new(36, 44), new(28, 47), new(20, 45));
        var hole = new Contour(Guid.NewGuid(), true,
            [original, new LineSegment(original.End, untouched.Start), untouched, new LineSegment(untouched.End, original.Start)]);
        var input = Board(Box(0, 0, 65, 65), hole);
        var node = new CornerNode(hole.Id, 0);
        var corner = Assert.Single(CornerDetector.Detect(input).Corners, candidate => candidate.Node == node);
        Assert.Equal(90, Math.Abs(corner.SignedTurnDegrees), 9);
        CornerReliefResult result = CornerRelief.Apply(input, Options(ReliefMethod.ExtendNodes), [node]);
        var applied = Assert.Single(result.Applied);
        AssertArc(applied, 0.01);

        var cut = Assert.Single(result.CutGeometry.InnerContours);
        var kept = Assert.IsType<CubicBezier>(cut.Segments.First(segment => segment.Start == applied.Exit));
        double trimParameter = (kept.Start.X - 20) / 24;
        Near(Evaluate(original, trimParameter + (1 - trimParameter) / 2), Evaluate(kept, 0.5));
        Assert.Contains(cut.Segments, segment => ReferenceEquals(segment, untouched));
    }

    [Fact]
    public void SmoothCubicNodesStayUnchangedAndProcessedArcsAreProtectedOnRepeat()
    {
        const double h = 0.5522847498307936;
        var a = new PointMm(10, 0);
        var b = new PointMm(0, 10);
        var c = new PointMm(-10, 0);
        var d = new PointMm(0, -10);
        var circle = new Contour(Guid.NewGuid(), true,
            [new CubicBezier(a, new(10, 10*h), new(10*h, 10), b),
             new CubicBezier(b, new(-10*h, 10), new(-10, 10*h), c),
             new CubicBezier(c, new(-10, -10*h), new(-10*h, -10), d),
             new CubicBezier(d, new(10*h, -10), new(10, -10*h), a)]);
        Assert.All(CornerDetector.Detect(Board(circle)).Corners, corner => Assert.Equal(CornerKind.Smooth, corner.Kind));

        var source = Board(Box(0, 0, 60, 60), Box(15, 15, 45, 45));
        var options = Options(ReliefMethod.ExtendNodes);
        var first = CornerRelief.Apply(source, options);
        var repeat = CornerRelief.Apply(first.CutGeometry, options);
        Assert.Empty(repeat.Applied);
        Assert.Contains(repeat.Skipped, skip => skip.Reason == ReliefSkipReason.Protected);
        Assert.Same(first.CutGeometry, repeat.CutGeometry);
    }

    [Fact]
    public void RotationReflectionAndReverseWindingPreserveReliefLocation()
    {
        var outer = Box(0, 0, 60, 60);
        var hole = Box(15, 15, 45, 45);
        var options = Options(ReliefMethod.ExtendNodes);
        var source = CornerRelief.Apply(Board(outer, hole), options);
        Assert.Equal(4, source.Applied.Length);
        PointMm Transform(PointMm p) => new(250 - (p.X * 3 - p.Y * 4) / 5, -300 + (p.X * 4 + p.Y * 3) / 5);
        CornerReliefResult transformed = CornerRelief.Apply(Board(Map(outer, Transform), Reverse(Map(hole, Transform))), options);
        Assert.Equal(4, transformed.Applied.Length);
        Assert.All(source.Applied, expected => Assert.Contains(transformed.Applied, actual =>
            Distance(Transform(expected.Center), actual.Center) < 1e-7 &&
            Math.Abs(Math.Abs(expected.SweepRadians) - Math.Abs(actual.SweepRadians)) < 1e-7));
    }

    [Fact]
    public void SkipsShortEdgesAndProtectsWebsAndOtherBoundaries()
    {
        var outer = Box(0, 0, 40, 40);
        var thin = Box(1.5, 1.5, 16.5, 16.5);
        var only = new CornerNode(thin.Id, 0);
        var baseline = Options(ReliefMethod.DogBone) with { Size = 1 };
        Assert.Single(CornerRelief.Apply(Board(outer, thin), baseline, [only]).Applied);
        var narrow = CornerRelief.Apply(Board(outer, thin), baseline with { MinimumWebMm = 0.75 }, [only]);
        Assert.Equal(ReliefSkipReason.MinimumWeb, Assert.Single(narrow.Skipped).Reason);
        var unsafeCut = CornerRelief.Apply(Board(outer, thin), baseline with { Size = 2 }, [only]);
        Assert.Equal(ReliefSkipReason.UnsafeTopology, Assert.Single(unsafeCut.Skipped).Reason);

        var tiny = Box(15, 15, 15.6, 18);
        var shortEdge = CornerRelief.Apply(Board(outer, tiny), baseline, [new CornerNode(tiny.Id, 0)]);
        Assert.Equal(ReliefSkipReason.NoUniqueIntersection, Assert.Single(shortEdge.Skipped).Reason);
        var crowded = Box(15, 15, 16.9, 26);
        var neighbors = CornerRelief.Apply(Board(outer, crowded), baseline);
        Assert.Contains(neighbors.Skipped, skip => skip.Reason == ReliefSkipReason.NeighborConflict);
        Assert.True(GeometryValidator.Validate(Guid.NewGuid(), neighbors.CutGeometry).IsValid);
    }

    [Fact]
    public void InvalidSourceAndCancelledOperationDoNotCreateCutGeometry()
    {
        Contour crossing = Loop(new(0, 0), new(10, 10), new(0, 10), new(10, 0));
        PartGeometry source = Board(crossing);
        CornerReliefResult invalid = CornerRelief.Apply(source, Options(ReliefMethod.ExtendNodes));
        Assert.False(invalid.SourceValidation.IsValid);
        Assert.Empty(invalid.Applied);
        Assert.Same(source, invalid.CutGeometry);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            CornerRelief.Apply(Board(Box(0, 0, 20, 20)), Options(ReliefMethod.DogBone), cancellationToken: cancellation.Token));
    }

    [Fact]
    public void HandlesSmallReliefOnVeryLargePartWithoutLosingAreaChange()
    {
        const double maximum = 999_999_999;
        var sheet = Box(-maximum, -maximum, maximum, maximum);
        var opening = Box(maximum - 60, maximum - 60, maximum - 30, maximum - 30);
        CornerReliefResult result = CornerRelief.Apply(Board(sheet, opening), Options(ReliefMethod.ExtendNodes));
        Assert.Equal(4, result.Applied.Length);
        Assert.All(result.Applied, applied => AssertArc(applied, 0.01));
    }

    [Fact]
    public void RelievedCompoundKeepsSmartDivideHolesAndFeedsPlacementValidation()
    {
        var outer = Loop(new(0, 0), new(45, 0), new(45, 45), new(30, 45), new(30, 15), new(0, 15));
        var hole = Box(5, 4, 15, 11);
        PartGeometry nominal = Board(outer, hole);
        CornerReliefResult result = CornerRelief.Apply(nominal, Options(ReliefMethod.DogBone));
        Assert.Equal(5, result.Applied.Length);
        PhysicalPartDivision divided = PhysicalPartDivider.Divide(
            result.CutGeometry.OuterContours.Concat(result.CutGeometry.InnerContours), nominal.FillRule);
        Assert.True(divided.CanDivide);
        PartGeometry cut = Assert.Single(divided.Parts);
        Assert.Same(result.CutGeometry.InnerContours[0], Assert.Single(cut.InnerContours));

        var obstacle = new CutPartSpec(Guid.NewGuid(), Board(Box(27, 15.7, 28, 16.4)), [0]);
        var model = new CutPartSpec(Guid.NewGuid(), nominal, [0]);
        var sheet = Board(Box(-10, -10, 85, 85));
        CutPlacement[] placements = [new(model.Id, default), new(obstacle.Id, default)];
        Assert.True(PlacementValidation.Validate(sheet, [model, obstacle], placements, new(0.3, 0)).IsValid);
        RegionValidation validation = PlacementValidation.Validate(sheet, [model with { Geometry = cut }, obstacle],
            placements, new(0.3, 0));
        // Inner material relief increases available waste. The existing spacing remains acceptable.
        Assert.True(validation.IsValid);
    }

    [Fact]
    public void PlacementChecksExpandedCutGeometryInsteadOfNominalBounds()
    {
        Contour outline = Loop(new(0, 20), new(20, 0), new(40, 20), new(20, 40));
        var nominal = new CutPartSpec(Guid.NewGuid(), Board(outline), [0]);
        CornerReliefResult result = CornerRelief.Apply(nominal.Geometry, Options(ReliefMethod.ExtendNodes) with
            { CutSide = CutSide.KeepComplement }, [new CornerNode(outline.Id, 0)]);
        Assert.Single(result.Applied);

        var obstacle = new CutPartSpec(Guid.NewGuid(), Board(Box(0.58, 21.48, 0.66, 21.60)), [0]);
        var sheet = Board(Box(-10, -10, 85, 85));
        CutPlacement[] placements = [new(nominal.Id, default), new(obstacle.Id, default)];
        Assert.True(PlacementValidation.Validate(sheet, [nominal, obstacle], placements, new(0.3, 0)).IsValid);
        var checkedCut = PlacementValidation.Validate(sheet, [nominal with { Geometry = result.CutGeometry }, obstacle],
            placements, new(0.3, 0));
        Assert.Contains(checkedCut.Findings, finding => finding.Code == ValidationCode.Overlap);
    }

    [Fact]
    public void ProcessesOneThousandIndependentPartsWithoutSharingState()
    {
        var options = Options(ReliefMethod.ExtendNodes);
        for (int i = 0; i < 1000; i++)
        {
            double x = i * 70;
            Contour opening = Box(x + 15, 15, x + 45, 45);
            var source = Board(Box(x, 0, x + 60, 60), opening);
            var result = CornerRelief.Apply(source, options, [new CornerNode(opening.Id, 0)]);
            Assert.Equal(opening.Id, Assert.Single(result.Applied).Node.ContourId);
            Assert.Same(source.OuterContours[0], result.CutGeometry.OuterContours[0]);
        }
    }

    private static CornerReliefOptions Options(ReliefMethod method) => new(method, 2.75, ReliefSizeType.Radius);

    private static PartGeometry Board(Contour outer, params Contour[] holes) => new([outer], [..holes], ContourFillRule.EvenOdd);

    private static Contour Box(double left, double bottom, double right, double top) =>
        Loop(new(left, bottom), new(right, bottom), new(right, top), new(left, top));

    private static Contour Loop(params PointMm[] points) =>
        new(Guid.NewGuid(), true, points.Select((point, index) => new LineSegment(point, points[(index + 1) % points.Length])));

    private static Contour Reverse(Contour input) => new(input.Id, true,
        input.Segments.Reverse().Select(segment => new LineSegment(segment.End, segment.Start)));

    private static Contour Map(Contour input, Func<PointMm, PointMm> transform) =>
        new(input.Id, true, input.Segments.Select(segment => new LineSegment(transform(segment.Start), transform(segment.End))));

    private static void AssertArc(AppliedRelief applied, double tolerance)
    {
        Assert.Equal(applied.Entry, applied.Arc[0].Start);
        Assert.Equal(applied.Exit, applied.Arc[^1].End);
        Assert.InRange(applied.MaxRadialErrorMm, 0, tolerance / 4);
        foreach (PointMm point in applied.Arc.SelectMany(Samples))
            Assert.InRange(Math.Abs(Distance(point, applied.Center) - applied.RadiusMm), 0, applied.MaxRadialErrorMm + 1e-8);
    }

    private static IEnumerable<PointMm> Samples(CubicBezier bezier) =>
        Enumerable.Range(0, 101).Select(i => Evaluate(bezier, i / 100d));

    private static PointMm Evaluate(CubicBezier bezier, double t)
    {
        double u = 1 - t;
        double Axis(double a, double b, double c, double d) => u*u*u*a + 3*u*u*t*b + 3*u*t*t*c + t*t*t*d;
        return new(Axis(bezier.Start.X, bezier.Control1.X, bezier.Control2.X, bezier.End.X),
            Axis(bezier.Start.Y, bezier.Control1.Y, bezier.Control2.Y, bezier.End.Y));
    }

    private static double Distance(PointMm a, PointMm b) => double.Hypot(a.X - b.X, a.Y - b.Y);

    private static void Near(PointMm expected, PointMm actual) => Assert.InRange(Distance(expected, actual), 0, 1e-8);
}
