using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public sealed record MultiSheetPart(NestingPart Part, StockMaterial? Material = null,
    NestingObjectRole Role = NestingObjectRole.Part);

public sealed record MultiSheetOptions(StockSelection Selection = StockSelection.RemnantsThenStandard,
    int MaximumSheets = int.MaxValue, bool RetainRemnants = true, double MinimumRemnantAreaMm2 = 1,
    TrueShapeOptions? Placement = null, NestingSearchOptions? SearchPerSheet = null);

public sealed record MultiSheetLayout(int Number, NestingSheet Sheet, Guid? StockId, Guid? ContainerObjectId,
    StockMaterial? Material, ImmutableArray<CutPlacement> Placements, RegionValidation Validation)
{
    public string Name => $"Sheet {Number}";
}

public sealed class MultiSheetPlan
{
    internal MultiSheetPlan(StockSnapshot snapshot, ImmutableArray<MultiSheetLayout> sheets,
        ImmutableArray<UnnestedPart> unplaced, ImmutableArray<Guid> containers, ImmutableArray<Guid> excluded,
        ImmutableArray<GeneratedRemnant> remnants, ImmutableArray<ValidationFinding> remnantFindings)
    {
        InventoryId = snapshot.InventoryId;
        StockRevision = snapshot.Revision;
        Sheets = sheets;
        Unplaced = unplaced;
        ContainerObjectIds = containers;
        ExcludedObjectIds = excluded;
        Remnants = remnants;
        RemnantFindings = remnantFindings;
    }

    public Guid InventoryId { get; }
    public long StockRevision { get; }
    public ImmutableArray<MultiSheetLayout> Sheets { get; }
    public ImmutableArray<UnnestedPart> Unplaced { get; }
    public ImmutableArray<Guid> ContainerObjectIds { get; }
    public ImmutableArray<Guid> ExcludedObjectIds { get; }
    public ImmutableArray<GeneratedRemnant> Remnants { get; }
    public ImmutableArray<ValidationFinding> RemnantFindings { get; }
}

public static class MultiSheetNesting
{
    /// <summary>Builds a stock-independent preview. The preview does not reserve or consume physical sheets.</summary>
    public static MultiSheetPlan Preview(StockSnapshot stock, IEnumerable<MultiSheetPart> objects,
        MultiSheetOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(objects);
        options ??= new();
        if (!Enum.IsDefined(options.Selection) || options.MaximumSheets < 0 ||
            !double.IsFinite(options.MinimumRemnantAreaMm2) || options.MinimumRemnantAreaMm2 < 0)
            throw new ArgumentOutOfRangeException(nameof(options));

        CancellationToken token = cancellationToken;
        token.ThrowIfCancellationRequested();
        TrueShapeOptions placement = options.Placement ?? new();
        TrueShapeNesting.ValidatePlacementOptions(placement);
        var identities = new HashSet<Guid>();
        var parts = new Dictionary<Guid, NestingPart>();
        var remaining = new List<MultiSheetPart>();
        var offers = new List<Offer>();
        var containers = ImmutableArray.CreateBuilder<Guid>();
        var excluded = ImmutableArray.CreateBuilder<Guid>();
        var layouts = ImmutableArray.CreateBuilder<MultiSheetLayout>();
        var remnants = ImmutableArray.CreateBuilder<GeneratedRemnant>();
        var remnantFindings = ImmutableArray.CreateBuilder<ValidationFinding>();

        foreach (MultiSheetPart item in objects)
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(item);
            Guid id = item.Part.Spec.Id;
            if (id == Guid.Empty || !identities.Add(id) || !Enum.IsDefined(item.Role))
                throw new ArgumentException("Object identifiers must be nonempty and unique and roles must be valid.", nameof(objects));
            StockGeometry.ValidateMaterial(item.Material);
            switch (item.Role)
            {
                case NestingObjectRole.Container:
                    containers.Add(id);
                    if (options.Selection != StockSelection.StandardOnly)
                    {
                        var container = new StockSheet(id, $"C-{id:N}", StockSheetKind.Remnant, item.Part.Spec.Geometry,
                            1, item.Material, item.Part.Spec.GrainDegrees);
                        StockGeometry.Inspect(container, placement.ToleranceMm, token);
                        offers.Add(new Offer(container, id));
                    }
                    break;
                case NestingObjectRole.Excluded:
                    excluded.Add(id);
                    break;
                default:
                    remaining.Add(item);
                    parts.Add(id, item.Part);
                    break;
            }
        }

        if (options.Selection != StockSelection.StandardOnly)
            offers.AddRange(stock.Entries.Where(entry => entry.Sheet.Kind == StockSheetKind.Remnant)
                .Select(entry => new Offer(entry.Sheet, null)));
        if (options.Selection != StockSelection.RemnantsOnly)
            offers.AddRange(stock.Entries.Where(entry => entry.Sheet.Kind == StockSheetKind.Standard)
                .Select(entry => new Offer(entry.Sheet, null)));

        foreach (Offer offer in offers)
        {
            token.ThrowIfCancellationRequested();
            while (offer.Available && remaining.Count > 0 && layouts.Count < options.MaximumSheets)
            {
                token.ThrowIfCancellationRequested();
                var eligible = remaining.Where(part => Compatible(part.Material, offer.Stock.Material) is null)
                    .Select(part => part.Part).ToArray();
                if (eligible.Length == 0)
                    break;

                NestingSheet sheet = offer.NewInstance();
                TrueShapeResult? result = options.SearchPerSheet is NestingSearchOptions search
                    ? NestingOptimizer.Search(sheet, eligible, placement, search, token).BestLayout
                    : TrueShapeNesting.Place(sheet, eligible, placement, token);
                token.ThrowIfCancellationRequested();
                if (result is null || !result.Validation.IsValid || result.Placements.IsEmpty)
                    break;

                var layout = new MultiSheetLayout(layouts.Count + 1, sheet,
                    offer.SourceObjectId is null ? offer.Stock.Id : null, offer.SourceObjectId, offer.Stock.Material,
                    result.Placements, result.Validation);
                layouts.Add(layout);
                offer.Used++;
                var placedHere = result.Placements.Select(item => item.Id).ToHashSet();
                remaining.RemoveAll(item => placedHere.Contains(item.Part.Spec.Id));

                if (layout.StockId.HasValue && options.RetainRemnants)
                    StockRemnants.Collect(layout, offer.Stock, parts, placement, options.MinimumRemnantAreaMm2,
                        remnants, remnantFindings, token);
            }

            if (remaining.Count == 0 || layouts.Count == options.MaximumSheets)
                break;
        }

        var unplaced = ImmutableArray.CreateBuilder<UnnestedPart>(remaining.Count);
        foreach (MultiSheetPart item in remaining)
        {
            token.ThrowIfCancellationRequested();
            unplaced.Add(Diagnose(item));
        }
        return new MultiSheetPlan(stock, layouts.ToImmutable(), unplaced.MoveToImmutable(),
            containers.ToImmutable(), excluded.ToImmutable(), remnants.ToImmutable(), remnantFindings.ToImmutable());

        UnnestedPart Diagnose(MultiSheetPart item)
        {
            CutPartSpec spec = item.Part.Spec;
            RegionValidation valid = GeometryValidator.Validate(spec.Id, spec.Geometry, placement.ToleranceMm, cancellationToken: token);
            if (!valid.IsValid)
                return new(spec.Id, UnplacedReason.InvalidGeometry, valid.Findings);
            if (!double.IsFinite(spec.ToolRadiusMm) || spec.ToolRadiusMm < 0 || spec.ToolRadiusMm > PointMm.CoordinateLimit)
                return new(spec.Id, UnplacedReason.InvalidGeometry, [new(ValidationCode.UnsafeToolpath, spec.Id)]);
            if (offers.Count == 0)
                return new(spec.Id, UnplacedReason.StockUnavailable, []);

            UnplacedReason? mismatch = UnplacedReason.Material;
            var failures = new List<UnnestedPart>();
            bool fitsExhausted = false;
            foreach (Offer offer in offers)
            {
                token.ThrowIfCancellationRequested();
                UnplacedReason? conflict = Compatible(item.Material, offer.Stock.Material);
                if (conflict is not null)
                {
                    if (mismatch.HasValue && MatchDepth(conflict.Value) > MatchDepth(mismatch.Value))
                        mismatch = conflict;
                    continue;
                }
                mismatch = null;

                NestingSheet sheet = offer.NewInstance();
                TrueShapeResult single = TrueShapeNesting.Place(sheet, [item.Part], placement, token);
                if (single.Placements.Length > 0)
                {
                    if (offer.Available)
                        return new(spec.Id, layouts.Count == options.MaximumSheets ? UnplacedReason.SheetLimit
                            : UnplacedReason.SearchLimit, []);
                    fitsExhausted = true;
                    continue;
                }

                UnnestedPart failure = single.Unplaced[0];
                if (failure.Reason is UnplacedReason.TooLarge or UnplacedReason.InsufficientSpace &&
                    spec.GrainDegrees is null && WouldFitAtAnUnallowedRightAngle(sheet, item.Part))
                    failure = new(spec.Id, UnplacedReason.Rotation, []);
                failures.Add(failure);
            }
            if (fitsExhausted)
                return new(spec.Id, UnplacedReason.StockUnavailable, []);
            if (mismatch is UnplacedReason reason)
                return new(spec.Id, reason, []);
            return failures.MinBy(failure => DiagnosticPriority(failure.Reason))!;
        }

        bool WouldFitAtAnUnallowedRightAngle(NestingSheet sheet, NestingPart part)
        {
            double[] allowed = TrueShapeNesting.AllowedAngles(part.Spec, sheet.GrainDegrees);
            ImmutableArray<double> alternatives = new[] { 0d, 90d, 180d, 270d }.Except(allowed).ToImmutableArray();
            return !alternatives.IsEmpty && TrueShapeNesting.Place(sheet,
                [part with { Spec = part.Spec with { AllowedAngles = alternatives } }], placement, token).Placements.Length > 0;
        }
    }

    private static int DiagnosticPriority(UnplacedReason reason) => reason switch
    {
        UnplacedReason.SearchLimit => 0,
        UnplacedReason.Rotation => 1,
        UnplacedReason.InsufficientSpace => 2,
        UnplacedReason.TooLarge => 3,
        _ => 4
    };

    private static int MatchDepth(UnplacedReason reason) => reason switch
    {
        UnplacedReason.Layer => 2,
        UnplacedReason.Color => 1,
        _ => 0
    };

    private static UnplacedReason? Compatible(StockMaterial? required, StockMaterial? available)
    {
        if (!Matches(required?.MaterialType, available?.MaterialType) ||
            required?.ThicknessMm is double thickness && (available?.ThicknessMm is not double inStock ||
                Math.Abs(thickness - inStock) > 0.000001))
            return UnplacedReason.Material;
        if (!Matches(required?.Color, available?.Color))
            return UnplacedReason.Color;
        if (!Matches(required?.Layer, available?.Layer))
            return UnplacedReason.Layer;
        return null;

        static bool Matches(string? expected, string? observed) => string.IsNullOrWhiteSpace(expected) ||
            string.Equals(expected.Trim(), observed?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class Offer(StockSheet stock, Guid? sourceObjectId)
    {
        public StockSheet Stock { get; } = stock;
        public Guid? SourceObjectId { get; } = sourceObjectId;
        public int Used { get; set; }
        public bool Available => Used < Stock.Quantity;

        public NestingSheet NewInstance() => new(Guid.NewGuid(), Stock.Geometry, Stock.GrainDegrees);
    }
}
