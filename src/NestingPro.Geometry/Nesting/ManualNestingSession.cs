using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public sealed record ManualSheet(NestingSheet Sheet, StockMaterial? Material = null);
public sealed record ManualPosition(Guid PartId, Guid SheetId, RigidTransform Transform, bool Locked = false);
public enum ManualAlignment { Left, CenterX, Right, Bottom, CenterY, Top }

public sealed class ManualDraft
{
    internal ManualDraft(ManualNestingSession owner, long revision, ImmutableArray<ManualPosition> positions,
        ImmutableArray<Guid> unplaced, RegionValidation validation)
    {
        Owner = owner;
        Revision = revision;
        Positions = positions;
        UnplacedObjectIds = unplaced;
        Validation = validation;
    }

    internal ManualNestingSession Owner { get; }
    internal long Revision { get; }
    public ImmutableArray<ManualPosition> Positions { get; }
    public ImmutableArray<Guid> UnplacedObjectIds { get; }
    public RegionValidation Validation { get; }
}

/// <summary>Managed sheet-local editing session for preview, validation, and verified undo/redo.</summary>
public sealed class ManualNestingSession
{
    private readonly Dictionary<Guid, ManualSheet> sheets;
    private readonly Dictionary<Guid, MultiSheetPart> parts;
    private readonly MultiSheetOptions options;
    private readonly TrueShapeOptions placement;
    private readonly Stack<ImmutableArray<ManualPosition>> undo = new();
    private readonly Stack<ImmutableArray<ManualPosition>> redo = new();
    private long revision;

    public ManualNestingSession(IEnumerable<ManualSheet> sheets, IEnumerable<MultiSheetPart> objects,
        IEnumerable<ManualPosition>? initial = null, MultiSheetOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(objects);
        this.options = options ?? new();
        placement = this.options.Placement ?? new();
        TrueShapeNesting.ValidatePlacementOptions(placement);
        if (!Enum.IsDefined(this.options.Mode))
            throw new ArgumentOutOfRangeException(nameof(options));
        this.sheets = sheets.ToDictionary(sheet => sheet.Sheet.Id);
        foreach (ManualSheet sheet in this.sheets.Values)
        {
            TrueShapeNesting.ValidateOptions(sheet.Sheet, placement);
            StockGeometry.ValidateMaterial(sheet.Material);
        }
        parts = objects.Select(item => NestingObjects.Resolve(item, this.options.ObjectDefaults))
            .Where(item => item.Role == NestingObjectRole.Part).ToDictionary(item => item.Part.Spec.Id);
        TrueShapeNesting.ReadParts(parts.Values.Select(item => item.Part), cancellationToken);
        foreach (MultiSheetPart item in parts.Values)
            StockGeometry.ValidateMaterial(item.Material);

        Positions = (initial ?? []).ToImmutableArray();
        RegionValidation validation = Validate(Positions, cancellationToken);
        if (!validation.IsValid)
            throw new ArgumentException($"Invalid initial layout: {string.Join(", ", validation.Findings)}", nameof(initial));
        foreach (MultiSheetPart item in parts.Values.Where(item => item.Part.LockedTransform.HasValue))
        {
            ManualPosition? position = Positions.FirstOrDefault(pos => pos.PartId == item.Part.Spec.Id);
            if (position is null || !position.Locked || position.Transform != item.Part.LockedTransform)
                throw new ArgumentException("Every fixed source requires the same locked initial position.", nameof(initial));
        }
    }

    public ImmutableArray<ManualPosition> Positions { get; private set; }
    public ImmutableArray<Guid> UnplacedObjectIds => Unplaced(Positions);
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    private ManualNestingSession(ManualNestingSession source)
    {
        sheets = source.sheets;
        parts = source.parts;
        options = source.options;
        placement = source.placement;
        Positions = source.Positions;
        revision = source.revision;
        undo = new(source.undo.Reverse());
        redo = new(source.redo.Reverse());
    }

    public ManualNestingSession Fork() => new(this);

    public static ManualNestingSession FromPreview(MultiSheetPlan preview, IEnumerable<MultiSheetPart> objects,
        MultiSheetOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        options ??= preview.Options;
        var excluded = preview.ExcludedObjectIds.ToHashSet();
        MultiSheetPart[] input = objects.Select(item => NestingObjects.Resolve(item, options.ObjectDefaults))
            .Where(item => !excluded.Contains(item.Part.Spec.Id)).ToArray();
        var fixedIds = input.Where(item => item.Part.LockedTransform.HasValue).Select(item => item.Part.Spec.Id).ToHashSet();
        var positions = preview.Sheets.SelectMany(sheet => sheet.Placements.Concat(sheet.Obstacles)
            .Select(item => new ManualPosition(item.Id, sheet.Sheet.Id, item.Transform, fixedIds.Contains(item.Id))));
        return new ManualNestingSession(preview.Sheets.Select(sheet => new ManualSheet(sheet.Sheet, sheet.Material)),
            input, positions, options with { ObjectDefaults = null }, cancellationToken);
    }

    public ManualDraft Preview(IEnumerable<ManualPosition> changes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var updated = Positions.ToDictionary(item => item.PartId);
        var findings = ImmutableArray.CreateBuilder<ValidationFinding>();
        var changedIds = new HashSet<Guid>();
        foreach (ManualPosition edit in changes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!changedIds.Add(edit.PartId))
            {
                findings.Add(new(ValidationCode.DuplicatePart, edit.PartId));
                continue;
            }
            if (updated.TryGetValue(edit.PartId, out ManualPosition? prior) && prior.Locked && prior != edit)
                findings.Add(new(ValidationCode.LockedPosition, edit.PartId));
            updated[edit.PartId] = edit;
        }
        return Draft(updated.Values.ToImmutableArray(), findings.ToImmutable(), cancellationToken);
    }

    public ManualDraft Translate(IEnumerable<Guid> selection, double dx, double dy, Guid? targetSheetId = null,
        CancellationToken cancellationToken = default) => Preview(Select(selection).Select(position => position with
    {
        SheetId = targetSheetId ?? position.SheetId,
        Transform = position.Transform with
        {
            Translation = new PointMm(position.Transform.Translation.X + dx, position.Transform.Translation.Y + dy)
        }
    }), cancellationToken);

    public ManualDraft Rotate(IEnumerable<Guid> selection, double degrees, bool absolute = false,
        CancellationToken cancellationToken = default) => Preview(Select(selection).Select(position => position with
    {
        Transform = position.Transform with
        {
            RotationDegrees = absolute ? degrees : position.Transform.RotationDegrees + degrees
        }
    }), cancellationToken);

    public ManualDraft Align(IEnumerable<Guid> selection, ManualAlignment alignment, Guid? targetPartId = null,
        CancellationToken cancellationToken = default)
    {
        ManualPosition[] selected = Select(selection);
        Guid sheet = selected[0].SheetId;
        if (selected.Any(position => position.SheetId != sheet))
            throw new ArgumentException("Align requires objects on the same sheet.", nameof(selection));
        GridBounds box = selected.Select(Bounds).Aggregate((a, b) => a.Union(b));
        GridBounds target;
        if (targetPartId is Guid targetId)
        {
            ManualPosition other = Select([targetId])[0];
            if (other.SheetId != sheet || selected.Any(position => position.PartId == targetId))
                throw new ArgumentException("The reference object must be outside the selection on the same sheet.", nameof(targetPartId));
            target = Bounds(other);
        }
        else
        {
            target = new RectangleSheet(sheets[sheet].Sheet, placement, cancellationToken).Frame;
        }

        double delta = (Coordinate(target) - Coordinate(box)) / PolygonGrid.Scale;
        bool horizontal = alignment is ManualAlignment.Left or ManualAlignment.CenterX or ManualAlignment.Right;
        return Translate(selected.Select(position => position.PartId), horizontal ? delta : 0, horizontal ? 0 : delta,
            cancellationToken: cancellationToken);

        GridBounds Bounds(ManualPosition pos) => RectangleSheet.PartBounds(parts[pos.PartId].Part, pos.Transform,
            placement, cancellationToken);
        double Coordinate(GridBounds bounds) => alignment switch
        {
            ManualAlignment.Left => bounds.Left,
            ManualAlignment.CenterX => (bounds.Left + bounds.Right) / 2d,
            ManualAlignment.Right => bounds.Right,
            ManualAlignment.Bottom => bounds.Bottom,
            ManualAlignment.CenterY => (bounds.Bottom + bounds.Top) / 2d,
            ManualAlignment.Top => bounds.Top,
            _ => throw new ArgumentOutOfRangeException(nameof(alignment))
        };
    }

    public ManualDraft PreviewAutomatic(CancellationToken cancellationToken = default)
    {
        var fixedPositions = Positions.Where(position => position.Locked).ToDictionary(position => position.PartId);
        var remaining = parts.Values.Where(item => !fixedPositions.ContainsKey(item.Part.Spec.Id)).ToList();
        var updated = ImmutableArray.CreateBuilder<ManualPosition>();
        var findings = ImmutableArray.CreateBuilder<ValidationFinding>();
        foreach (ManualSheet current in sheets.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fixedHere = fixedPositions.Values.Where(position => position.SheetId == current.Sheet.Id)
                .Select(position => parts[position.PartId].Part with { LockedTransform = position.Transform });
            var moving = remaining.Where(item => MultiSheetNesting.Compatible(item.Material, current.Material) is null)
                .Select(item => item.Part with { LockedTransform = null });
            NestingPart[] candidates = fixedHere.Concat(moving).ToArray();
            if (candidates.Length == 0)
                continue;
            TrueShapeResult? result = options.Mode == NestingMode.Rectangle
                ? RectangleNesting.Place(current.Sheet, candidates, placement, options.Rectangle, cancellationToken)
                : options.SearchPerSheet is NestingSearchOptions search
                    ? NestingOptimizer.Search(current.Sheet, candidates, placement, search, cancellationToken).BestLayout
                    : TrueShapeNesting.Place(current.Sheet, candidates, placement, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result is null || !result.Validation.IsValid)
            {
                findings.AddRange(result?.Validation.Findings ?? [new(ValidationCode.Precision, current.Sheet.Id)]);
                continue;
            }
            var ids = new HashSet<Guid>();
            foreach (CutPlacement cut in result.Placements.Concat(result.Obstacles))
            {
                ids.Add(cut.Id);
                updated.Add(new(cut.Id, current.Sheet.Id, cut.Transform, fixedPositions.ContainsKey(cut.Id)));
            }
            remaining.RemoveAll(item => ids.Contains(item.Part.Spec.Id));
        }

        return Draft(updated.ToImmutable(), findings.ToImmutable(), cancellationToken);
    }

    public void Commit(ManualDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Owner != this || draft.Revision != revision || !draft.Validation.IsValid)
            throw new InvalidOperationException("Apply requires a current, verified draft from this session.");
        Store(draft.Positions);
    }

    public void SetLocked(IEnumerable<Guid> selection, bool locked)
    {
        var ids = Select(selection).Select(item => item.PartId).ToHashSet();
        if (!locked && ids.Any(id => parts[id].Part.Spec.IsObstacle))
            throw new InvalidOperationException("A fixed obstacle can only be changed through its object settings.");
        Store(Positions.Select(item => ids.Contains(item.PartId) ? item with { Locked = locked } : item).ToImmutableArray());
    }

    public bool Undo() => Restore(undo, redo);
    public bool Redo() => Restore(redo, undo);

    public MultiSheetPlan BuildStockPreview(StockSnapshot stock, MultiSheetPlan source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(source);
        if (source.InventoryId != stock.InventoryId || source.StockRevision != stock.Revision)
            throw new StockConflictException("The original plan belongs to a different or outdated stock snapshot.");
        if (source.Options.Mode != options.Mode || source.Options.Placement != placement)
            throw new ArgumentException("An edited stock preview must preserve its verification settings.", nameof(source));
        if (source.Sheets.Length != sheets.Count || source.Sheets.Any(layout =>
            !sheets.TryGetValue(layout.Sheet.Id, out ManualSheet? manual) ||
            manual.Sheet != layout.Sheet || manual.Material != layout.Material))
            throw new ArgumentException("The stock preview must contain the same physical sheets.", nameof(source));
        IEnumerable<Guid> originalIds = source.Unplaced.Select(item => item.PartId)
            .Concat(source.Sheets.SelectMany(sheet => sheet.Placements.Concat(sheet.Obstacles)).Select(item => item.Id));
        if (!originalIds.ToHashSet().SetEquals(parts.Keys))
            throw new ArgumentException("The stock preview must contain the same source objects.", nameof(source));
        RegionValidation validation = Validate(Positions, cancellationToken);
        if (!validation.IsValid)
            throw new InvalidOperationException("Invalid manual positions cannot produce an approvable preview.");

        var layouts = ImmutableArray.CreateBuilder<MultiSheetLayout>();
        var remnants = ImmutableArray.CreateBuilder<GeneratedRemnant>();
        var warnings = ImmutableArray.CreateBuilder<ValidationFinding>();
        var sourceParts = parts.ToDictionary(entry => entry.Key, entry => entry.Value.Part);
        foreach (MultiSheetLayout previous in source.Sheets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ManualPosition[] onSheet = Positions.Where(pos => pos.SheetId == previous.Sheet.Id).ToArray();
            ImmutableArray<CutPlacement> cuts = onSheet.Where(pos => !parts[pos.PartId].Part.Spec.IsObstacle)
                .Select(pos => new CutPlacement(pos.PartId, pos.Transform)).ToImmutableArray();
            if (cuts.IsEmpty)
                continue;
            var replaced = previous with
            {
                Number = layouts.Count + 1,
                Placements = cuts,
                Obstacles = onSheet.Where(pos => parts[pos.PartId].Part.Spec.IsObstacle)
                    .Select(pos => new CutPlacement(pos.PartId, pos.Transform)).ToImmutableArray(),
                Validation = validation
            };
            layouts.Add(replaced);
            if (options.RetainRemnants && replaced.StockId is Guid id)
                StockRemnants.Collect(replaced, stock.Entries.Single(entry => entry.Sheet.Id == id).Sheet, sourceParts,
                    placement, options.MinimumRemnantAreaMm2, remnants, warnings, cancellationToken);
        }
        var placed = layouts.SelectMany(layout => layout.Placements.Concat(layout.Obstacles)).Select(cut => cut.Id).ToHashSet();
        var waiting = parts.Keys.Where(id => !placed.Contains(id)).Select(id => new UnnestedPart(id,
            UnplacedReason.InsufficientSpace, [])).ToImmutableArray();
        return new MultiSheetPlan(stock, layouts.ToImmutable(), waiting, source.ContainerObjectIds, source.ExcludedObjectIds,
            remnants.ToImmutable(), warnings.ToImmutable(), source.Options) { SearchEvaluations = source.SearchEvaluations };
    }

    private ManualDraft Draft(ImmutableArray<ManualPosition> proposed, ImmutableArray<ValidationFinding> initial,
        CancellationToken token) => new(this, revision, proposed, Unplaced(proposed),
            new(initial.AddRange(Validate(proposed, token).Findings)));

    private ImmutableArray<Guid> Unplaced(ImmutableArray<ManualPosition> positions) =>
        parts.Keys.Except(positions.Select(position => position.PartId)).ToImmutableArray();

    private RegionValidation Validate(ImmutableArray<ManualPosition> positions, CancellationToken token)
    {
        var findings = ImmutableArray.CreateBuilder<ValidationFinding>();
        var seen = new HashSet<Guid>();
        var bySheet = new Dictionary<Guid, List<ManualPosition>>();
        foreach (ManualPosition position in positions)
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(position.PartId))
                findings.Add(new(ValidationCode.DuplicatePart, position.PartId));
            else if (!parts.TryGetValue(position.PartId, out MultiSheetPart? item))
                findings.Add(new(ValidationCode.UnknownPart, position.PartId));
            else if (!sheets.TryGetValue(position.SheetId, out ManualSheet? sheet))
                findings.Add(new(ValidationCode.UnknownSheet, position.PartId, position.SheetId));
            else if (!item.Part.Spec.IsObstacle && MultiSheetNesting.Compatible(item.Material, sheet.Material) is not null)
                findings.Add(new(ValidationCode.StockRestriction, position.PartId, position.SheetId));
            else if (item.Part.Spec.IsObstacle && !position.Locked)
                findings.Add(new(ValidationCode.LockedPosition, position.PartId));
            else
            {
                if (!bySheet.TryGetValue(position.SheetId, out List<ManualPosition>? list))
                    bySheet.Add(position.SheetId, list = []);
                list.Add(position);
            }
        }
        foreach (var (id, layout) in bySheet)
        {
            token.ThrowIfCancellationRequested();
            NestingSheet sheet = sheets[id].Sheet;
            var options = new SheetValidationOptions(placement.MinimumGapMm, placement.EdgePaddingMm, placement.ToleranceMm,
                sheet.GrainDegrees, placement.AllowCommonLine, placement.AllowInside);
            RegionValidation validated = PlacementValidation.Validate(sheet.Material,
                layout.Select(pos => parts[pos.PartId].Part.Spec),
                layout.Select(pos => new CutPlacement(pos.PartId, pos.Transform)), options, token);
            findings.AddRange(validated.Findings);
            if (this.options.Mode == NestingMode.Rectangle && validated.IsValid)
            {
                var mask = new RectangleSheet(sheet, placement, token);
                var boxes = new List<(Guid Id, GridBounds Bounds)>();
                foreach (ManualPosition pos in layout)
                {
                    GridBounds bounds = RectangleSheet.PartBounds(parts[pos.PartId].Part, pos.Transform, placement, token);
                    if (!mask.Contains(bounds))
                        findings.Add(new(ValidationCode.OutsideSheet, pos.PartId, id));
                    foreach (var previous in boxes.Where(box => mask.Conflicts(box.Bounds, bounds)))
                        findings.Add(new(ValidationCode.Overlap, pos.PartId, previous.Id));
                    boxes.Add((pos.PartId, bounds));
                }
            }
        }
        return new RegionValidation(findings.ToImmutable());
    }

    private ManualPosition[] Select(IEnumerable<Guid> selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var ids = selection.ToHashSet();
        ManualPosition[] selected = Positions.Where(pos => ids.Contains(pos.PartId)).ToArray();
        if (selected.Length == 0 || selected.Length != ids.Count)
            throw new ArgumentException("The selection must identify existing placements.", nameof(selection));
        return selected;
    }

    private void Store(ImmutableArray<ManualPosition> positions)
    {
        if (positions.AsSpan().SequenceEqual(Positions.AsSpan()))
            return;
        undo.Push(Positions);
        redo.Clear();
        Positions = positions;
        revision++;
    }

    private bool Restore(Stack<ImmutableArray<ManualPosition>> source, Stack<ImmutableArray<ManualPosition>> target)
    {
        if (!source.TryPop(out ImmutableArray<ManualPosition> positions))
            return false;
        target.Push(Positions);
        Positions = positions;
        revision++;
        return true;
    }
}
