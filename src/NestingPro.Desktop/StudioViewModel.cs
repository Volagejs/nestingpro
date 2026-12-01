using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Presentation;

namespace NestingPro.Desktop;

internal sealed partial class StudioViewModel : Observable, IDisposable
{
    private readonly PresetStore store;
    private readonly IStudioBackend backend;
    private readonly PreviewCoordinator preview;
    private StudioPreset baseline;
    private StudioTool tool;
    private StudioLanguage language;
    private StudioTheme theme;
    private string status = "";
    private string presetName = "";
    private string containerIds = "", relations = "", nodes = "";
    private bool acceptAppearance, original, live = true, busy;
    private int refreshId;
    private StudioPreset? selectedPreset;
    private VectorShape? selection;
    private ImmutableArray<StudioPreset> presets;
    private ImmutableArray<StudioField> fields = [];
    private bool disposed;

    public StudioViewModel(IStudioBackend backend, PresetStore store, WorkspaceSettings workspace, StudioTool tool)
    {
        this.backend = backend;
        this.store = store;
        preview = new(backend);
        this.tool = tool;
        language = workspace.Language;
        theme = workspace.Theme;
        string? loadError = null;
        try { presets = store.Load(); }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            presets = StudioPreset.BuiltIn;
            loadError = error.Message;
        }
        baseline = workspace.LastPreset ?? StudioPreset.Default;
        selectedPreset = presets.FirstOrDefault(item => item.Name == baseline.Name);
        CalculateCommand = new(async () => await Refresh(true), () => !busy);
        StopCommand = new(Stop, () => busy);
        ResetCommand = new(Reset);
        SaveCommand = new(Save);
        ApplyCommand = new(() => ApplyRequested?.Invoke(), () => !busy && preview.CanApply);
        InitializeManual();
        LoadFields(baseline);
        Status = loadError is null ? T("Pending") : T("Error") + " · " + loadError;
    }

    public Relay CalculateCommand { get; }
    public Relay StopCommand { get; }
    public Relay ResetCommand { get; }
    public Relay SaveCommand { get; }
    public Relay ApplyCommand { get; }
    public event Action? ApplyRequested;
    public event Action? FormChanged;

    public StudioTool Tool
    {
        get => tool;
        set
        {
            if (tool == value) return;
            StudioPreset values = TryRead(out var preset) ? preset : baseline;
            tool = value;
            LoadFields(values);
            ChangedAll();
            Changed(nameof(Tool));
            Edit();
        }
    }

    public StudioLanguage Language
    {
        get => language;
        set
        {
            if (language == value) return;
            language = value;
            RefreshManualSelection();
            Status = T(busy ? "Working" : Frame is null ? "Pending" : "Ready");
            ChangedAll();
            Changed(nameof(Language));
            FormChanged?.Invoke();
        }
    }

    public StudioTheme Theme { get => theme; set => Set(ref theme, value); }
    public bool ShowOriginal { get => original; set { if (Set(ref original, value)) { Changed(nameof(Scene)); RefreshManualCommands(); } } }
    public bool Live { get => live; set { if (Set(ref live, value) && value) Edit(); } }
    public bool Busy { get => busy; private set { if (Set(ref busy, value)) RefreshCommands(); } }
    public string Status { get => status; private set => Set(ref status, value); }
    public string PresetName { get => presetName; set => Set(ref presetName, value); }
    public ImmutableArray<StudioPreset> Presets { get => presets; private set => Set(ref presets, value); }
    public StudioPreset? SelectedPreset
    {
        get => selectedPreset;
        set
        {
            if (value is null || !Set(ref selectedPreset, value))
                return;
            baseline = value;
            LoadFields(value);
            Edit();
        }
    }
    public PreviewFrame? Frame => preview.Frame;
    public ImmutableArray<PreviewSheet> Scene => Frame is null ? [] : ShowOriginal
        ? [new("0", Frame.Original)] : Frame.Pages;
    public ImmutableArray<VectorShape> Objects => Frame?.Original ?? [];
    public VectorShape? Selection { get => selection; set { if (Set(ref selection, value)) Changed(nameof(CanvasSelection)); } }
    public ImmutableArray<string> Details => Frame?.Details.Select(message => StudioStrings.Details(Language, message)).ToImmutableArray() ?? [];
    public string Context => T(backend.IsDocument ? "Document" : "Example");
    public bool IsDocument => backend.IsDocument;
    public bool CanApply => IsDocument && !Busy && preview.CanApply;
    public string Summary
    {
        get
        {
            if (Frame is not { } frame)
                return "";
            var culture = CultureInfo.GetCultureInfo(Language == StudioLanguage.Turkish ? "tr-TR" : "en-US");
            string count = $"{T(Tool is StudioTool.SmartDivide or StudioTool.CadTools ? "Changed" : "Placed")} {frame.Placed}  ·  " +
                $"{T(Tool is StudioTool.SmartDivide or StudioTool.CadTools ? "Skipped" : "Unplaced")} {frame.Unplaced}";
            if (frame.SheetCount > 0)
                count += $"  ·  {T("Sheets").Replace(Language == StudioLanguage.Turkish ? "En fazla " : "Maximum ", "")} {frame.SheetCount}";
            if (frame.InputCount is int input)
                count += $"  ·  {T("SourceCount")} {input}";
            if (frame.OuterCount is int outer)
                count += $"  ·  {T("Outers")} {outer}";
            if (frame.HoleCount is int holes)
                count += $"  ·  {T("Holes")} {holes}";
            if (frame.Evaluations is int evaluations)
                count += $"  ·  {T("Evaluations")} {evaluations}";
            return count + $"  ·  {T("Elapsed")} {frame.Elapsed.TotalSeconds.ToString("0.00", culture)} s";
        }
    }
    public string SheetInfo
    {
        get
        {
            if (Tool is StudioTool.SmartDivide or StudioTool.CadTools || !TryRead(out var p) || p.UsePage)
                return "";
            return string.Format(Language == StudioLanguage.Turkish ? CultureInfo.GetCultureInfo("tr-TR") : CultureInfo.InvariantCulture,
                T("Usable"), Math.Max(0, p.Width - 2 * p.EdgePadding), Math.Max(0, p.Height - 2 * p.EdgePadding));
        }
    }
    public string this[string key] => T(key);
    public IEnumerable<StudioField> Fields => fields;
    public string T(string key) => StudioStrings.Text(Language, key);

    public async Task Refresh(bool optimize)
    {
        if (disposed)
            return;
        int id = ++refreshId;
        if (!TryRead(out StudioPreset settings))
        {
            preview.Invalidate();
            Busy = false;
            RefreshCommands();
            return;
        }
        if (Tool == StudioTool.CadTools && settings.CadMethod is not (CadMethod.Chamfer or CadMethod.Kerf
            or CadMethod.LeadIn or CadMethod.LeadOut) && settings.SizeType is null)
        {
            preview.Invalidate();
            Status = T("CadChoose");
            Busy = false;
            RefreshCommands();
            return;
        }
        Busy = true;
        Status = T("Working");
        try
        {
            bool accepted = await preview.RefreshAsync(new(Tool, settings, optimize, containerIds, relations, acceptAppearance, nodes),
                optimize ? TimeSpan.Zero : TimeSpan.FromMilliseconds(230));
            if (id == refreshId && accepted && !disposed)
            {
                RefreshManualSelection();
                Status = T(Frame is { Pages.IsEmpty: true } ? "Nothing" : optimize ? "Ready" : "Quick");
                ChangedAll();
            }
        }
        catch (Exception error) when (id == refreshId && !disposed)
        {
            Status = T("Error") + " · " + error.Message;
        }
        finally
        {
            if (id == refreshId && !disposed)
                Busy = false;
        }
    }

    public bool Apply(bool partial)
    {
        try
        {
            int count = preview.Apply(partial);
            Status = string.Format(T("Written"), count);
            RefreshCommands();
            return true;
        }
        catch (Exception error)
        {
            Status = T("Error") + " · " + error.Message;
            return false;
        }
    }

    public void Import(string file) => FileAction(() =>
    {
        StudioPreset p = store.Import(file);
        store.Save(p);
        Presets = store.Load();
        SelectedPreset = Presets.First(item => item.Name == p.Name);
        Status = T("Imported");
    });

    public void Export(string file)
    {
        if (TryRead(out StudioPreset p))
            FileAction(() => { store.Export(p, file); Status = T("Exported"); });
    }

    public StudioPreset LastPreset => TryRead(out StudioPreset p, report: false) ? p : baseline;

    private void Save()
    {
        if (!TryRead(out StudioPreset preset))
            return;
        FileAction(() =>
        {
            store.Save(preset);
            Presets = store.Load();
            selectedPreset = Presets.First(item => item.Name == preset.Name);
            baseline = preset;
            Changed(nameof(SelectedPreset));
            Status = T("Saved");
        });
    }

    private void FileAction(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Status = T("Error") + " · " + error.Message;
        }
    }

    private void Edit()
    {
        preview.Invalidate();
        RefreshCommands();
        Changed(nameof(SheetInfo));
        if (Live)
            _ = Refresh(false);
        else
            Status = T("Pending");
    }

    private void Stop()
    {
        refreshId++;
        preview.Stop();
        Busy = false;
        Status = T("Stopped");
    }

    private void Reset()
    {
        containerIds = relations = nodes = "";
        acceptAppearance = false;
        LoadFields(baseline);
        Stop();
        Edit();
    }

    private void RefreshCommands()
    {
        Changed(nameof(CanApply));
        CalculateCommand.Update();
        StopCommand.Update();
        ApplyCommand.Update();
        RefreshManualCommands();
    }

    private void LoadFields(StudioPreset p)
    {
        PresetName = p.Name;
        var list = ImmutableArray.CreateBuilder<StudioField>();
        if (Tool is StudioTool.TrueShape or StudioTool.Rectangle or StudioTool.Multiply)
        {
            Flag("UsePage", p.UsePage, (s, v) => s with { UsePage = v });
            Num("Width", p.Width, (s, v) => s with { Width = v });
            Num("Height", p.Height, (s, v) => s with { Height = v });
            Num("Padding", p.EdgePadding, (s, v) => s with { EdgePadding = v });
            Num("Gap", p.Gap, (s, v) => s with { Gap = v });
            Int("Sheets", p.Sheets, (s, v) => s with { Sheets = v }, "Layout");
            Flag("Rotate", p.Rotate, (s, v) => s with { Rotate = v }, "Layout");
            if (Tool != StudioTool.Rectangle)
                Flag("Inside", p.AllowInside, (s, v) => s with { AllowInside = v }, "Layout");
            Text("Containers", containerIds, v => containerIds = v, "Layout", "ContainersHint");
            Num("Tolerance", p.Tolerance, (s, v) => s with { Tolerance = v }, "Advanced");
            Choice("PrepareDivide", p.PrepareDivide, (s, v) => s with { PrepareDivide = v }, "Advanced");
            Flag("ConvertText", p.ConvertText, (s, v) => s with { ConvertText = v }, "Advanced");
            Flag("PrepareRepair", p.PrepareRepair, (s, v) => s with { PrepareRepair = v }, "Advanced");
            Text("Relations", relations, v => relations = v, "Advanced", "RelationsHint");
            Add(new("Appearance", "Advanced", acceptAppearance, (s, v) => { acceptAppearance = (bool)v; return s; }));
            Flag("PrepareCorners", p.PrepareCorners, (s, v) => s with { PrepareCorners = v }, "Advanced");
            Add(new("CadMethod", "Advanced", (p.CadMethod is CadMethod.Kerf or CadMethod.LeadIn or CadMethod.LeadOut
                ? CadMethod.Chamfer : p.CadMethod).ToString(),
                (s, v) => s with { CadMethod = Enum.Parse<CadMethod>((string)v) },
                Enum.GetNames<CadMethod>().Where(key => key is not ("Kerf" or "LeadIn" or "LeadOut")).ToArray()));
            Num("Size", p.Size, (s, v) => s with { Size = v }, "Advanced");
            Add(new("SizeType", "Advanced", p.SizeType?.ToString() ?? "Choose",
                (s, v) => s with { SizeType = Enum.TryParse((string)v, out ReliefSizeType type) ? type : null },
                ["Choose", .. Enum.GetNames<ReliefSizeType>()]));
            Num("MinimumAngle", p.MinimumAngle, (s, v) => s with { MinimumAngle = v }, "Advanced");
            Num("MaximumAngle", p.MaximumAngle, (s, v) => s with { MaximumAngle = v }, "Advanced");
            Num("Clearance", p.Clearance, (s, v) => s with { Clearance = v }, "Advanced");
            Num("ExtensionOffset", p.ExtensionOffset, (s, v) => s with { ExtensionOffset = v }, "Advanced");
            Num("LeadInMm", p.LeadInMm, (s, v) => s with { LeadInMm = v }, "Advanced");
            Num("LeadOutMm", p.LeadOutMm, (s, v) => s with { LeadOutMm = v }, "Advanced");
            Num("KerfWidthMm", p.KerfWidthMm, (s, v) => s with { KerfWidthMm = v }, "Advanced");
            Num("ToolTolerance", p.ToolTolerance, (s, v) => s with { ToolTolerance = v }, "Advanced");
            Flag("SkipInvalid", p.SkipInvalid, (s, v) => s with { SkipInvalid = v }, "Advanced");
            if (Tool != StudioTool.Rectangle)
            {
                Choice("Search", p.Search, (s, v) => s with { Search = v }, "Advanced");
                Int("Seconds", p.Seconds, (s, v) => s with { Seconds = v }, "Advanced");
                Int("Count", p.Count, (s, v) => s with { Count = v }, "Advanced");
            }
            if (Tool == StudioTool.Multiply)
            {
                Int("Copies", p.Copies, (s, v) => s with { Copies = v });
                Flag("MaximumCopies", p.MaximumCopies, (s, v) => s with { MaximumCopies = v });
                Flag("Grid", p.Grid, (s, v) => s with { Grid = v }, "Layout");
                Int("Rows", p.Rows, (s, v) => s with { Rows = v }, "Layout");
                Int("Columns", p.Columns, (s, v) => s with { Columns = v }, "Layout");
                Num("HorizontalGap", p.HorizontalGap, (s, v) => s with { HorizontalGap = v }, "Layout");
                Num("VerticalGap", p.VerticalGap, (s, v) => s with { VerticalGap = v }, "Layout");
                Flag("Alternate", p.Alternate, (s, v) => s with { Alternate = v }, "Layout");
            }
        }
        else if (Tool == StudioTool.SmartDivide)
        {
            Choice("Divide", p.Divide, (s, v) => s with { Divide = v });
            Flag("ConvertText", p.ConvertText, (s, v) => s with { ConvertText = v });
            Text("Relations", relations, v => relations = v, "Advanced", "RelationsHint");
            Add(new("Appearance", "Advanced", acceptAppearance, (s, v) => { acceptAppearance = (bool)v; return s; }));
            Num("ToolTolerance", p.ToolTolerance, (s, v) => s with { ToolTolerance = v }, "Advanced");
        }
        else
        {
            Choice("CadMethod", p.CadMethod, (s, v) => s with { CadMethod = v });
            Num("Size", p.Size, (s, v) => s with { Size = v });
            Add(new("SizeType", "Main", p.SizeType?.ToString() ?? "Choose",
                (s, v) => s with { SizeType = Enum.TryParse((string)v, out ReliefSizeType type) ? type : null },
                ["Choose", .. Enum.GetNames<ReliefSizeType>()]));
            Num("MinimumAngle", p.MinimumAngle, (s, v) => s with { MinimumAngle = v }, "Advanced");
            Num("MaximumAngle", p.MaximumAngle, (s, v) => s with { MaximumAngle = v }, "Advanced");
            Num("Clearance", p.Clearance, (s, v) => s with { Clearance = v }, "Advanced");
            Num("ExtensionOffset", p.ExtensionOffset, (s, v) => s with { ExtensionOffset = v }, "Advanced");
            Num("ToolTolerance", p.ToolTolerance, (s, v) => s with { ToolTolerance = v }, "Advanced");
            Text("Nodes", nodes, v => nodes = v, "Advanced", "NodesHint");
        }
        fields = list.ToImmutable();
        FormChanged?.Invoke();

        void Add(StudioField field)
        {
            field.Edited += Edit;
            list.Add(field);
        }
        void Num(string key, double value, Func<StudioPreset, double, StudioPreset> setter, string tab = "Main") =>
            Add(new(key, tab, value.ToString(CultureInfo.InvariantCulture), (s, v) =>
                StudioPreset.TryNumber((string)v, Language, out double parsed) ? setter(s, parsed) : throw new FormatException()));
        void Int(string key, int value, Func<StudioPreset, int, StudioPreset> setter, string tab = "Main") =>
            Add(new(key, tab, value.ToString(CultureInfo.InvariantCulture), (s, v) =>
                int.TryParse((string)v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? setter(s, parsed) : throw new FormatException()));
        void Flag(string key, bool value, Func<StudioPreset, bool, StudioPreset> setter, string tab = "Main") =>
            Add(new(key, tab, value, (s, v) => setter(s, (bool)v)));
        void Choice<T>(string key, T value, Func<StudioPreset, T, StudioPreset> setter, string tab = "Main") where T : struct, Enum =>
            Add(new(key, tab, value.ToString(), (s, v) => setter(s, Enum.Parse<T>((string)v)), Enum.GetNames<T>()));
        void Text(string key, string value, Action<string> setter, string tab, string help) =>
            Add(new(key, tab, value, (s, v) => { setter((string)v); return s; }, Help: help));
    }

    private bool TryRead(out StudioPreset value, bool report = true)
    {
        value = baseline with { Name = string.IsNullOrWhiteSpace(PresetName) ? baseline.Name : PresetName.Trim() };
        string key = "Preset";
        try
        {
            foreach (StudioField field in fields)
            {
                key = field.Key;
                value = field.Assign(value, field.Value);
            }
            key = "Settings";
            value.Validate();
            if (!value.UsePage && Tool is not (StudioTool.CadTools or StudioTool.SmartDivide) &&
                2 * value.EdgePadding >= Math.Min(value.Width, value.Height))
            {
                key = "Padding";
                throw new ArgumentException();
            }
            return true;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        {
            if (report)
                Status = string.Format(T("Invalid"), T(key));
            return false;
        }
    }

    public void Dispose()
    {
        disposed = true;
        preview.Dispose();
    }
}

internal sealed class StudioField(string Key, string Tab, object value, Func<StudioPreset, object, StudioPreset> assign,
    IReadOnlyList<string>? Choices = null, string? Help = null) : Observable
{
    private object current = value;
    public string Key { get; } = Key;
    public string Tab { get; } = Tab;
    public IReadOnlyList<string>? Choices { get; } = Choices;
    public string? Help { get; } = Help;
    public Func<StudioPreset, object, StudioPreset> Assign { get; } = assign;
    public object Value { get => current; set { if (value is not null && Set(ref current, value)) Edited?.Invoke(); } }
    public event Action? Edited;
}

internal abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed(string? property) => PropertyChanged?.Invoke(this, new(property));
    protected void ChangedAll() => Changed(null);
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed(name);
        return true;
    }
}

internal sealed class Relay(Action execute, Func<bool>? enabled = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => enabled?.Invoke() ?? true;
    public void Execute(object? parameter) => execute();
    public void Update() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
