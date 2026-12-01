using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using NestingPro.Core;
using NestingPro.CorelBridge;
using NestingPro.Geometry.Nesting;
using NestingPro.Presentation;

namespace NestingPro.Desktop;

internal sealed partial class StudioViewModel
{
    private Guid? manualPart;
    private Guid? manualSheet;
    private string manualX = "", manualY = "", manualAngle = "";
    private ManualAlignment selectedAlignment;
    private ImmutableArray<ManualChoice> manualParts = [];
    private ImmutableArray<ManualChoice> manualSheets = [];

    private CorelLayoutDraft? Editor => Frame?.Editing as CorelLayoutDraft;
    public bool LayoutTool => Tool is StudioTool.TrueShape or StudioTool.Rectangle or StudioTool.Multiply;
    public bool CanEditLayout => LayoutTool && !ShowOriginal && !Busy && preview.IsCurrent && Editor?.Sheets.Any() == true;
    public ImmutableArray<ManualChoice> ManualParts => manualParts;
    public ImmutableArray<ManualChoice> ManualSheets => manualSheets;
    public string? CanvasSelection => manualPart is Guid id && !ShowOriginal && Editor is { } draft
        ? draft.Label(id) : Selection?.Label;
    public Guid? ManualPart
    {
        get => manualPart;
        set
        {
            if (!Set(ref manualPart, value)) return;
            UpdateManualValues();
            RefreshManualCommands();
        }
    }
    public Guid? ManualSheet { get => manualSheet; set => Set(ref manualSheet, value); }
    public string ManualX { get => manualX; set => Set(ref manualX, value); }
    public string ManualY { get => manualY; set => Set(ref manualY, value); }
    public string ManualAngle { get => manualAngle; set => Set(ref manualAngle, value); }
    public ManualAlignment SelectedAlignment { get => selectedAlignment; set => Set(ref selectedAlignment, value); }
    public bool PartLocked => Editor?.Positions.FirstOrDefault(position => position.PartId == manualPart)?.Locked == true;
    public string LockText => T(PartLocked ? "UnlockPosition" : "LockPosition");
    public IEnumerable<ManualAlignmentChoice> Alignments => Enum.GetValues<ManualAlignment>()
        .Select(value => new ManualAlignmentChoice(value, T(value.ToString())));
    public Relay PlaceCommand { get; private set; } = null!;
    public Relay LockCommand { get; private set; } = null!;
    public Relay AlignCommand { get; private set; } = null!;
    public Relay UndoPositionCommand { get; private set; } = null!;
    public Relay RedoPositionCommand { get; private set; } = null!;

    private void InitializeManual()
    {
        PlaceCommand = new(async () =>
        {
            if (ManualPart is not Guid part || ManualSheet is not Guid sheet ||
                !StudioPreset.TryNumber(ManualX, Language, out double x) ||
                !StudioPreset.TryNumber(ManualY, Language, out double y) ||
                !StudioPreset.TryNumber(ManualAngle, Language, out double angle))
            {
                Status = T("PositionInput");
                return;
            }
            await EditLayout(draft => draft.Move(part, sheet, new(x, y), angle));
        }, () => CanEditLayout && ManualPart.HasValue && !PartLocked);
        LockCommand = new(async () =>
        {
            if (ManualPart is not Guid part) return;
            bool locked = !PartLocked;
            await EditLayout(draft => draft.Edit(session => session.SetLocked([part], locked)));
        }, () => CanEditLayout && Editor!.Positions.Any(position => position.PartId == manualPart));
        AlignCommand = new(async () =>
        {
            if (ManualPart is not Guid part) return;
            ManualAlignment alignment = SelectedAlignment;
            await EditLayout(draft => draft.Edit(session => CorelLayoutDraft.Commit(session, session.Align([part], alignment))));
        }, () => CanEditLayout && !PartLocked && Editor!.Positions.Any(position => position.PartId == manualPart));
        UndoPositionCommand = new(async () => await EditLayout(draft => draft.Edit(session => session.Undo())),
            () => CanEditLayout && Editor!.CanUndo);
        RedoPositionCommand = new(async () => await EditLayout(draft => draft.Edit(session => session.Redo())),
            () => CanEditLayout && Editor!.CanRedo);
    }

    internal async Task<bool> EditLayout(Action<CorelLayoutDraft> edit)
    {
        if (!CanEditLayout || Frame is not { Editing: CorelLayoutDraft draft } frame)
            return false;
        int id = ++refreshId;
        Busy = true;
        Status = T("Working");
        try
        {
            PreviewFrame changed = await Task.Run(() =>
            {
                long started = Stopwatch.GetTimestamp();
                CorelLayoutDraft edited = draft.Fork();
                edit(edited);
                return StudioBackend.LayoutFrame(edited, frame.Original, backend.IsDocument, default) with
                {
                    Elapsed = frame.Elapsed + Stopwatch.GetElapsedTime(started)
                };
            });
            if (disposed || id != refreshId || !preview.Replace(frame, changed))
                return false;
            RefreshManualSelection();
            Status = T("Ready");
            ChangedAll();
            return true;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        {
            if (!disposed && id == refreshId)
                Status = T("Error") + " · " + error.Message;
            return false;
        }
        finally
        {
            if (!disposed && id == refreshId)
                Busy = false;
        }
    }

    public async Task MoveOnCanvas(Guid part, double dx, double dy)
    {
        if (!CanEditLayout || Editor?.Positions.FirstOrDefault(row => row.PartId == part) is not { Locked: false })
            return;
        await EditLayout(draft => draft.Edit(session => CorelLayoutDraft.Commit(session, session.Translate([part], dx, dy))));
    }

    private void RefreshManualSelection()
    {
        Guid? prior = manualPart;
        if (Editor is { } editor)
        {
            var placed = editor.Positions.Select(position => position.PartId).ToHashSet();
            manualParts = [.. editor.PartIds.Select(id => new ManualChoice(id,
                placed.Contains(id) ? editor.Label(id) : editor.Label(id) + " · " + T("Unplaced")))];
            manualSheets = [.. editor.Sheets.Select(sheet => new ManualChoice(sheet.Sheet.Id,
                string.Format(T("SheetLabel"), sheet.Number)))];
        }
        else
        {
            manualParts = [];
            manualSheets = [];
        }
        Changed(nameof(ManualParts));
        Changed(nameof(ManualSheets));
        manualPart = manualParts.Any(choice => choice.Id == prior) ? prior : manualParts.FirstOrDefault()?.Id;
        Changed(nameof(ManualPart));
        UpdateManualValues();
    }

    private void UpdateManualValues()
    {
        var position = Editor?.Positions.FirstOrDefault(row => row.PartId == manualPart);
        PointMm location = position is not null ? Editor!.PositionAt(position.PartId, position.Transform) : default;
        var culture = CultureInfo.GetCultureInfo(Language == StudioLanguage.Turkish ? "tr-TR" : "en-US");
        ManualSheet = position?.SheetId ?? ManualSheets.FirstOrDefault()?.Id;
        ManualX = location.X.ToString("0.####", culture);
        ManualY = location.Y.ToString("0.####", culture);
        ManualAngle = (position?.Transform.RotationDegrees ?? 0).ToString("0.##", culture);
        Changed(nameof(CanvasSelection));
        Changed(nameof(LockText));
    }

    private void RefreshManualCommands()
    {
        Changed(nameof(CanEditLayout));
        Changed(nameof(CanvasSelection));
        PlaceCommand.Update();
        LockCommand.Update();
        AlignCommand.Update();
        UndoPositionCommand.Update();
        RedoPositionCommand.Update();
    }

    public IEnumerable<StockRow> StockRows
    {
        get
        {
            if (Frame is not { Stock.IsDefaultOrEmpty: false } frame) yield break;
            var culture = CultureInfo.GetCultureInfo(Language == StudioLanguage.Turkish ? "tr-TR" : "en-US");
            foreach (var row in frame.Stock)
            {
                var metrics = new List<string>
                {
                    Metric("StockPlaced", row.Placed.ToString(culture)),
                    Metric("TotalArea", Area(row.TotalAreaMm2)),
                    Metric("UsableArea", Area(row.UsableAreaMm2)),
                    Metric("PartArea", Area(row.PartsAreaMm2)),
                    Metric("Envelope", Area(row.EnvelopeAreaMm2)),
                    Metric("CutLength", row.CutLengthMm.ToString("N2", culture) + " mm"),
                    Metric("TotalUse", row.TotalUse.ToString("P1", culture)),
                    Metric("UsableUse", row.UsableUse.ToString("P1", culture)),
                    Metric("EnvelopeUse", row.EnvelopeUse.ToString("P1", culture)),
                    Metric("FreeArea", Area(row.FreeAreaMm2))
                };
                if (row.RemainingUnits is int remaining)
                    metrics.Add(Metric("PreviewStock", remaining.ToString(culture)));
                if (row.ReusableAreaMm2 is double reuse && row.WasteAreaMm2 is double waste)
                {
                    metrics.Add(Metric("ReusableArea", Area(reuse) + " · " + row.RemnantCount!.Value.ToString(culture)));
                    metrics.Add(Metric("Waste", Area(waste) + " · " + row.WasteRatio!.Value.ToString("P1", culture)));
                }
                yield return new(string.Format(T("SheetLabel"), row.Number), metrics);
            }

            string Area(double area) => area.ToString("N2", culture) + " mm²";
            string Metric(string key, string value) => $"{T(key)} · {value}";
        }
    }

    public sealed record ManualChoice(Guid Id, string Label);
    public sealed record ManualAlignmentChoice(ManualAlignment Value, string Label);
    public sealed record StockRow(string Title, IReadOnlyList<string> Metrics);
}
