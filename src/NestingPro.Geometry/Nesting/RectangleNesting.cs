using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public enum RectangleHeuristic { BestShortSide, BottomLeft }
public sealed record RectangleOptions(RectangleHeuristic Heuristic = RectangleHeuristic.BestShortSide,
    int MaximumFreeRectangles = 1024);
public sealed record RectanglePreset(string Name, TrueShapeOptions Placement, RectangleOptions Packing);

public static class RectangleNesting
{
    public static TrueShapeResult Place(NestingSheet sheet, IEnumerable<NestingPart> parts,
        TrueShapeOptions? options = null, RectangleOptions? packing = null, CancellationToken cancellationToken = default)
    {
        options ??= new();
        packing ??= new();
        TrueShapeNesting.ValidateOptions(sheet, options);
        if (!Enum.IsDefined(packing.Heuristic) || packing.MaximumFreeRectangles is < 1 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(packing));

        CancellationToken token = cancellationToken;
        List<NestingPart> requested = TrueShapeNesting.ReadParts(parts, token);
        RegionValidation validSheet = GeometryValidator.Validate(sheet.Id, sheet.Material, options.ToleranceMm, cancellationToken: token);
        if (!validSheet.IsValid)
            return new(sheet.Id, [], requested.Select(p => new UnnestedPart(p.Spec.Id, UnplacedReason.InvalidGeometry, validSheet.Findings)).ToImmutableArray(), validSheet);

        return Pack(sheet, requested, options, packing, token, guardClearance: false);
    }

    private static TrueShapeResult Pack(NestingSheet sheet, List<NestingPart> requested, TrueShapeOptions options,
        RectangleOptions packing, CancellationToken token, bool guardClearance)
    {
        var accepted = new List<(NestingPart Part, CutPlacement Placement, GridBounds Box)>();
        var waiting = ImmutableArray.CreateBuilder<UnnestedPart>();
        var validation = new SheetValidationOptions(options.MinimumGapMm, options.EdgePaddingMm, options.ToleranceMm,
            sheet.GrainDegrees, options.AllowCommonLine, options.AllowInside);
        try
        {
            var mask = new RectangleSheet(sheet, options, token);
            var bin = new MaxRects(mask.Frame, packing.MaximumFreeRectangles, token);
            foreach (NestingPart part in requested.Where(part => part.LockedTransform.HasValue))
            {
                RigidTransform locked = part.LockedTransform!.Value;
                CutPlacement placement = new(part.Spec.Id, locked);
                GridBounds bounds = RectangleSheet.PartBounds(part, locked, options, token);
                if (!mask.Contains(bounds) || accepted.Any(other => mask.Conflicts(other.Box, bounds)))
                    return Reject(new([new(ValidationCode.LockedPosition, part.Spec.Id)]), UnplacedReason.FixedPosition);
                accepted.Add((part, placement, bounds));
                bin.Occupy(mask.Reserved(bounds));
            }
            if (accepted.Count > 0)
            {
                RegionValidation fixedValidation = Verify();
                if (!fixedValidation.IsValid)
                    return Reject(fixedValidation, UnplacedReason.FixedPosition);
            }

            foreach (NestingPart part in requested.Where(part => !part.LockedTransform.HasValue))
            {
                token.ThrowIfCancellationRequested();
                CutPartSpec spec = part.Spec;
                double tolerance = NestingObjects.Tolerance(spec, options.ToleranceMm);
                RegionValidation valid = GeometryValidator.Validate(spec.Id, spec.Geometry, tolerance, cancellationToken: token);
                if (!valid.IsValid || !double.IsFinite(spec.ToolRadiusMm) || spec.ToolRadiusMm is < 0 or > PointMm.CoordinateLimit)
                {
                    waiting.Add(new(spec.Id, UnplacedReason.InvalidGeometry, valid.IsValid
                        ? [new(ValidationCode.UnsafeToolpath, spec.Id)] : valid.Findings));
                    continue;
                }

                double[] angles = TrueShapeNesting.AllowedAngles(spec, sheet.GrainDegrees);
                if (angles.Length == 0)
                {
                    waiting.Add(new(spec.Id, UnplacedReason.Rotation, []));
                    continue;
                }

                (CutPlacement Placement, GridBounds Box, (long, long, long, long, double) Score)? best = null;
                bool possibleSize = false, limited = bin.Truncated;
                foreach (double angle in angles)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        RigidTransform rotation = new(default, angle, part.RotationPivot);
                        GridBounds local = RectangleSheet.PartBounds(part, rotation, options, token);
                        long width = local.Right - local.Left, height = local.Top - local.Bottom;
                        possibleSize |= width <= mask.Frame.Right - mask.Frame.Left && height <= mask.Frame.Top - mask.Frame.Bottom;
                        foreach (GridBounds free in bin.Free)
                        {
                            token.ThrowIfCancellationRequested();
                            var domain = new GridBounds(free.Left, free.Bottom, free.Right - width, free.Top - height);
                            if (domain.Right < domain.Left || domain.Top < domain.Bottom)
                                continue;

                            // Leave one grid step for translated coordinates at positive clearances,
                            // but keep exact-width and exact-height slots available.
                            long inset = guardClearance ? 1 : 0;
                            var interior = new GridBounds(
                                domain.Left + Math.Min(inset, (domain.Right - domain.Left) / 2),
                                domain.Bottom + Math.Min(inset, (domain.Top - domain.Bottom) / 2),
                                domain.Right, domain.Top);
                            Point64? anchor = mask.FindAnchor(interior, width, height, ref limited);
                            if (anchor is null && interior != domain)
                                anchor = mask.FindAnchor(domain, width, height, ref limited);
                            if (anchor is not Point64 point)
                                continue;
                            var box = new GridBounds(point.X, point.Y, point.X + width, point.Y + height);
                            long dx = domain.Right - domain.Left, dy = domain.Top - domain.Bottom;
                            var score = packing.Heuristic == RectangleHeuristic.BestShortSide
                                ? (Math.Min(dx, dy), Math.Max(dx, dy), point.Y, point.X, angle)
                                : (point.Y, point.X, Math.Min(dx, dy), Math.Max(dx, dy), angle);
                            if (best.HasValue && score.CompareTo(best.Value.Score) >= 0)
                                continue;
                            var translation = PolygonGrid.FromGrid(new(point.X - local.Left, point.Y - local.Bottom));
                            best = (new CutPlacement(spec.Id, rotation with { Translation = translation }), box, score);
                        }
                    }
                    catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
                    {
                        limited = true;
                    }
                }

                if (best is not { } selected)
                {
                    waiting.Add(new(spec.Id, limited ? UnplacedReason.SearchLimit :
                        possibleSize ? UnplacedReason.InsufficientSpace : UnplacedReason.TooLarge, []));
                    continue;
                }
                accepted.Add((part, selected.Placement, selected.Box));
                bin.Occupy(mask.Reserved(selected.Box));
            }
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        {
            return Reject(new([new(ValidationCode.Precision, sheet.Id)]), UnplacedReason.SearchLimit);
        }

        RegionValidation final = Verify();
        if (!guardClearance && final.Findings.Any(f => f.Code is ValidationCode.EdgeClearance or ValidationCode.PartClearance))
            return Pack(sheet, requested, options, packing, token, guardClearance: true);
        if (!final.IsValid)
            return Reject(final, UnplacedReason.InvalidGeometry);
        return new TrueShapeResult(sheet.Id, accepted.Where(a => !a.Part.Spec.IsObstacle).Select(a => a.Placement).ToImmutableArray(),
            waiting.ToImmutable(), final)
        {
            Obstacles = accepted.Where(a => a.Part.Spec.IsObstacle).Select(a => a.Placement).ToImmutableArray()
        };

        RegionValidation Verify() => PlacementValidation.Validate(sheet.Material, accepted.Select(a => a.Part.Spec),
            accepted.Select(a => a.Placement), validation, token);
        TrueShapeResult Reject(RegionValidation diagnostics, UnplacedReason reason) =>
            new(sheet.Id, [], requested.Select(part => new UnnestedPart(part.Spec.Id, reason, diagnostics.Findings)).ToImmutableArray(), diagnostics);
    }

    private sealed class MaxRects(GridBounds frame, int maximum, CancellationToken token)
    {
        private List<GridBounds> free = frame.Left < frame.Right && frame.Bottom < frame.Top ? [frame] : [];
        public IReadOnlyList<GridBounds> Free => free;
        public bool Truncated { get; private set; }

        public void Occupy(GridBounds used)
        {
            var next = new List<GridBounds>();
            foreach (GridBounds area in free)
            {
                token.ThrowIfCancellationRequested();
                if (used.Left >= area.Right || used.Right <= area.Left || used.Bottom >= area.Top || used.Top <= area.Bottom)
                {
                    next.Add(area);
                    continue;
                }
                if (used.Left > area.Left) next.Add(area with { Right = used.Left });
                if (used.Right < area.Right) next.Add(area with { Left = used.Right });
                if (used.Bottom > area.Bottom) next.Add(area with { Top = used.Bottom });
                if (used.Top < area.Top) next.Add(area with { Bottom = used.Top });
            }

            free = next.Distinct().OrderByDescending(area => (Int128)(area.Right - area.Left) * (area.Top - area.Bottom))
                .ThenBy(area => area.Bottom).ThenBy(area => area.Left).ToList();
            var kept = new List<GridBounds>();
            foreach (GridBounds area in free)
            {
                token.ThrowIfCancellationRequested();
                if (kept.Any(other => other.Encloses(area)))
                    continue;
                if (kept.Count == maximum)
                {
                    Truncated = true;
                    break;
                }
                kept.Add(area);
            }
            free = kept;
        }
    }
}

internal sealed class RectangleSheet
{
    private readonly TrueShapeOptions options;
    private readonly CancellationToken token;
    private readonly ConfigurationKernel kernel;
    private readonly Footprint? voids;
    private readonly Paths64? safeMaterial;
    private readonly Dictionary<(long Width, long Height), Paths64> iFps = [];
    private long cachedVertices;
    private readonly long padding;
    private readonly long gap;

    public RectangleSheet(NestingSheet sheet, TrueShapeOptions options, CancellationToken token)
    {
        this.options = options;
        this.token = token;
        kernel = new(options.ToleranceMm, options.MaximumConvexPairs, token);
        Footprint material = NestingPolygons.Prepare(sheet.Material, default, options.ToleranceMm, token);
        GridBounds bound = material.Bounds;
        padding = NestingPolygons.Margin(options.EdgePaddingMm + material.ErrorMm);
        gap = Math.Max(options.AllowCommonLine ? 0 : 1, NestingPolygons.Margin(options.MinimumGapMm));
        Frame = new(bound.Left + padding, bound.Bottom + padding, bound.Right - padding, bound.Top - padding);
        bool rectangular = material.Paths.Count == 1 && PolygonGrid.SignedTwiceArea(material.Paths[0]) ==
            (Int128)2 * (bound.Right - bound.Left) * (bound.Top - bound.Bottom);
        if (!rectangular)
        {
            double arc = Math.Max(1, options.ToleranceMm * PolygonGrid.Scale / 4);
            long guard = padding == 0 ? 0 : padding + (long)Math.Ceiling(arc) + 1;
            safeMaterial = NestingPolygons.Offset(material.Paths, -guard, arc, token);
            voids = kernel.SheetVoids(material);
            padding = guard;
        }
    }

    public GridBounds Frame { get; }

    public bool Contains(GridBounds box) => Frame.Encloses(box) &&
        (safeMaterial is null || NestingPolygons.Run(ClipType.Difference, [NestingPolygons.Box(box)], safeMaterial, token).Count == 0);

    public GridBounds Reserved(GridBounds box) => new(box.Left - gap, box.Bottom - gap, box.Right + gap, box.Top + gap);

    public bool Conflicts(GridBounds a, GridBounds b)
    {
        GridBounds separation = Reserved(a);
        return separation.Left < b.Right && separation.Right > b.Left &&
            separation.Bottom < b.Top && separation.Top > b.Bottom;
    }

    public Point64? FindAnchor(GridBounds domain, long width, long height, ref bool limited)
    {
        var first = new Point64(domain.Left, domain.Bottom);
        if (Contains(BoxAt(first)))
            return first;
        if (voids is null || safeMaterial!.Count == 0)
            return null;
        if (!iFps.TryGetValue((width, height), out Paths64? forbidden))
        {
            var moving = new Footprint([NestingPolygons.Box(new(0, 0, width, height))], 0);
            forbidden = kernel.InnerExclusions(voids, moving, padding);
            long vertices = forbidden.Sum(path => (long)path.Count);
            if (iFps.Count < 128 && cachedVertices + vertices <= NestingPolygons.MaxVertices)
            {
                iFps.Add((width, height), forbidden);
                cachedVertices += vertices;
            }
        }
        var witnesses = new TranslationCandidates(domain, options.MaximumCandidatesPerRotation, options.ToleranceMm, token);
        Paths64 allowed = kernel.FreeArea(domain, [forbidden]);
        foreach (Point64 anchor in witnesses.PositiveArea(allowed))
            if (Contains(BoxAt(anchor)))
                return anchor;
        foreach (Point64 anchor in witnesses.Boundaries([forbidden]))
            if (Contains(BoxAt(anchor)))
                return anchor;
        limited |= witnesses.Truncated;
        return null;

        GridBounds BoxAt(Point64 position) => new(position.X, position.Y, position.X + width, position.Y + height);
    }

    public static GridBounds PartBounds(NestingPart part, RigidTransform transform, TrueShapeOptions options, CancellationToken token)
    {
        Footprint material = NestingPolygons.Prepare(part.Spec.Geometry, transform,
            NestingObjects.Tolerance(part.Spec, options.ToleranceMm), token, part.Spec);
        GridBounds box = material.Bounds;
        long error = NestingPolygons.Margin(material.ErrorMm);
        return new(box.Left - error, box.Bottom - error, box.Right + error, box.Top + error);
    }
}
