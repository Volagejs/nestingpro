using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.CornerRelief;

public enum ReliefMethod { DogBone, ExtendNodes }
public enum ReliefSizeType { Radius, Diameter, ToolDiameter }
public enum ReliefTarget { Inner, Outer, All }

public sealed record CornerReliefOptions(
    ReliefMethod Method, double Size, ReliefSizeType SizeType,
    LengthUnit Units = LengthUnit.Millimetre, ReliefTarget Target = ReliefTarget.Inner,
    CutSide CutSide = CutSide.KeepDefinedMaterial, double MinTurnDegrees = 5,
    double MaxTurnDegrees = 180, double ClearanceMm = 0, double ExtensionOffsetMm = 0,
    double MinimumWebMm = 0, double ToleranceMm = 0.01);

public enum ReliefSkipReason
{
    UnknownNode, AngleOrTarget, Protected, NoUniqueIntersection, NeighborConflict,
    MinimumWeb, Precision, UnsafeTopology
}

public sealed record SkippedRelief(CornerNode Node, ReliefSkipReason Reason);

public sealed record AppliedRelief(CornerNode Node, PointMm OriginalCorner, PointMm Center,
    double RadiusMm, PointMm Entry, PointMm Exit, double StartRadians, double SweepRadians,
    double MaxRadialErrorMm, ImmutableArray<CubicBezier> Arc);

public sealed record CornerReliefResult(
    PartGeometry NominalGeometry, PartGeometry CutGeometry, BoundsMm? NominalBounds, BoundsMm? CutBounds,
    ImmutableArray<AppliedRelief> Applied, ImmutableArray<SkippedRelief> Skipped, RegionValidation SourceValidation);

public static class CornerRelief
{
    public static CornerReliefResult Apply(PartGeometry geometry, CornerReliefOptions options,
        IEnumerable<CornerNode>? selectedNodes = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        double radius = ValidateOptions(options);
        double validationTolerance = Math.Max(BezierFlattener.MinimumToleranceMm, options.ToleranceMm / 8);
        CornerAnalysis source = CornerDetector.Detect(geometry, options.CutSide, validationTolerance, cancellationToken);
        if (!source.Validation.IsValid)
            return new CornerReliefResult(geometry, geometry, null, null, [], [], source.Validation);

        BoundsMm nominalBounds = CurveBounds.Of(geometry, cancellationToken);
        var selected = selectedNodes?.ToHashSet();
        var skipped = ImmutableArray.CreateBuilder<SkippedRelief>();
        var closed = geometry.OuterContours.Concat(geometry.InnerContours).ToDictionary(contour => contour.Id);
        var edits = new Dictionary<CornerNode, Edit>();
        double minimumRemainingMm = Math.Max(4 * BezierFlattener.MinimumToleranceMm, validationTolerance);
        WebClearance? web = options.MinimumWebMm == 0 ? null
            : new WebClearance(closed.Values, validationTolerance, options.MinimumWebMm, cancellationToken);

        foreach (DetectedCorner corner in source.Corners)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (selected is not null && !selected.Remove(corner.Node))
                continue;

            double turn = Math.Abs(corner.SignedTurnDegrees);
            bool matchesTarget = options.Target == ReliefTarget.All ||
                (options.Target == ReliefTarget.Inner && corner.Kind == CornerKind.Inner) ||
                (options.Target == ReliefTarget.Outer && corner.Kind == CornerKind.Outer);
            if (corner.IsProtected)
            {
                skipped.Add(new(corner.Node, ReliefSkipReason.Protected));
                continue;
            }
            if (!matchesTarget || corner.Kind is CornerKind.Smooth or CornerKind.Degenerate ||
                turn + 1e-9 < options.MinTurnDegrees || turn - 1e-9 > options.MaxTurnDegrees)
            {
                if (selected is not null || (matchesTarget && corner.Kind is CornerKind.Inner or CornerKind.Outer))
                    skipped.Add(new(corner.Node, ReliefSkipReason.AngleOrTarget));
                continue;
            }

            Contour contour = closed[corner.Node.ContourId];
            Edit? edit;
            ReliefSkipReason reason;
            try
            {
                (edit, reason) = Create(corner, contour, options, radius);
            }
            catch (ArgumentOutOfRangeException)
            {
                skipped.Add(new(corner.Node, ReliefSkipReason.Precision));
                continue;
            }
            if (edit is null)
            {
                skipped.Add(new(corner.Node, reason));
                continue;
            }
            if (!LeavesSpace(contour, corner.Node, edit, edits, minimumRemainingMm))
            {
                skipped.Add(new(corner.Node, ReliefSkipReason.NeighborConflict));
                continue;
            }
            if (web is not null && !web.TryAdd(edit.Applied, contour.Segments.Length))
            {
                skipped.Add(new(corner.Node, ReliefSkipReason.MinimumWeb));
                continue;
            }
            edits.Add(corner.Node, edit);
        }

        if (selected is not null)
        {
            foreach (CornerNode node in selected.OrderBy(node => node.ContourId).ThenBy(node => node.Index))
                skipped.Add(new(node, ReliefSkipReason.UnknownNode));
        }

        if (edits.Count == 0)
            return Result(geometry, edits);

        TopologyResult original = ContourTopology.Analyze(closed.Values, geometry.FillRule, validationTolerance, cancellationToken);
        var originalRoles = original.Boundaries.ToDictionary(boundary => boundary.Source.Id,
            boundary => (boundary.Role, boundary.ParentId));
        Int128 nominalArea = FilledTwiceArea(original, validationTolerance, cancellationToken);
        PartGeometry proposed = Build(edits);
        if (IsSafe(proposed))
            return Result(proposed, edits);

        // Recover individually safe corners in source order if the batch interacts
        // with another boundary. Requested sizes and unrelated nodes stay intact.
        var accepted = new Dictionary<CornerNode, Edit>();
        PartGeometry lastSafe = geometry;
        foreach (var (node, edit) in edits)
        {
            cancellationToken.ThrowIfCancellationRequested();
            accepted.Add(node, edit);
            PartGeometry candidate = Build(accepted);
            if (IsSafe(candidate))
            {
                lastSafe = candidate;
                continue;
            }
            accepted.Remove(node);
            skipped.Add(new(node, ReliefSkipReason.UnsafeTopology));
        }

        return Result(lastSafe, accepted);

        CornerReliefResult Result(PartGeometry cut, Dictionary<CornerNode, Edit> accepted) =>
            new(geometry, cut, nominalBounds, ReferenceEquals(geometry, cut) ? nominalBounds : CurveBounds.Of(cut, cancellationToken),
                accepted.Values.Select(edit => edit.Applied).ToImmutableArray(), skipped.ToImmutable(), source.Validation);

        PartGeometry Build(Dictionary<CornerNode, Edit> selectedEdits)
        {
            var byContour = selectedEdits.ToLookup(pair => pair.Key.ContourId);
            return new PartGeometry(geometry.OuterContours.Select(Replace).ToImmutableArray(),
                geometry.InnerContours.Select(Replace).ToImmutableArray(), geometry.FillRule);

            Contour Replace(Contour contour)
            {
                var contourEdits = byContour[contour.Id].ToDictionary(pair => pair.Key.Index, pair => pair.Value);
                return contourEdits.Count == 0 ? contour : Rebuild(contour, contourEdits);
            }
        }

        bool IsSafe(PartGeometry candidate)
        {
            RegionValidation validation = GeometryValidator.Validate(Guid.Empty, candidate, validationTolerance,
                cancellationToken: cancellationToken);
            if (!validation.IsValid)
                return false;

            TopologyResult inspected = ContourTopology.Analyze(candidate.OuterContours.Concat(candidate.InnerContours),
                candidate.FillRule, validationTolerance, cancellationToken);
            if (inspected.Boundaries.Length != originalRoles.Count || inspected.Boundaries.Any(boundary =>
                !originalRoles.TryGetValue(boundary.Source.Id, out var role) ||
                role != (boundary.Role, boundary.ParentId)))
                return false;

            Int128 change = FilledTwiceArea(inspected, validationTolerance, cancellationToken) - nominalArea;
            return options.CutSide == CutSide.KeepDefinedMaterial ? change < 0 : change > 0;
        }
    }

    private static double ValidateOptions(CornerReliefOptions settings)
    {
        if (!Enum.IsDefined(settings.Method) || !Enum.IsDefined(settings.SizeType) ||
            !Enum.IsDefined(settings.Target) || !Enum.IsDefined(settings.CutSide))
            throw new ArgumentOutOfRangeException(nameof(settings));
        if (!double.IsFinite(settings.Size) || settings.Size <= 0 || !double.IsFinite(settings.ClearanceMm) || settings.ClearanceMm < 0 ||
            !double.IsFinite(settings.MinimumWebMm) || settings.MinimumWebMm < 0 || settings.MinimumWebMm > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(settings), "Size, clearance or minimum web is out of range.");
        if (!double.IsFinite(settings.MinTurnDegrees) || !double.IsFinite(settings.MaxTurnDegrees) ||
            settings.MinTurnDegrees < 0 || settings.MinTurnDegrees > settings.MaxTurnDegrees || settings.MaxTurnDegrees > 180)
            throw new ArgumentOutOfRangeException(nameof(settings), "Turn limits must be ordered between 0 and 180 degrees.");
        if (!double.IsFinite(settings.ToleranceMm) || settings.ToleranceMm < BezierFlattener.MinimumToleranceMm ||
            settings.ToleranceMm > 1)
            throw new ArgumentOutOfRangeException(nameof(settings), "Tolerance must be between 0.00001 and 1 mm.");

        double size = Length.ToMillimetres(settings.Size, settings.Units);
        double radius = (settings.SizeType == ReliefSizeType.Radius ? size : size / 2) + settings.ClearanceMm;
        if (!double.IsFinite(radius) || radius < 8 * BezierFlattener.MinimumToleranceMm || radius > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(settings), "Effective radius exceeds geometric precision or coordinate limits.");
        if (!double.IsFinite(settings.ExtensionOffsetMm) || settings.ExtensionOffsetMm < -radius ||
            settings.ExtensionOffsetMm > 0 || (settings.Method == ReliefMethod.DogBone && settings.ExtensionOffsetMm != 0))
            throw new ArgumentOutOfRangeException(nameof(settings), "Extension offset must keep the source corner inside the relief disk.");
        return radius;
    }

    private static (Edit? Edit, ReliefSkipReason Failure) Create(DetectedCorner corner, Contour contour,
        CornerReliefOptions options, double radius)
    {
        int index = corner.Node.Index;
        int previous = (index + contour.Segments.Length - 1) % contour.Segments.Length;
        PointMm center = options.Method == ReliefMethod.DogBone ? corner.Point :
            (corner.NarrowBisector * (radius + options.ExtensionOffsetMm)).From(corner.Point);

        if (!SegmentTrim.TryExitCircle(contour.Segments[previous], false, center, radius, out double start, out PointMm entry) ||
            !SegmentTrim.TryExitCircle(contour.Segments[index], true, center, radius, out double end, out PointMm exit))
            return (null, ReliefSkipReason.NoUniqueIntersection);
        if (!CircularReliefArc.TryCreate(center, entry, exit, radius, corner.NarrowBisector, corner.Kind,
            options.ToleranceMm, out var arc, out double startRadians, out double sweep, out double error))
            return (null, ReliefSkipReason.Precision);

        var applied = new AppliedRelief(corner.Node, corner.Point, center, radius, entry, exit, startRadians, sweep, error, arc);
        return (new Edit(applied, start, end), default);
    }

    private static bool LeavesSpace(Contour contour, CornerNode node, Edit edit,
        Dictionary<CornerNode, Edit> accepted, double minimumMm)
    {
        int index = node.Index, count = contour.Segments.Length;
        int previous = (index + count - 1) % count;
        accepted.TryGetValue(node with { Index = previous }, out Edit? before);
        accepted.TryGetValue(node with { Index = (index + 1) % count }, out Edit? after);
        PointMm from = before?.Applied.Exit ?? contour.Segments[previous].Start;
        PointMm to = after?.Applied.Entry ?? contour.Segments[index].End;

        return (before?.ExitParameter ?? 0) < edit.EntryParameter &&
            edit.ExitParameter < (after?.EntryParameter ?? 1) &&
            Direction2.Between(from, edit.Applied.Entry).Length >= minimumMm &&
            Direction2.Between(edit.Applied.Exit, to).Length >= minimumMm;
    }

    private static Contour Rebuild(Contour contour, Dictionary<int, Edit> edits)
    {
        var segments = ImmutableArray.CreateBuilder<CurveSegment>();
        var protectedNodes = ImmutableHashSet.CreateBuilder<int>();
        for (int index = 0; index < contour.Segments.Length; index++)
        {
            int next = (index + 1) % contour.Segments.Length;
            edits.TryGetValue(index, out Edit? start);
            edits.TryGetValue(next, out Edit? end);
            if (start is not null || contour.ProtectedCornerNodes.Contains(index))
                protectedNodes.Add(segments.Count);

            CurveSegment original = contour.Segments[index];
            segments.Add(SegmentTrim.Slice(original, start?.ExitParameter ?? 0, end?.EntryParameter ?? 1,
                start?.Applied.Exit ?? original.Start, end?.Applied.Entry ?? original.End));
            if (end is null)
                continue;
            foreach (CubicBezier curve in end.Applied.Arc)
            {
                protectedNodes.Add(segments.Count);
                segments.Add(curve);
            }
        }
        return new Contour(contour.Id, true, segments, protectedNodes.ToImmutable());
    }

    private static Int128 FilledTwiceArea(TopologyResult topology, double tolerance, CancellationToken token)
    {
        Int128 area = 0;
        foreach (TopologyBoundary boundary in topology.Boundaries)
        {
            var points = BezierFlattener.Flatten(boundary.Source, tolerance, token);
            Int128 magnitude = Int128.Abs(PolygonGrid.SignedTwiceArea(PolygonGrid.ToPath(points)));
            area += boundary.Role == BoundaryRole.Hole ? -magnitude : magnitude;
        }
        return area;
    }

    private sealed record Edit(AppliedRelief Applied, double EntryParameter, double ExitParameter);
}
