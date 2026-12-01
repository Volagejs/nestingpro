using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public sealed record NestingSheet(Guid Id, PartGeometry Material, double? GrainDegrees = null);
public sealed record NestingPart(CutPartSpec Spec, PointMm RotationPivot = default, RigidTransform? LockedTransform = null);

public sealed record TrueShapeOptions(
    double MinimumGapMm = 0, double EdgePaddingMm = 0, bool AllowInside = true,
    bool AllowCommonLine = false, double ToleranceMm = 0.001,
    int MaximumConvexPairs = 120_000, int MaximumCandidatesPerRotation = 25_000);

public sealed record UnnestedPart(Guid PartId, UnplacedReason Reason, ImmutableArray<ValidationFinding> Findings);

public sealed record TrueShapeResult(
    Guid SheetId, ImmutableArray<CutPlacement> Placements, ImmutableArray<UnnestedPart> Unplaced,
    RegionValidation Validation)
{
    public ImmutableArray<CutPlacement> Obstacles { get; init; } = [];
}

public static class TrueShapeNesting
{
    public static TrueShapeResult Place(NestingSheet sheet, IEnumerable<NestingPart> parts, TrueShapeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new TrueShapeOptions();
        ValidateOptions(sheet, options);
        return PlaceCore(sheet, ReadParts(parts, cancellationToken), options, null, null, cancellationToken).Layout;
    }

    internal static void ValidateOptions(NestingSheet sheet, TrueShapeOptions options)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ValidatePlacementOptions(options);
        if (sheet.Id == Guid.Empty)
            throw new ArgumentException("A nesting sheet needs a nonempty identifier.", nameof(sheet));
        if (sheet.GrainDegrees is double grain && !double.IsFinite(grain))
            throw new ArgumentOutOfRangeException(nameof(sheet), "Sheet grain angle must be finite.");
    }

    internal static void ValidatePlacementOptions(TrueShapeOptions options)
    {
        FitPolygons.ValidateArguments(options.MinimumGapMm, options.ToleranceMm);
        FitPolygons.ValidateArguments(options.EdgePaddingMm, options.ToleranceMm);
        if (options.MaximumConvexPairs is < 1 or > 1_000_000 ||
            options.MaximumCandidatesPerRotation is < 1 or > 250_000)
            throw new ArgumentOutOfRangeException(nameof(options), "Invalid configuration-space search budget.");
    }

    internal static List<NestingPart> ReadParts(IEnumerable<NestingPart> parts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parts);
        cancellationToken.ThrowIfCancellationRequested();
        var requested = new List<NestingPart>();
        var identities = new HashSet<Guid>();
        foreach (NestingPart part in parts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (part.Spec.Id == Guid.Empty || !identities.Add(part.Spec.Id))
                throw new ArgumentException("Part identifiers must be nonempty and unique within a nesting job.", nameof(parts));
            FitPolygons.ValidateArguments(0, NestingObjects.Tolerance(part.Spec, 0.001));
            if (part.Spec.IsObstacle && part.LockedTransform is null)
                throw new ArgumentException("An obstacle requires a fixed transform.", nameof(parts));
            requested.Add(part);
        }
        return requested;
    }

    internal static PlacementRun PlaceCore(NestingSheet sheet, IReadOnlyList<NestingPart> requested, TrueShapeOptions options,
        IReadOnlyDictionary<Guid, double>? forcedAngles, NestingCache? cache, CancellationToken cancellationToken)
    {
        var ledger = new Dictionary<Guid, UnnestedPart>();
        RegionValidation sheetValidation = cache?.SheetValidation is { IsValid: true } verifiedSheet
            ? verifiedSheet : ValidateRegion(sheet.Id, sheet.Material);
        if (!sheetValidation.IsValid)
        {
            foreach (NestingPart part in requested)
                ledger.Add(part.Spec.Id, new(part.Spec.Id, UnplacedReason.InvalidGeometry, sheetValidation.Findings));
            return Finish([], sheetValidation);
        }

        var kernel = new ConfigurationKernel(options.ToleranceMm, options.MaximumConvexPairs, cancellationToken);
        Footprint material;
        Footprint? voids;
        try
        {
            (material, voids) = cache?.Sheet()
                ?? PrepareSheet(sheet, options, kernel, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            foreach (NestingPart part in requested)
                ledger.Add(part.Spec.Id, new(part.Spec.Id, UnplacedReason.SearchLimit, []));
            return Finish([], new RegionValidation([new(ValidationCode.Precision, sheet.Id)]));
        }

        var accepted = new List<AcceptedPart>();
        var validationOptions = new SheetValidationOptions(options.MinimumGapMm, options.EdgePaddingMm,
            options.ToleranceMm, sheet.GrainDegrees, options.AllowCommonLine, options.AllowInside);
        NestingPart[] fixedParts = requested.Where(part => part.LockedTransform.HasValue).ToArray();
        var fixedPlacements = fixedParts.Select(part => new CutPlacement(part.Spec.Id, part.LockedTransform!.Value)).ToArray();
        if (fixedParts.Length != 0)
        {
            RegionValidation fixedValidation = PlacementValidation.Validate(sheet.Material, fixedParts.Select(part => part.Spec),
                fixedPlacements, validationOptions, cancellationToken);
            if (!fixedValidation.IsValid)
                return RejectFixed(fixedValidation);
            try
            {
                foreach (NestingPart part in fixedParts)
                {
                    var (fixedFootprint, collision, solid) = PrepareRotation(part, part.LockedTransform!.Value, options, cancellationToken);
                    accepted.Add(new(part.Spec, new CutPlacement(part.Spec.Id, part.LockedTransform.Value), default,
                        fixedFootprint, collision, solid, default, true));
                }
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException)
            {
                return RejectFixed(new RegionValidation([new(ValidationCode.Precision, sheet.Id)]));
            }
        }

        var failedOrientations = new Dictionary<RotationKey, (bool HasDomain, bool Limited)>();
        foreach (NestingPart part in requested.Where(part => !part.LockedTransform.HasValue))
        {
            cancellationToken.ThrowIfCancellationRequested();
            CutPartSpec spec = part.Spec;
            double tolerance = NestingObjects.Tolerance(spec, options.ToleranceMm);
            RegionValidation valid = cache?.Validation(spec.Id, () => ValidateRegion(spec.Id, spec.Geometry, tolerance))
                ?? ValidateRegion(spec.Id, spec.Geometry, tolerance);
            if (!valid.IsValid || !double.IsFinite(spec.ToolRadiusMm) ||
                spec.ToolRadiusMm < 0 || spec.ToolRadiusMm > PointMm.CoordinateLimit)
            {
                ledger.Add(spec.Id, new(spec.Id, UnplacedReason.InvalidGeometry, !valid.IsValid
                    ? valid.Findings : [new(ValidationCode.UnsafeToolpath, spec.Id)]));
                continue;
            }

            double[] angles = AllowedAngles(spec, sheet.GrainDegrees);
            if (forcedAngles is not null && forcedAngles.TryGetValue(spec.Id, out double forced))
                angles = angles.Contains(forced) ? [forced] : [];
            if (angles.Length == 0)
            {
                ledger.Add(spec.Id, new(spec.Id, UnplacedReason.Rotation, []));
                continue;
            }

            bool hasDomain = false, limited = false;
            Candidate? best = null;
            foreach (double angle in angles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RotationKey key = cache?.Key(part, angle) ?? default;
                if (cache is not null && failedOrientations.TryGetValue(key, out var failed))
                {
                    hasDomain |= failed.HasDomain;
                    limited |= failed.Limited;
                    continue;
                }
                bool foundDomain = false, reachedLimit = false;
                Candidate? candidate = null;
                try
                {
                    var rotation = new RigidTransform(default, angle, part.RotationPivot);
                    RotatedFootprint prepared = cache?.Rotation(part, angle,
                        () => PrepareRotation(part, rotation, options, cancellationToken))
                        ?? PrepareRotation(part, rotation, options, cancellationToken);
                    var (moved, collision, solidMaterial) = prepared;
                    long edge = NestingPolygons.Margin(options.EdgePaddingMm + material.ErrorMm + moved.ErrorMm);
                    if (ConfigurationKernel.Domain(material, moved, edge) is GridBounds domain)
                    {
                        foundDomain = true;
                        var candidates = new TranslationCandidates(domain, options.MaximumCandidatesPerRotation,
                            tolerance, cancellationToken);
                        candidate = Find(spec, rotation, key, moved, collision, solidMaterial, domain, edge, candidates);
                        reachedLimit = candidates.Truncated;
                    }
                }
                catch (Exception error) when (error is InvalidOperationException or ArgumentOutOfRangeException or OverflowException)
                {
                    reachedLimit = true;
                }
                hasDomain |= foundDomain;
                limited |= reachedLimit;
                if (candidate is not null && (best is null || candidate.Score.CompareTo(best.Score) < 0))
                    best = candidate;
                else if (candidate is null && cache is not null)
                    failedOrientations.Add(key, (foundDomain, reachedLimit));
            }

            if (best is null)
            {
                ledger.Add(spec.Id, new(spec.Id, limited ? UnplacedReason.SearchLimit
                    : hasDomain ? UnplacedReason.InsufficientSpace : UnplacedReason.TooLarge, []));
                continue;
            }

            accepted.Add(new AcceptedPart(spec, best.Placement, best.Translation, best.Occupied, best.Collision,
                best.SolidMaterial, best.Key, false));
            // Candidate witnesses depend on the placed geometry. Reuse failed
            // work only until the next accepted part changes that geometry.
            failedOrientations.Clear();
        }

        var placements = accepted.Select(a => a.Placement).ToImmutableArray();
        RegionValidation final = PlacementValidation.Validate(sheet.Material, accepted.Select(a => a.Spec),
            placements, validationOptions, cancellationToken);
        if (!final.IsValid)
        {
            // The public result never contains placements that failed the full
            // independent verification, even if their local candidates passed.
            foreach (AcceptedPart part in accepted)
                ledger.Add(part.Spec.Id, new(part.Spec.Id, UnplacedReason.InvalidGeometry, final.Findings));
            return Finish([], final);
        }
        GridBounds? occupied = null;
        foreach (AcceptedPart part in accepted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GridBounds bounds = NestingPolygons.Translate(part.Occupied.Bounds, part.Translation);
            occupied = occupied?.Union(bounds) ?? bounds;
        }
        return Finish(accepted.Where(part => !part.Spec.IsObstacle).Select(part => part.Placement).ToImmutableArray(),
            final, occupied, material.Bounds, accepted.Where(part => part.Spec.IsObstacle).Select(part => part.Placement).ToImmutableArray());

        PlacementRun Finish(ImmutableArray<CutPlacement> output, RegionValidation validation,
            GridBounds? occupied = null, GridBounds? sheetBounds = null, ImmutableArray<CutPlacement> obstacles = default) =>
            new(new TrueShapeResult(sheet.Id, output, requested.Where(part => ledger.ContainsKey(part.Spec.Id))
                .Select(part => ledger[part.Spec.Id]).ToImmutableArray(), validation)
                { Obstacles = obstacles.IsDefault ? [] : obstacles }, occupied, sheetBounds);

        PlacementRun RejectFixed(RegionValidation validation)
        {
            foreach (NestingPart part in requested)
                ledger.Add(part.Spec.Id, new(part.Spec.Id, UnplacedReason.FixedPosition, validation.Findings));
            return Finish([], validation);
        }

        RegionValidation ValidateRegion(Guid id, PartGeometry geometry, double? tolerance = null) => GeometryValidator.Validate(id, geometry,
            tolerance ?? options.ToleranceMm, cancellationToken: cancellationToken);

        Candidate? Find(CutPartSpec spec, RigidTransform rotation, RotationKey key, Footprint moved, Footprint collision,
            Footprint? solidMaterial, GridBounds domain, long edge, TranslationCandidates candidates)
        {
            var deferred = new List<Point64>();
            var forbidden = new List<Paths64>();
            try
            {
                return FindInConfigurationSpace();
            }
            catch (NestingLimitException) when (!spec.Toolpaths.IsDefaultOrEmpty ||
                accepted.Any(part => !part.Spec.Toolpaths.IsDefaultOrEmpty))
            {
                // With complex swept toolpaths, convex decomposition can exceed its budget.
                // These sparse anchors still go through the same exact placement validator.
                Candidate? fallback = Try(EnvelopeAnchors().Distinct().Where(point => point.X >= domain.Left &&
                    point.X <= domain.Right && point.Y >= domain.Bottom && point.Y <= domain.Top)
                    .OrderBy(point => point.Y).ThenBy(point => point.X).Take(options.MaximumCandidatesPerRotation), true);
                if (fallback is null) throw;
                return fallback;
            }

            IEnumerable<Point64> EnvelopeAnchors()
            {
                yield return new(domain.Left, domain.Bottom);
                yield return new(domain.Right, domain.Bottom);
                yield return new(domain.Left, domain.Top);
                yield return new(domain.Right, domain.Top);
                foreach (AcceptedPart other in accepted)
                {
                    GridBounds bounds = NestingPolygons.Translate(other.Collision.Bounds, other.Translation);
                    long gap = NestingPolygons.Margin(options.MinimumGapMm + collision.ErrorMm + other.Collision.ErrorMm) + 4;
                    long x = bounds.Right - collision.Bounds.Left + gap;
                    long y = bounds.Top - collision.Bounds.Bottom + gap;
                    yield return new(x, domain.Bottom);
                    yield return new(domain.Left, y);
                    yield return new(x, bounds.Bottom - collision.Bounds.Bottom);
                    yield return new(bounds.Left - collision.Bounds.Left, y);
                }
            }

            Candidate? FindInConfigurationSpace()
            {
                Paths64 exclusions = cache?.InnerFit(key, edge, () => kernel.InnerExclusions(voids, moved, edge))
                    ?? kernel.InnerExclusions(voids, moved, edge);
                forbidden.Add(exclusions);
                var blockers = new List<(AcceptedPart Part, long Margin)>();
                foreach (AcceptedPart other in accepted)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    long gap = NestingPolygons.Margin(options.MinimumGapMm + collision.ErrorMm + other.Collision.ErrorMm);
                    GridBounds bounds = NestingPolygons.Translate(other.Collision.Bounds, other.Translation);
                    var search = new GridBounds(bounds.Left - collision.Bounds.Right - gap,
                        bounds.Bottom - collision.Bounds.Top - gap, bounds.Right - collision.Bounds.Left + gap,
                        bounds.Top - collision.Bounds.Bottom + gap);
                    if (!search.IsNear(domain, 0))
                        continue;
                    Paths64 noFit = (other.Fixed ? null : cache?.NoFit(other.Key, key, gap, () => kernel.NoFit(other.Collision, collision, gap)))
                        ?? kernel.NoFit(other.Collision, collision, gap);
                    forbidden.Add(NestingPolygons.Translate(noFit, other.Translation));
                    blockers.Add((other, gap));
                }

                Paths64 allowed = kernel.FreeArea(domain, forbidden);
                Point64[] positive = candidates.PositiveArea(allowed);
                if (allowed.Count == 0)
                    return Try(positive.Concat(candidates.Boundaries(forbidden)).Concat(ContactWitnesses())
                        .OrderBy(point => point.Y).ThenBy(point => point.X), true);

                Candidate? located = Try(positive, false);
                if (located is not null)
                    return located;
                located = Try(candidates.Boundaries(forbidden).Concat(deferred)
                    .OrderBy(point => point.Y).ThenBy(point => point.X), true);
                if (located is not null)
                    return located;
                return Try(ContactWitnesses(), true);

                Point64[] ContactWitnesses()
                {
                    var contacts = new List<(Paths64 Boundary, long Margin)> { (material.Paths, edge) };
                    foreach (var (blocker, gap) in blockers)
                        contacts.Add((NestingPolygons.Translate(blocker.Collision.Paths, blocker.Translation), gap));
                    return candidates.Contacts(moved, contacts);
                }
            }

            Candidate? Try(IEnumerable<Point64> anchors, bool checkDegenerate)
            {
                foreach (Point64 anchor in anchors)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!checkDegenerate && forbidden.Any(polygon => StrictlyInside(anchor, polygon)))
                    {
                        // A collision-free isolated point can be removed when
                        // closed NFP cells regularize. Keep it for the verifier.
                        deferred.Add(anchor);
                        continue;
                    }

                    GridBounds translated = NestingPolygons.Translate(moved.Bounds, anchor);
                    var near = accepted.Where(other => translated.IsNear(
                        NestingPolygons.Translate(other.Occupied.Bounds, other.Translation),
                        options.MinimumGapMm + moved.ErrorMm + other.Occupied.ErrorMm + 4 / PolygonGrid.Scale)).ToArray();
                    if (solidMaterial is not null && OverlapsSolid(solidMaterial, anchor, near))
                        continue;

                    var transform = rotation with { Translation = PolygonGrid.FromGrid(anchor) };
                    var placement = new CutPlacement(spec.Id, transform);
                    var expected = near.Select(other => other.Spec).Append(spec);
                    var positions = near.Select(other => other.Placement).Append(placement);
                    if (!PlacementValidation.Validate(sheet.Material, expected, positions, validationOptions, cancellationToken).IsValid)
                        continue;

                    // Same bottom-left order in world coordinates across rotations.
                    return new Candidate(placement, anchor, moved, collision, solidMaterial, key,
                        (translated.Bottom, translated.Left, rotation.RotationDegrees));
                }
                return null;
            }
        }

        bool OverlapsSolid(Footprint moving, Point64 anchor, IReadOnlyList<AcceptedPart> near)
        {
            Paths64? proposed = null;
            foreach (AcceptedPart other in near)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Footprint solid = other.SolidMaterial!;
                if (!NestingPolygons.Translate(moving.Bounds, anchor).IsNear(
                    NestingPolygons.Translate(solid.Bounds, other.Translation), 0))
                    continue;
                proposed ??= NestingPolygons.Translate(moving.Paths, anchor);
                Paths64 fixedPaths = NestingPolygons.Translate(solid.Paths, other.Translation);
                Paths64 overlap = NestingPolygons.Run(ClipType.Intersection, proposed, fixedPaths, cancellationToken);
                if (overlap.Count > 0)
                    return true;
            }
            return false;
        }
    }

    internal static (Footprint Material, Footprint? Voids) PrepareSheet(NestingSheet sheet, TrueShapeOptions options,
        ConfigurationKernel kernel, CancellationToken token)
    {
        Footprint material = NestingPolygons.Prepare(sheet.Material, default, options.ToleranceMm, token);
        return (material, kernel.SheetVoids(material));
    }

    internal static RotatedFootprint PrepareRotation(NestingPart part, RigidTransform rotation, TrueShapeOptions options,
        CancellationToken token)
    {
        CutPartSpec spec = part.Spec;
        double tolerance = NestingObjects.Tolerance(spec, options.ToleranceMm);
        Footprint moved = NestingPolygons.Prepare(spec.Geometry, rotation, tolerance, token, spec);
        Footprint collision = options.AllowInside ? moved : moved.FillHoles(token);
        Footprint? solidMaterial = options.AllowInside ? null : spec.Toolpaths.IsDefaultOrEmpty ? collision
            : NestingPolygons.Prepare(spec.Geometry, rotation, tolerance, token).FillHoles(token);
        return new(moved, collision, solidMaterial);
    }

    internal static double[] AllowedAngles(CutPartSpec spec, double? sheetGrain)
    {
        IEnumerable<double> configured = spec.AllowedAngles.IsDefaultOrEmpty ? [0d] : spec.AllowedAngles;
        if (spec.GrainDegrees is double grain)
        {
            if (!double.IsFinite(grain) || sheetGrain is not double direction)
                return [];
            double target = Normalize(direction) - Normalize(grain);
            configured = configured.Where(angle => Math.Abs(Math.IEEERemainder(Normalize(angle) - target, 180)) <= 1e-8);
        }

        return configured.Where(double.IsFinite).Select(Normalize).Distinct().Order().ToArray();
    }

    private static double Normalize(double angle)
    {
        double degrees = angle % 360;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    private static bool StrictlyInside(Point64 point, Paths64 polygon)
    {
        bool inside = false;
        foreach (Path64 ring in polygon)
        {
            PolygonLocation location = PolygonOperations.Locate(point, ring);
            if (location == PolygonLocation.Boundary)
                return false;
            if (location == PolygonLocation.Inside)
                inside = !inside;
        }
        return inside;
    }

    private sealed record Candidate(CutPlacement Placement, Point64 Translation, Footprint Occupied,
        Footprint Collision, Footprint? SolidMaterial, RotationKey Key, (long Y, long X, double Angle) Score);

    private sealed record AcceptedPart(CutPartSpec Spec, CutPlacement Placement, Point64 Translation,
        Footprint Occupied, Footprint Collision, Footprint? SolidMaterial, RotationKey Key, bool Fixed);
}

internal sealed record RotatedFootprint(Footprint Occupied, Footprint Collision, Footprint? SolidMaterial);
internal readonly record struct PlacementRun(TrueShapeResult Layout, GridBounds? Occupied, GridBounds? Sheet);
