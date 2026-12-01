using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public enum MultiplyArrangement { Packed, Grid, AlternatingGrid }

public sealed record MultiplyOptions(int? CopiesPerSource = null, int? Rows = null, int? Columns = null,
    double HorizontalGapMm = 0, double VerticalGapMm = 0, bool AutoRotate = true,
    MultiplyArrangement Arrangement = MultiplyArrangement.Packed, int MaximumCopies = 256);

public sealed record MultiplyCopy(Guid SourceId, int Index, MultiSheetPart Object);
public sealed record MultiplyPreview(MultiSheetPlan Plan, ImmutableArray<MultiplyCopy> Copies,
    ImmutableArray<UnnestedPart> CapacityDiagnostics, int PlacedCopyCount, bool BudgetLimited);

public static class MultiplyNesting
{
    /// <summary>Previews rigid copies of each source. A compound group is supplied as one source geometry.</summary>
    public static MultiplyPreview Preview(StockSnapshot stock, IEnumerable<MultiSheetPart> sources,
        MultiplyOptions? multiply = null, MultiSheetOptions? nesting = null,
        IEnumerable<MultiSheetPart>? containers = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(sources);
        multiply ??= new();
        nesting ??= new();
        if (multiply.CopiesPerSource is <= 0 || multiply.Rows is <= 0 or > 4096 || multiply.Columns is <= 0 or > 4096 ||
            multiply.MaximumCopies is < 1 or > 4096 || !Enum.IsDefined(multiply.Arrangement))
            throw new ArgumentOutOfRangeException(nameof(multiply));
        FitPolygons.ValidateArguments(multiply.HorizontalGapMm, 0.001);
        FitPolygons.ValidateArguments(multiply.VerticalGapMm, 0.001);
        TrueShapeOptions placement = nesting.Placement ?? new();
        TrueShapeNesting.ValidatePlacementOptions(placement);
        CancellationToken token = cancellationToken;
        token.ThrowIfCancellationRequested();
        MultiSheetPart[] prototypes = sources.Select(item => NestingObjects.Resolve(item, nesting.ObjectDefaults)).ToArray();
        MultiSheetPart[] material = (containers ?? []).Select(item => NestingObjects.Resolve(item, nesting.ObjectDefaults)).ToArray();
        if (prototypes.Length == 0 || prototypes.Any(item => item.Role != NestingObjectRole.Part || item.Part.Spec.IsObstacle) ||
            material.Any(item => item.Role != NestingObjectRole.Container))
            throw new ArgumentException("Multiply requires cut sources and optional separate container objects.");
        TrueShapeNesting.ReadParts(prototypes.Concat(material).Select(item => item.Part), token);
        if (multiply.CopiesPerSource is int count && (long)count * prototypes.Length > multiply.MaximumCopies)
            throw new ArgumentOutOfRangeException(nameof(multiply), "Requested copies exceed the configured safety limit.");

        bool maximum = !multiply.CopiesPerSource.HasValue;
        bool grid = multiply.Arrangement != MultiplyArrangement.Packed || multiply.Rows.HasValue || multiply.Columns.HasValue;
        int total = maximum ? Math.Min(multiply.MaximumCopies, CapacityUpperBound())
            : multiply.CopiesPerSource!.Value * prototypes.Length;
        var copies = ImmutableArray.CreateBuilder<MultiplyCopy>(total);
        ImmutableArray<double> noAllowedAngle = [double.NaN];
        for (int i = 0; i < total; i++)
        {
            token.ThrowIfCancellationRequested();
            MultiSheetPart source = prototypes[i % prototypes.Length];
            CutPartSpec original = source.Part.Spec;
            ImmutableArray<double> angles = original.AllowedAngles;
            if (!multiply.AutoRotate)
                angles = angles.IsDefaultOrEmpty || angles.Any(angle => double.IsFinite(angle) &&
                    Math.Abs(Math.IEEERemainder(angle, 360)) < 1e-8) ? [0] : noAllowedAngle;
            else if (angles.IsDefault)
                angles = [0, 90, 180, 270];
            var part = new NestingPart(original with { Id = Guid.NewGuid(), AllowedAngles = angles }, source.Part.RotationPivot);
            copies.Add(new(original.Id, 1 + i / prototypes.Length, source with { Part = part, FixedStockId = null }));
        }

        if (!grid)
            placement = placement with { MinimumGapMm = Math.Max(placement.MinimumGapMm,
                Math.Max(multiply.HorizontalGapMm, multiply.VerticalGapMm)) };
        var expanded = copies.Select(copy => copy.Object).Concat(material);
        MultiSheetPlan plan = MultiSheetNesting.PreviewCore(stock, expanded,
            nesting with { Placement = placement, ObjectDefaults = null },
            grid ? (sheet, candidates) => Grid(sheet, candidates, placement, multiply, nesting.Mode, token) : null, token);

        int placed = plan.Sheets.Sum(sheet => sheet.Placements.Length);
        bool budgetLimited = maximum && total == multiply.MaximumCopies && placed == total;
        ImmutableArray<UnnestedPart> capacityDiagnostics = maximum ? plan.Unplaced : [];
        if (maximum)
        {
            var declined = capacityDiagnostics.Select(item => item.PartId).ToHashSet();
            Dictionary<Guid, Guid> sourcesByCopy = copies.ToDictionary(copy => copy.Object.Part.Spec.Id, copy => copy.SourceId);
            capacityDiagnostics = capacityDiagnostics.GroupBy(item => sourcesByCopy[item.PartId])
                .Select(group => group.First() with { PartId = group.Key }).ToImmutableArray();
            plan = new MultiSheetPlan(stock, plan.Sheets, [], plan.ContainerObjectIds, plan.ExcludedObjectIds,
                plan.Remnants, plan.RemnantFindings, plan.Options) { SearchEvaluations = plan.SearchEvaluations };
            return new(plan, copies.Where(copy => !declined.Contains(copy.Object.Part.Spec.Id)).ToImmutableArray(),
                capacityDiagnostics, placed, budgetLimited);
        }
        return new(plan, copies.MoveToImmutable(), [], placed, budgetLimited);

        int CapacityUpperBound()
        {
            double availableArea = 0;
            foreach (StockEntry entry in stock.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (entry.Sheet.Kind == StockSheetKind.Standard && nesting.Selection == StockSelection.RemnantsOnly ||
                    entry.Sheet.Kind == StockSheetKind.Remnant && nesting.Selection == StockSelection.StandardOnly)
                    continue;
                availableArea += entry.Measurements.WidthMm * entry.Measurements.HeightMm * entry.Sheet.Quantity;
            }
            if (nesting.Selection != StockSelection.StandardOnly)
            {
                foreach (MultiSheetPart container in material)
                {
                    Footprint footprint = NestingPolygons.Prepare(container.Part.Spec.Geometry, default, placement.ToleranceMm, token);
                    availableArea += (double)(footprint.Bounds.Right - footprint.Bounds.Left) *
                        (footprint.Bounds.Top - footprint.Bounds.Bottom) / (PolygonGrid.Scale * PolygonGrid.Scale);
                }
            }
            if (availableArea == 0)
                return 0;

            double minimum = double.PositiveInfinity;
            foreach (MultiSheetPart prototype in prototypes)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    double tolerance = NestingObjects.Tolerance(prototype.Part.Spec, placement.ToleranceMm);
                    Footprint footprint = NestingPolygons.Prepare(prototype.Part.Spec.Geometry, default, tolerance, token);
                    long erosion = footprint.ErrorMm == 0 ? 0 : NestingPolygons.Margin(footprint.ErrorMm * 2) + 2;
                    double area = StockGeometry.Area(NestingPolygons.Offset(footprint.Paths, -erosion, 1, token));
                    if (area <= 0)
                        return multiply.MaximumCopies;
                    minimum = Math.Min(area, minimum);
                }
                catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException)
                {
                    return multiply.MaximumCopies;
                }
            }
            return (int)Math.Min(multiply.MaximumCopies, Math.Ceiling(availableArea / minimum));
        }
    }

    private static TrueShapeResult Grid(NestingSheet sheet, NestingPart[] parts, TrueShapeOptions placement,
        MultiplyOptions options, NestingMode mode, CancellationToken token)
    {
        var mask = new RectangleSheet(sheet, placement, token);
        var angles = new Dictionary<Guid, (RigidTransform Rotation, GridBounds Box)[]>();
        var waiting = new Dictionary<Guid, UnnestedPart>();
        long minimumGap = Math.Max(placement.AllowCommonLine ? 0 : 1, NestingPolygons.Margin(placement.MinimumGapMm));
        long horizontalGap = Math.Max(minimumGap, NestingPolygons.Margin(options.HorizontalGapMm));
        long verticalGap = Math.Max(minimumGap, NestingPolygons.Margin(options.VerticalGapMm));
        long availableWidth = mask.Frame.Right - mask.Frame.Left, availableHeight = mask.Frame.Top - mask.Frame.Bottom;
        long cellWidth = 0, cellHeight = 0;
        foreach (NestingPart part in parts)
        {
            token.ThrowIfCancellationRequested();
            RegionValidation valid = GeometryValidator.Validate(part.Spec.Id, part.Spec.Geometry,
                NestingObjects.Tolerance(part.Spec, placement.ToleranceMm), cancellationToken: token);
            if (!valid.IsValid || !double.IsFinite(part.Spec.ToolRadiusMm) || part.Spec.ToolRadiusMm is < 0 or > PointMm.CoordinateLimit)
            {
                waiting.Add(part.Spec.Id, new(part.Spec.Id, UnplacedReason.InvalidGeometry, valid.Findings));
                continue;
            }

            try
            {
                var orientations = TrueShapeNesting.AllowedAngles(part.Spec, sheet.GrainDegrees)
                    .Select(angle => new RigidTransform(default, angle, part.RotationPivot))
                    .Select(rotation => (Rotation: rotation, Box: RectangleSheet.PartBounds(part, rotation, placement, token)))
                    .Where(item => item.Box.Right - item.Box.Left <= availableWidth && item.Box.Top - item.Box.Bottom <= availableHeight)
                    .OrderByDescending(item => CellCount(item.Box)).ThenBy(item => (Int128)(item.Box.Right - item.Box.Left) *
                        (item.Box.Top - item.Box.Bottom))
                    .ThenBy(item => item.Box.Top - item.Box.Bottom).ThenBy(item => item.Rotation.RotationDegrees).ToArray();
                if (orientations.Length == 0)
                {
                    UnplacedReason reason = TrueShapeNesting.AllowedAngles(part.Spec, sheet.GrainDegrees).Length == 0
                        ? UnplacedReason.Rotation : UnplacedReason.TooLarge;
                    waiting.Add(part.Spec.Id, new(part.Spec.Id, reason, []));
                    continue;
                }
                angles.Add(part.Spec.Id, orientations);
                Include(orientations[0].Box);
                if (options.Arrangement == MultiplyArrangement.AlternatingGrid)
                    Include(Alternating(orientations)[0].Box);
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException)
            {
                waiting.Add(part.Spec.Id, new(part.Spec.Id, UnplacedReason.SearchLimit, []));
            }
        }
        if (angles.Count == 0)
            return new(sheet.Id, [], [.. waiting.Values], new([]));

        long columnPitch = cellWidth + horizontalGap, rowPitch = cellHeight + verticalGap;
        long columns = Math.Min(options.Columns ?? 4096, (mask.Frame.Right - mask.Frame.Left + horizontalGap) / columnPitch);
        long rows = Math.Min(options.Rows ?? 4096, (mask.Frame.Top - mask.Frame.Bottom + verticalGap) / rowPitch);
        long cells = Math.Min(rows * columns, 100_000);
        int tested = 0;
        var occupiedCells = new HashSet<long>();
        var accepted = new List<CutPlacement>();
        var specs = new List<CutPartSpec>();
        var validation = new SheetValidationOptions(placement.MinimumGapMm, placement.EdgePaddingMm,
            placement.ToleranceMm, sheet.GrainDegrees, placement.AllowCommonLine, placement.AllowInside);
        foreach (NestingPart part in parts)
        {
            token.ThrowIfCancellationRequested();
            if (!angles.TryGetValue(part.Spec.Id, out var orientations))
                continue;
            bool placed = false;
            orientations = orientations.Where(item => item.Box.Right - item.Box.Left <= cellWidth &&
                item.Box.Top - item.Box.Bottom <= cellHeight).ToArray();
            // Alternate by 180 degrees first; remaining allowed angles stay available on constrained sheets.
            var alternating = Alternating(orientations);
            for (long cell = 0; cell < cells && tested < 100_000 && !placed; cell++)
            {
                token.ThrowIfCancellationRequested();
                if (occupiedCells.Contains(cell))
                    continue;
                long row = cell / columns, column = cell % columns;
                long x = mask.Frame.Left + column * columnPitch, y = mask.Frame.Bottom + row * rowPitch;
                foreach (var item in options.Arrangement == MultiplyArrangement.AlternatingGrid && (row + column) % 2 != 0
                    ? alternating : orientations)
                {
                    if (++tested > 100_000)
                        break;
                    GridBounds box = new(x, y, x + item.Box.Right - item.Box.Left, y + item.Box.Top - item.Box.Bottom);
                    if (mode == NestingMode.Rectangle && !mask.Contains(box))
                        continue;
                    var transform = item.Rotation with { Translation = PolygonGrid.FromGrid(new(x - item.Box.Left, y - item.Box.Bottom)) };
                    var candidate = new CutPlacement(part.Spec.Id, transform);
                    if (!PlacementValidation.Validate(sheet.Material, [part.Spec], [candidate], validation, token).IsValid)
                        continue;
                    accepted.Add(candidate);
                    specs.Add(part.Spec);
                    occupiedCells.Add(cell);
                    placed = true;
                    break;
                }
            }
            if (!placed)
                waiting.Add(part.Spec.Id, new(part.Spec.Id, tested >= 100_000 || rows * columns > cells
                    ? UnplacedReason.SearchLimit : UnplacedReason.InsufficientSpace, []));
        }

        RegionValidation verified = PlacementValidation.Validate(sheet.Material, specs, accepted, validation, token);
        if (!verified.IsValid)
            return new(sheet.Id, [], [.. parts.Select(part => new UnnestedPart(part.Spec.Id, UnplacedReason.InvalidGeometry, verified.Findings))],
                verified);
        return new(sheet.Id, [.. accepted], [.. parts.Where(part => waiting.ContainsKey(part.Spec.Id))
            .Select(part => waiting[part.Spec.Id])], verified);

        long CellCount(GridBounds box) =>
            Math.Min(options.Columns ?? 4096, (availableWidth + horizontalGap) / (box.Right - box.Left + horizontalGap)) *
            Math.Min(options.Rows ?? 4096, (availableHeight + verticalGap) / (box.Top - box.Bottom + verticalGap));

        void Include(GridBounds box)
        {
            cellWidth = Math.Max(cellWidth, box.Right - box.Left);
            cellHeight = Math.Max(cellHeight, box.Top - box.Bottom);
        }

        static (RigidTransform Rotation, GridBounds Box)[] Alternating((RigidTransform Rotation, GridBounds Box)[] ordered) =>
            ordered.OrderBy(item => Math.Abs(180 - Math.Abs(item.Rotation.RotationDegrees -
                ordered[0].Rotation.RotationDegrees))).ToArray();
    }
}
