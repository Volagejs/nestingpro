using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Validation;

namespace NestingPro.CorelBridge;

internal sealed class CorelLayoutDraft(CorelWriteSession? owner, StockSnapshot stock, MultiSheetPlan initial,
    IReadOnlyDictionary<Guid, PreparedLayoutPart> parts, WriteLayoutOptions settings, ImmutableArray<string> warnings,
    int skipped)
{
    private ManualNestingSession? manual;
    private readonly MultiSheetPlan original = initial;
    private readonly Dictionary<Guid, int> originalNumbers = initial.Sheets.ToDictionary(sheet => sheet.Sheet.Id, sheet => sheet.Number);
    private readonly Dictionary<Guid, string> labels = parts.GroupBy(entry => entry.Value.Source.Id)
        .SelectMany(group => group.Select((entry, index) =>
            (entry.Key, Label: group.Count() == 1 ? $"#{group.Key}" : $"#{group.Key} · {index + 1}")))
        .ToDictionary(entry => entry.Key, entry => entry.Label);
    private IEnumerable<MultiSheetPart> Inputs => parts.Values.Select(part => part.Input);
    public MultiSheetPlan Plan { get; private set; } = initial;
    public int Unplaced => Plan.Unplaced.Length + skipped;
    public bool CanUndo => manual?.CanUndo == true;
    public bool CanRedo => manual?.CanRedo == true;
    public ImmutableArray<ManualPosition> Positions => manual?.Positions ?? [.. original.Sheets.SelectMany(sheet =>
        sheet.Placements.Select(item => new ManualPosition(item.Id, sheet.Sheet.Id, item.Transform)))];
    public IEnumerable<MultiSheetLayout> Sheets => original.Sheets;
    public IEnumerable<Guid> PartIds => Positions.Select(position => position.PartId).Concat(Plan.Unplaced.Select(item => item.PartId));
    public string Label(Guid partId) => labels[partId];

    public CorelLayoutDraft Fork() => new(owner, stock, original, parts, settings, warnings, skipped)
    {
        Plan = Plan,
        manual = manual?.Fork()
    };

    public void Edit(Action<ManualNestingSession> change, CancellationToken token = default)
    {
        manual ??= ManualNestingSession.FromPreview(original, Inputs, cancellationToken: token);
        change(manual);
        Plan = manual.BuildStockPreview(stock, original, token);
    }

    public PointMm PositionAt(Guid partId, RigidTransform transform)
    {
        PartGeometry geometry = parts[partId].Input.Part.Spec.Geometry;
        return CurveBounds.Of(new(
            NativeCurveWriter.Transform(geometry.OuterContours, transform, default),
            NativeCurveWriter.Transform(geometry.InnerContours, transform, default),
            geometry.FillRule), default).Minimum;
    }

    public void Move(Guid partId, Guid sheetId, PointMm location, double angle)
    {
        var transform = new RigidTransform(default, angle, parts[partId].Input.Part.RotationPivot);
        PointMm current = PositionAt(partId, transform);
        transform = transform with { Translation = new(location.X - current.X, location.Y - current.Y) };
        Edit(session => Commit(session, session.Preview([new(partId, sheetId, transform)])));
    }

    public static void Commit(ManualNestingSession session, ManualDraft draft)
    {
        if (!draft.Validation.IsValid)
            throw new InvalidOperationException(string.Join(", ", draft.Validation.Findings.Select(finding => finding.Code).Distinct()));
        session.Commit(draft);
    }

    public ImmutableArray<SheetLayoutStatistics> Statistics(CancellationToken token) =>
        [.. StockLayoutStatistics.Measure(Plan, stock, Inputs, settings.Padding, token)
            .Select((row, index) => row with { Number = originalNumbers[Plan.Sheets[index].Sheet.Id] })];

    public ImmutableArray<string> Details => warnings.AddRange(Plan.Unplaced.Select(item =>
        $"Shape {parts[item.PartId].Source.Id}: {item.Reason}"))
        .AddRange(Plan.RemnantFindings.Select(item => $"Remnant / Artık: {item.Code}"));

    public CorelWritePlan ToWritePlan(CancellationToken token = default) =>
        ToWritePlan(Pages(token));

    public CorelWritePlan ToWritePlan(ImmutableArray<WritePage> pages) =>
        new(owner ?? throw new InvalidOperationException("The sample has no CorelDRAW document."),
            pages, Details, Unplaced > 0);

    public ImmutableArray<WritePage> Pages(CancellationToken token)
    {
        var pages = ImmutableArray.CreateBuilder<WritePage>();
        var validation = new SheetValidationOptions(settings.Gap, settings.Padding, settings.Tolerance, AllowInside: settings.AllowInside);
        foreach (MultiSheetLayout sheet in Plan.Sheets)
        {
            token.ThrowIfCancellationRequested();
            var objects = sheet.Placements.Select(placement =>
            {
                PreparedLayoutPart part = parts[placement.Id];
                WriteSource source = part.Source;
                CutPartSpec cut = part.Input.Part.Spec;
                PartGeometry? compensatedNominal = part.Compensated
                    ? new(NativeCurveWriter.Transform(cut.Geometry.OuterContours, placement.Transform, default),
                        NativeCurveWriter.Transform(cut.Geometry.InnerContours, placement.Transform, default), cut.Geometry.FillRule)
                    : null;
                return new WriteObject(string.IsNullOrWhiteSpace(source.Name) ? $"Nesting Pro {source.Id}" : source.Name,
                    part.Vectors.Select(vector => vector with
                    {
                        Contours = NativeCurveWriter.Transform(vector.Contours, placement.Transform, default)
                    }).ToImmutableArray(), compensatedNominal, cut.ToolRadiusMm, placement.Id);
            }).ToImmutableArray();
            int number = originalNumbers[sheet.Sheet.Id];
            pages.Add(new WritePage($"Nesting Pro {number}", CurveBounds.Of(sheet.Sheet.Material, token), objects,
                sheet.Sheet.Material, validation, sheet.ContainerObjectId.HasValue, number));
        }
        return pages.ToImmutable();
    }
}
