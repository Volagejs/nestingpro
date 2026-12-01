using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.CornerRelief;

public enum ReliefMethod { DogBone, ExtendNodes, TBone, Fillet, InvertedFillet }
public enum ReliefSizeType { Radius, Diameter, ToolDiameter }
public enum ReliefTarget { Inner, Outer, All }

public sealed record CornerReliefOptions(
    ReliefMethod Method, double Size, ReliefSizeType SizeType,
    LengthUnit Units = LengthUnit.Millimetre, ReliefTarget Target = ReliefTarget.Inner,
    CutSide CutSide = CutSide.KeepDefinedMaterial, double MinTurnDegrees = 5,
    double MaxTurnDegrees = 180, double ClearanceMm = 0, double ExtensionOffsetMm = 0,
    double MinimumWebMm = 0, double ToleranceMm = 0.01,
    TBoneDirection Direction = TBoneDirection.Automatic, double? ManualDirectionDegrees = null,
    bool AllowRadiusReduction = false);

public enum ChamferMode { Symmetric, Asymmetric, DistanceAngle }

public sealed record ChamferOptions(
    ChamferMode Mode, double DistanceA, double? DistanceB = null, double? AngleDegrees = null,
    LengthUnit Units = LengthUnit.Millimetre, ReliefTarget Target = ReliefTarget.All,
    CutSide CutSide = CutSide.KeepDefinedMaterial, double MinTurnDegrees = 5, double MaxTurnDegrees = 180,
    double MinimumWebMm = 0, double ToleranceMm = 0.01);

public enum ReliefSkipReason
{
    UnknownNode, AngleOrTarget, Protected, NoUniqueIntersection, NeighborConflict,
    MinimumWeb, Precision, UnsafeTopology
}

public sealed record SkippedRelief(CornerNode Node, ReliefSkipReason Reason);

public abstract record AppliedCorner(CornerNode Node, PointMm OriginalCorner, PointMm Entry, PointMm Exit)
{
    public abstract ImmutableArray<CurveSegment> Replacement { get; }
    internal virtual double MaxCurveErrorMm => 0;
}

public sealed record AppliedRelief(CornerNode Node, PointMm OriginalCorner, PointMm Center,
    double RadiusMm, PointMm Entry, PointMm Exit, double StartRadians, double SweepRadians,
    double MaxRadialErrorMm, ImmutableArray<CubicBezier> Arc)
    : AppliedCorner(Node, OriginalCorner, Entry, Exit)
{
    public override ImmutableArray<CurveSegment> Replacement => ImmutableArray<CurveSegment>.CastUp(Arc);
    internal override double MaxCurveErrorMm => MaxRadialErrorMm;
}

public sealed record AppliedChamfer(CornerNode Node, PointMm OriginalCorner, LineSegment Bevel,
    double DistanceAMm, double DistanceBMm, double AngleDegrees)
    : AppliedCorner(Node, OriginalCorner, Bevel.Start, Bevel.End)
{
    public override ImmutableArray<CurveSegment> Replacement => [Bevel];
}

public sealed record CornerReliefResult(
    PartGeometry NominalGeometry, PartGeometry CutGeometry, BoundsMm? NominalBounds, BoundsMm? CutBounds,
    ImmutableArray<AppliedRelief> Applied, ImmutableArray<SkippedRelief> Skipped, RegionValidation SourceValidation);

public sealed record ChamferResult(
    PartGeometry NominalGeometry, PartGeometry CutGeometry, BoundsMm? NominalBounds, BoundsMm? CutBounds,
    ImmutableArray<AppliedChamfer> Applied, ImmutableArray<SkippedRelief> Skipped, RegionValidation SourceValidation);

public static class CornerRelief
{
    public static CornerReliefResult Apply(PartGeometry geometry, CornerReliefOptions options,
        IEnumerable<CornerNode>? selectedNodes = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        double radius = ValidateRadius(options);
        var selection = new Selection(options.Target, options.CutSide, options.MinTurnDegrees,
            options.MaxTurnDegrees, options.MinimumWebMm, options.ToleranceMm);
        Result result = Execute(geometry, selection, selectedNodes,
            (corner, previous, next, contour) => CircularCandidates(corner, previous, next, contour,
                options, radius, cancellationToken), cancellationToken);
        return new CornerReliefResult(geometry, result.Cut, result.NominalBounds, result.CutBounds,
            result.Applied.Cast<AppliedRelief>().ToImmutableArray(), result.Skipped, result.SourceValidation);
    }

    public static ChamferResult Chamfer(PartGeometry geometry, ChamferOptions options,
        IEnumerable<CornerNode>? selectedNodes = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Enum.IsDefined(options.Mode) ||
            (options.Mode == ChamferMode.Asymmetric) != options.DistanceB.HasValue ||
            (options.Mode == ChamferMode.DistanceAngle) != options.AngleDegrees.HasValue ||
            (options.AngleDegrees is double angle && (!double.IsFinite(angle) || angle <= 0 || angle >= 180)))
            throw new ArgumentOutOfRangeException(nameof(options), "Specify B or an angle for the selected chamfer mode.");

        double a = ValidateDistance(Length.ToMillimetres(options.DistanceA, options.Units));
        double b = options.DistanceB is double other ? ValidateDistance(Length.ToMillimetres(other, options.Units)) : a;
        var selection = new Selection(options.Target, options.CutSide, options.MinTurnDegrees,
            options.MaxTurnDegrees, options.MinimumWebMm, options.ToleranceMm);
        Result result = Execute(geometry, selection, selectedNodes, Fit, cancellationToken);
        return new ChamferResult(geometry, result.Cut, result.NominalBounds, result.CutBounds,
            result.Applied.Cast<AppliedChamfer>().ToImmutableArray(), result.Skipped, result.SourceValidation);

        IEnumerable<Attempt> Fit(DetectedCorner corner, CurveSegment previous, CurveSegment next, Contour _)
        {
            if (!ChamferConstruction.TryFit(corner, previous, next, options.Mode, a, b,
                    options.AngleDegrees ?? 0, out ChamferConstruction.Fit fit))
            {
                yield return new(null, ReliefSkipReason.NoUniqueIntersection);
                yield break;
            }

            var applied = new AppliedChamfer(corner.Node, corner.Point, fit.Bevel, fit.DistanceA, fit.DistanceB, fit.AngleDegrees);
            yield return new(new Edit(applied, fit.EntryParameter, fit.ExitParameter, corner.Kind == CornerKind.Outer));
        }
    }

    private static Result Execute(PartGeometry geometry, Selection settings, IEnumerable<CornerNode>? selectedNodes,
        Func<DetectedCorner, CurveSegment, CurveSegment, Contour, IEnumerable<Attempt>> candidates, CancellationToken token)
    {
        ValidateSelection(settings);
        double tolerance = Math.Max(BezierFlattener.MinimumToleranceMm, settings.ToleranceMm / 8);
        CornerAnalysis source = CornerDetector.Detect(geometry, settings.CutSide, tolerance, token);
        if (!source.Validation.IsValid)
            return new Result(geometry, null, null, [], [], source.Validation);

        BoundsMm nominalBounds = CurveBounds.Of(geometry, token);
        var selected = selectedNodes?.ToHashSet();
        var filtered = ImmutableArray.CreateBuilder<SkippedRelief>();
        var eligible = new List<DetectedCorner>();
        var closed = geometry.OuterContours.Concat(geometry.InnerContours).ToDictionary(contour => contour.Id);
        var edits = new Dictionary<CornerNode, Edit>();
        double minimumRemainingMm = Math.Max(4 * BezierFlattener.MinimumToleranceMm, tolerance);

        foreach (DetectedCorner corner in source.Corners)
        {
            token.ThrowIfCancellationRequested();
            if (selected is not null && !selected.Remove(corner.Node))
                continue;

            double turn = Math.Abs(corner.SignedTurnDegrees);
            bool matches = settings.Target == ReliefTarget.All ||
                (settings.Target == ReliefTarget.Inner && corner.Kind == CornerKind.Inner) ||
                (settings.Target == ReliefTarget.Outer && corner.Kind == CornerKind.Outer);
            if (corner.IsProtected)
                filtered.Add(new(corner.Node, ReliefSkipReason.Protected));
            else if (matches && corner.Kind is CornerKind.Inner or CornerKind.Outer &&
                     turn + 1e-9 >= settings.MinTurnDegrees && turn - 1e-9 <= settings.MaxTurnDegrees)
                eligible.Add(corner);
            else if (selected is not null || (matches && corner.Kind is CornerKind.Inner or CornerKind.Outer))
                filtered.Add(new(corner.Node, ReliefSkipReason.AngleOrTarget));
        }

        if (selected is not null)
        {
            foreach (CornerNode node in selected.OrderBy(node => node.ContourId).ThenBy(node => node.Index))
                filtered.Add(new(node, ReliefSkipReason.UnknownNode));
        }

        if (eligible.Count == 0)
            return Finish(geometry, filtered);

        var originalRoles = ContourTopology.Analyze(closed.Values, geometry.FillRule, tolerance, token)
            .Boundaries.ToDictionary(boundary => boundary.Source.Id, boundary => (boundary.Role, boundary.ParentId));
        var skipped = filtered.ToImmutable().ToBuilder();
        WebClearance? web = CreateWeb();
        foreach (DetectedCorner corner in eligible)
        {
            if (!TryAdd(corner, false, out _, out ReliefSkipReason reason))
                skipped.Add(new(corner.Node, reason));
        }

        if (edits.Count == 0)
            return Finish(geometry, skipped);
        PartGeometry proposed = Build(geometry, edits);
        if (IsSafe(proposed))
            return Finish(proposed, skipped);

        // Preserve safe edits in source order and retry other analytic candidates
        // against the resulting whole contour when a batch changes topology.
        edits.Clear();
        skipped = filtered.ToImmutable().ToBuilder();
        web = CreateWeb();
        PartGeometry lastSafe = geometry;
        foreach (DetectedCorner corner in eligible)
        {
            if (TryAdd(corner, true, out PartGeometry? candidate, out ReliefSkipReason reason))
                lastSafe = candidate!;
            else
                skipped.Add(new(corner.Node, reason));
        }
        return Finish(lastSafe, skipped);

        bool TryAdd(DetectedCorner corner, bool validateTopology, out PartGeometry? candidate, out ReliefSkipReason reason)
        {
            token.ThrowIfCancellationRequested();
            Contour contour = closed[corner.Node.ContourId];
            int index = corner.Node.Index;
            int previousIndex = Previous(index, contour.Segments.Length);
            CurveSegment previous = contour.Segments[previousIndex];
            CurveSegment next = contour.Segments[index];
            candidate = null;
            reason = ReliefSkipReason.NoUniqueIntersection;
            try
            {
                foreach (Attempt attempt in candidates(corner, previous, next, contour))
                {
                    token.ThrowIfCancellationRequested();
                    if (attempt.Edit is not Edit edit)
                    {
                        if (reason == ReliefSkipReason.NoUniqueIntersection)
                            reason = attempt.Failure;
                        continue;
                    }
                    if (!LeavesSpace(contour, corner.Node, edit, edits, minimumRemainingMm))
                    {
                        reason = ReliefSkipReason.NeighborConflict;
                        continue;
                    }
                    if (!ChangesMaterialOnExpectedSide(corner, previous, next, edit, tolerance, token))
                    {
                        reason = ReliefSkipReason.UnsafeTopology;
                        continue;
                    }

                    edits.Add(corner.Node, edit);
                    PartGeometry? built = validateTopology ? Build(geometry, edits) : null;
                    if (built is not null && !IsSafe(built))
                    {
                        edits.Remove(corner.Node);
                        reason = ReliefSkipReason.UnsafeTopology;
                        continue;
                    }
                    if (web is not null && !web.TryAdd(edit.Applied, contour.Segments.Length))
                    {
                        edits.Remove(corner.Node);
                        reason = ReliefSkipReason.MinimumWeb;
                        continue;
                    }

                    candidate = built;
                    return true;
                }
            }
            catch (Exception error) when (error is ArgumentOutOfRangeException or InvalidOperationException)
            {
                edits.Remove(corner.Node);
                reason = ReliefSkipReason.Precision;
            }
            return false;
        }

        WebClearance? CreateWeb() => settings.MinimumWebMm == 0 ? null
            : new WebClearance(closed.Values, tolerance, settings.MinimumWebMm, token);

        bool IsSafe(PartGeometry candidate)
        {
            RegionValidation validation = GeometryValidator.Validate(Guid.Empty, candidate, tolerance, cancellationToken: token);
            if (!validation.IsValid)
                return false;

            TopologyResult inspected = ContourTopology.Analyze(candidate.OuterContours.Concat(candidate.InnerContours),
                candidate.FillRule, tolerance, token);
            return inspected.Boundaries.Length == originalRoles.Count && inspected.Boundaries.All(boundary =>
                originalRoles.TryGetValue(boundary.Source.Id, out var role) && role == (boundary.Role, boundary.ParentId));
        }

        Result Finish(PartGeometry cut, ImmutableArray<SkippedRelief>.Builder skips) =>
            new(cut, nominalBounds, ReferenceEquals(geometry, cut) ? nominalBounds : CurveBounds.Of(cut, token),
                edits.Values.Select(edit => edit.Applied).ToImmutableArray(), skips.ToImmutable(), source.Validation);
    }

    private static IEnumerable<Attempt> CircularCandidates(DetectedCorner corner, CurveSegment previous, CurveSegment next,
        Contour contour, CornerReliefOptions options, double radius, CancellationToken token)
    {
        if (options.Method is ReliefMethod.Fillet or ReliefMethod.InvertedFillet)
        {
            int attempts = options.AllowRadiusReduction ? 16 : 1;
            for (int i = 0; i < attempts && radius >= MinimumDistance; i++, radius /= 2)
            {
                if (!FilletConstruction.TryFit(corner, previous, next, radius, options.Method == ReliefMethod.InvertedFillet,
                        options.ToleranceMm, token, out FilletConstruction.Fit fit))
                {
                    yield return new(null, ReliefSkipReason.NoUniqueIntersection);
                    continue;
                }

                if (!CircularReliefArc.TryCreateSweep(fit.Center, fit.Entry, fit.Exit, radius, fit.StartRadians,
                        fit.SweepRadians, options.ToleranceMm, out var curves, out double error))
                {
                    yield return new(null, ReliefSkipReason.Precision);
                    continue;
                }

                var applied = new AppliedRelief(corner.Node, corner.Point, fit.Center, radius,
                    fit.Entry, fit.Exit, fit.StartRadians, fit.SweepRadians, error, curves);
                yield return new(new Edit(applied, fit.EntryParameter, fit.ExitParameter, corner.Kind == CornerKind.Outer));
            }
            yield break;
        }

        IEnumerable<(PointMm Center, bool AllowEntryAtNode, bool AllowExitAtNode)> centers = options.Method switch
        {
            ReliefMethod.TBone => TBoneConstruction.Centers(corner, contour, radius,
                options.Direction, options.ManualDirectionDegrees, token),
            ReliefMethod.ExtendNodes =>
                [((corner.NarrowBisector * (radius + options.ExtensionOffsetMm)).From(corner.Point), false, false)],
            _ => [(corner.Point, false, false)]
        };
        foreach (var (center, allowEntry, allowExit) in centers)
        {
            if (!SegmentTrim.TryExitCircle(previous, false, center, radius, out double a, out PointMm entry, allowEntry) ||
                !SegmentTrim.TryExitCircle(next, true, center, radius, out double b, out PointMm exit, allowExit))
            {
                yield return new(null, ReliefSkipReason.NoUniqueIntersection);
                continue;
            }
            if (!CircularReliefArc.TryCreate(center, entry, exit, radius, corner.NarrowBisector, corner.Kind,
                    options.ToleranceMm, out var arc, out double start, out double sweep, out double error))
            {
                yield return new(null, ReliefSkipReason.Precision);
                continue;
            }

            var applied = new AppliedRelief(corner.Node, corner.Point, center, radius, entry, exit, start, sweep, error, arc);
            yield return new(new Edit(applied, a, b, true));
        }
    }

    private static bool ChangesMaterialOnExpectedSide(DetectedCorner corner, CurveSegment previous, CurveSegment next,
        Edit edit, double tolerance, CancellationToken token)
    {
        var boundary = new List<CurveSegment>();
        if (edit.EntryParameter < 1)
            boundary.Add(SegmentTrim.Slice(previous, edit.EntryParameter, 1, edit.Applied.Entry, corner.Point));
        if (edit.ExitParameter > 0)
            boundary.Add(SegmentTrim.Slice(next, 0, edit.ExitParameter, corner.Point, edit.Applied.Exit));
        boundary.AddRange(edit.Applied.Replacement.Reverse().Select(SegmentTrim.Reverse));
        var patch = new Contour(corner.Node.ContourId, true, boundary);
        var path = PolygonGrid.ToPath(BezierFlattener.Flatten(patch, tolerance, token));
        Int128 area = PolygonGrid.SignedTwiceArea(path);
        return area != 0 && (area > 0) == (corner.MaterialOnLeft == edit.RemovesMaterial);
    }

    private static PartGeometry Build(PartGeometry nominal, Dictionary<CornerNode, Edit> edits)
    {
        var byContour = edits.ToLookup(pair => pair.Key.ContourId);
        return new PartGeometry(nominal.OuterContours.Select(Replace).ToImmutableArray(),
            nominal.InnerContours.Select(Replace).ToImmutableArray(), nominal.FillRule);

        Contour Replace(Contour contour)
        {
            var ordered = byContour[contour.Id].ToDictionary(pair => pair.Key.Index, pair => pair.Value);
            return ordered.Count == 0 ? contour : Rebuild(contour, ordered);
        }
    }

    private static bool LeavesSpace(Contour contour, CornerNode node, Edit edit,
        Dictionary<CornerNode, Edit> accepted, double minimumMm)
    {
        int index = node.Index, count = contour.Segments.Length;
        int previous = Previous(index, count);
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
            foreach (CurveSegment replacement in end.Applied.Replacement)
            {
                protectedNodes.Add(segments.Count);
                segments.Add(replacement);
            }
        }
        return new Contour(contour.Id, true, segments, protectedNodes.ToImmutable());
    }

    private static double ValidateRadius(CornerReliefOptions options)
    {
        if (!Enum.IsDefined(options.Method) || !Enum.IsDefined(options.SizeType) || !Enum.IsDefined(options.Direction) ||
            !double.IsFinite(options.Size) || options.Size <= 0 || !double.IsFinite(options.ClearanceMm) || options.ClearanceMm < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "Invalid method, size or clearance.");

        double size = Length.ToMillimetres(options.Size, options.Units);
        double radius = ValidateDistance((options.SizeType == ReliefSizeType.Radius ? size : size / 2) + options.ClearanceMm);
        if (!double.IsFinite(options.ExtensionOffsetMm) || options.ExtensionOffsetMm < -radius ||
            options.ExtensionOffsetMm > 0 || (options.Method != ReliefMethod.ExtendNodes && options.ExtensionOffsetMm != 0))
            throw new ArgumentOutOfRangeException(nameof(options), "Extension offset must keep the source corner inside the relief disk.");
        if ((options.Direction == TBoneDirection.ManualDirection) != options.ManualDirectionDegrees.HasValue ||
            (options.ManualDirectionDegrees is double bearing && !double.IsFinite(bearing)) ||
            (options.Method != ReliefMethod.TBone && options.Direction != TBoneDirection.Automatic))
            throw new ArgumentOutOfRangeException(nameof(options), "Manual T-bone requires a finite direction in degrees.");
        if (options.AllowRadiusReduction && options.Method is not (ReliefMethod.Fillet or ReliefMethod.InvertedFillet))
            throw new ArgumentOutOfRangeException(nameof(options), "Radius reduction is available for fillet methods.");
        return radius;
    }

    private static double ValidateDistance(double distance)
    {
        if (!double.IsFinite(distance) || distance < MinimumDistance || distance > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(distance), "Distance is outside grid precision or coordinate limits.");
        return distance;
    }

    private static void ValidateSelection(Selection settings)
    {
        if (!Enum.IsDefined(settings.Target) || !Enum.IsDefined(settings.CutSide) ||
            !double.IsFinite(settings.MinimumWebMm) || settings.MinimumWebMm < 0 || settings.MinimumWebMm > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(settings), "Invalid corner selection or minimum web.");
        if (!double.IsFinite(settings.MinTurnDegrees) || !double.IsFinite(settings.MaxTurnDegrees) ||
            settings.MinTurnDegrees < 0 || settings.MinTurnDegrees > settings.MaxTurnDegrees || settings.MaxTurnDegrees > 180)
            throw new ArgumentOutOfRangeException(nameof(settings), "Turn limits must be ordered between 0 and 180 degrees.");
        if (!double.IsFinite(settings.ToleranceMm) || settings.ToleranceMm < BezierFlattener.MinimumToleranceMm ||
            settings.ToleranceMm > 1)
            throw new ArgumentOutOfRangeException(nameof(settings), "Tolerance must be between 0.00001 and 1 mm.");
    }

    private const double MinimumDistance = 8 * BezierFlattener.MinimumToleranceMm;
    private static int Previous(int index, int length) => (index + length - 1) % length;

    private sealed record Edit(AppliedCorner Applied, double EntryParameter, double ExitParameter, bool RemovesMaterial);
    private sealed record Attempt(Edit? Edit, ReliefSkipReason Failure = ReliefSkipReason.NoUniqueIntersection);
    private sealed record Selection(ReliefTarget Target, CutSide CutSide, double MinTurnDegrees, double MaxTurnDegrees,
        double MinimumWebMm, double ToleranceMm);
    private sealed record Result(PartGeometry Cut, BoundsMm? NominalBounds, BoundsMm? CutBounds,
        ImmutableArray<AppliedCorner> Applied, ImmutableArray<SkippedRelief> Skipped, RegionValidation SourceValidation);
}
