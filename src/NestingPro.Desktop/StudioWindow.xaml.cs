using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using NestingPro.Presentation;

namespace NestingPro.Desktop;

internal partial class StudioWindow : Window
{
    private readonly StudioViewModel model;
    private readonly PresetStore? store;
    private bool updatingSelectors;

    public StudioWindow(StudioViewModel model, WorkspaceSettings settings, PresetStore? store)
    {
        this.model = model;
        this.store = store;
        InitializeComponent();
        Width = Math.Clamp(settings.Width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
        Height = Math.Clamp(settings.Height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
        DataContext = model;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        InputBindings.Add(new KeyBinding(model.CalculateCommand, Key.Enter, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new Relay(Close), Key.Escape, ModifierKeys.None));
        model.FormChanged += DrawForm;
        model.PropertyChanged += ModelChanged;
        model.ApplyRequested += ConfirmApply;
        SystemParameters.StaticPropertyChanged += SystemChanged;
        Viewport.Selected += label =>
        {
            model.Selection = model.Objects.FirstOrDefault(item => item.Label == label);
        };
        Viewport.PartSelected += part => model.ManualPart = part;
        Viewport.PartMoved += async (part, dx, dy) => await model.MoveOnCanvas(part, dx, dy);
        SetTheme();
        Localize();
        DrawForm();
        Loaded += async (_, _) => await model.Refresh(false);
    }

    internal VectorViewport Workspace => Viewport;

    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(model.Theme))
        {
            SetTheme();
            ThemeBox.SelectedValue = model.Theme.ToString();
        }
        if (args.PropertyName is nameof(model.Language) or nameof(model.Tool))
            Localize();
        if (args.PropertyName == nameof(model.Status) && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            Dispatcher.InvokeAsync(() => UIElementAutomationPeer.CreatePeerForElement(LiveStatus)?
                .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void DrawForm()
    {
        foreach (Panel panel in new[] { MainFields, LayoutFields, AdvancedFields })
            panel.Children.Clear();
        foreach (StudioField field in model.Fields)
        {
            Panel panel = field.Tab switch { "Layout" => LayoutFields, "Advanced" => AdvancedFields, _ => MainFields };
            if (CompactNesting && field.Key is "Inside" or "Search" or "Count" or "Seconds" or "Tolerance" or "Rotate")
                panel = MainFields;
            string text = model.T(field.Key);
            var binding = new Binding(nameof(StudioField.Value)) { Source = field, Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged };
            if (field.Value is bool)
            {
                var check = new CheckBox { Content = text, Margin = new(0, 0, 0, 11) };
                check.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, binding);
                AutomationProperties.SetName(check, text);
                AutomationProperties.SetAutomationId(check, field.Key);
                panel.Children.Add(check);
                continue;
            }
            Control input;
            if (field.Choices is { } choices)
            {
                var combo = new ComboBox
                {
                    ItemsSource = choices.Select(key => new Choice(key, model.T(key))).ToArray(),
                    DisplayMemberPath = nameof(Choice.Label),
                    SelectedValuePath = nameof(Choice.Key)
                };
                combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty, binding);
                input = combo;
            }
            else
            {
                var box = new TextBox();
                box.SetBinding(TextBox.TextProperty, binding);
                input = box;
            }
            input.Margin = new Thickness(0, 4, 0, field.Help is null ? 10 : 3);
            var label = new Label { Content = text, Target = input };
            AutomationProperties.SetLabeledBy(input, label);
            AutomationProperties.SetName(input, text);
            AutomationProperties.SetAutomationId(input, field.Key);
            if (CompactNesting)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                label.VerticalAlignment = VerticalAlignment.Center;
                input.Width = field.Choices is null ? 92 : 145;
                input.Margin = new Thickness(4, 0, 0, 0);
                DockPanel.SetDock(input, Dock.Right);
                row.Children.Add(input);
                row.Children.Add(label);
                panel.Children.Add(row);
            }
            else
            {
                panel.Children.Add(label);
                panel.Children.Add(input);
            }
            if (field.Help is string help)
            {
                string message = model.T(help);
                input.ToolTip = message;
                AutomationProperties.SetHelpText(input, message);
                panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap,
                    FontSize = 11, Margin = new Thickness(0, 0, 0, 9) });
            }
        }

        MainFields.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) });
        ((TextBlock)MainFields.Children[^1]).SetBinding(TextBlock.TextProperty, new Binding(nameof(model.SheetInfo)));
        LayoutTab.Visibility = LayoutFields.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ManualTab.Visibility = StockTab.Visibility = model.LayoutTool ? Visibility.Visible : Visibility.Collapsed;
        bool simple = CompactNesting && MoreSettings.IsChecked != true;
        BrandRow.Height = new GridLength(simple ? 0 : 58);
        ToolsRow.Height = new GridLength(simple ? 0 : 44);
        MoreSettings.Visibility = OkButton.Visibility = CompactNesting ? Visibility.Visible : Visibility.Collapsed;
        MoreSettings.ToolTip = model.T("Advanced");
        AutomationProperties.SetName(MoreSettings, model.T("Advanced"));
        ApplyButton.Visibility = simple ? Visibility.Collapsed : Visibility.Visible;
        CalculateButton.Content = model.T(CompactNesting && model.Tool == StudioTool.TrueShape ? "OptimizeLayout" : "Calculate");
        OkButton.IsDefault = simple;
        OkButton.Content = model.Language == StudioLanguage.Turkish ? "Tamam" : "OK";
        DismissButton.Content = model.T(CompactNesting ? "Cancel" : "Close");
        Title = CompactNesting ? "Nesting Pro — Nesting" : "Nesting Pro";
        PresetActions.Visibility = AdvancedTab.Visibility = ObjectsTab.Visibility = ResetButton.Visibility =
            simple ? Visibility.Collapsed : Visibility.Visible;
        if (simple) ManualTab.Visibility = StockTab.Visibility = Visibility.Collapsed;
        if (Inspector.SelectedItem is TabItem { Visibility: Visibility.Collapsed })
            Inspector.SelectedItem = MainTab;
    }

    private void Localize()
    {
        if (updatingSelectors)
            return;
        updatingSelectors = true;
        try
        {
            Language = XmlLanguage.GetLanguage(model.Language == StudioLanguage.Turkish ? "tr-TR" : "en-US");
            Tools.Children.Clear();
            foreach (StudioTool option in Enum.GetValues<StudioTool>())
            {
                var button = new Button { Content = model.T(option.ToString()), Margin = new(0, 0, 5, 0),
                    Padding = new(10, 3, 10, 3), Tag = option };
                if (model.Tool == option)
                    button.Style = (Style)FindResource("Primary");
                AutomationProperties.SetItemStatus(button, model.Tool == option ? model.T("Ready") : "");
                button.Click += (_, _) =>
                {
                    model.Tool = option;
                    Inspector.SelectedItem = MainTab;
                    Viewport.Fit();
                };
                Tools.Children.Add(button);
            }
            LanguageBox.ItemsSource = new[] { new Choice("Turkish", "Türkçe"), new Choice("English", "English") };
            ThemeBox.ItemsSource = Enum.GetNames<StudioTheme>().Select(key => new Choice(key, model.T(key))).ToArray();
            foreach (var (combo, key) in new[] { (LanguageBox, model.Language.ToString()), (ThemeBox, model.Theme.ToString()) })
            {
                combo.DisplayMemberPath = nameof(Choice.Label);
                combo.SelectedValuePath = nameof(Choice.Key);
                combo.SelectedValue = key;
            }
            ApplyButton.ToolTip = model.IsDocument ? model.T("Confirm") : model.T("DocumentOnly");
            ToolTipService.SetShowOnDisabled(ApplyButton, true);
        }
        finally { updatingSelectors = false; }
    }

    private void SetTheme()
    {
        bool dark = model.Theme == StudioTheme.Dark;
        bool forced = SystemParameters.HighContrast;
        Set("WindowBrush", "#EEF2F7", "#10171F", SystemColors.WindowBrush);
        Set("PanelBrush", "#FCFDFF", "#18222D", SystemColors.WindowBrush);
        Set("LineBrush", "#B7C5D4", "#3C4D61", SystemColors.WindowTextBrush);
        Set("TextBrush", "#172D42", "#EBF2F9", SystemColors.WindowTextBrush);
        Set("MutedBrush", "#38536D", "#ADBED0", SystemColors.WindowTextBrush);
        Set("InputBrush", "#FFFFFF", "#222F3D", SystemColors.ControlBrush);
        Set("CanvasBrush", "#F2F6FA", "#111B26", SystemColors.WindowBrush);
        Set("GridBrush", "#D8E3EF", "#25364A", SystemColors.GrayTextBrush);
        Set("MaterialBrush", "#FFFFFF", "#1D2C3B", SystemColors.WindowBrush);
        Set("AccentBrush", "#007570", "#64D1BE", SystemColors.HighlightBrush);
        Set("ActionBrush", "#006769", "#60CCBB", SystemColors.HighlightBrush);
        Set("ActionTextBrush", "#FFFFFF", "#092726", SystemColors.HighlightTextBrush);
        Set("SelectedBrush", "#075BC2", "#80B6FF", SystemColors.HighlightBrush);
        Set("SelectionFill", "#DAE9FF", "#254B77", SystemColors.WindowBrush);
        Set("SheetBrush", "#9E474F", "#E78D94", SystemColors.WindowTextBrush);
        Set("ContainerBrush", "#1E2630", "#DFE7F0", SystemColors.WindowTextBrush);
        Set("WarningFill", "#FCE0E0", "#633542", SystemColors.WindowBrush);
        Set("SelectorBrush", "#DFEBF5", "#DFEBF5", SystemColors.ControlBrush);
        Set("SelectorTextBrush", "#183047", "#183047", SystemColors.ControlTextBrush);
        string[] lines = ["#426B7F", "#58714D", "#4D6197", "#926336", "#88517E", "#426F6A"];
        string[] lightFills = ["#B7D4DF", "#CAD9BF", "#C4D3EA", "#EBD5B7", "#E4C6DE", "#B9DBD1"];
        string[] darkFills = ["#385C70", "#456346", "#3B5280", "#70512F", "#674361", "#325E58"];
        string[] darkLines = ["#A1C6DA", "#B4D5A7", "#A8BFF0", "#E8BA88", "#E1AFD6", "#9CD5C6"];
        for (int i = 0; i < lines.Length; i++)
        {
            Set($"PartLine{i}", lines[i], darkLines[i], SystemColors.WindowTextBrush);
            Set($"PartFill{i}", lightFills[i], darkFills[i], SystemColors.WindowBrush);
        }
        Viewport?.InvalidateVisual();

        void Set(string key, string light, string night, Brush highContrast)
        {
            if (forced) { Resources[key] = highContrast; return; }
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
            brush.Freeze();
            Resources[key] = brush;
        }
    }

    private void SystemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
            Dispatcher.Invoke(SetTheme);
    }
    private void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updatingSelectors && LanguageBox.SelectedValue is string key)
            model.Language = Enum.Parse<StudioLanguage>(key);
    }
    private void ThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updatingSelectors && ThemeBox.SelectedValue is string key)
            model.Theme = Enum.Parse<StudioTheme>(key);
    }

    private bool CompactNesting => model.IsDocument && model.Tool is StudioTool.TrueShape or StudioTool.Rectangle;

    private void ToggleSettings(object sender, RoutedEventArgs e) => DrawForm();

    private void AcceptAndClose(object sender, RoutedEventArgs e)
    {
        if (model.Frame?.Partial == true && MessageBox.Show(this, model.T("Partial"), Title,
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            return;
        if (model.Apply(model.Frame?.Partial == true)) Close();
    }

    private void ConfirmApply()
    {
        if (CompactNesting && model.Frame?.Partial == false)
        {
            model.Apply(false);
            return;
        }
        if (MessageBox.Show(this, model.T(model.Frame?.Partial == true ? "Partial" : "Confirm"), Title,
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK)
            model.Apply(model.Frame?.Partial == true);
    }
    private void ZoomIn(object sender, RoutedEventArgs e) => Viewport.Zoom(1.2);
    private void ZoomOut(object sender, RoutedEventArgs e) => Viewport.Zoom(1 / 1.2);
    private void Fit(object sender, RoutedEventArgs e) => Viewport.Fit();
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void ImportPreset(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json", Title = model.T("Import") };
        if (dialog.ShowDialog(this) == true)
            model.Import(dialog.FileName);
    }

    private void ExportPreset(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", Title = model.T("Export"),
            DefaultExt = ".json", FileName = "nesting-preset.json", OverwritePrompt = false };
        if (dialog.ShowDialog(this) == true)
            model.Export(dialog.FileName);
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemParameters.StaticPropertyChanged -= SystemChanged;
        model.Dispose();
        if (store is not null)
        {
            try { store.SaveSettings(new(model.Language, model.Theme, RestoreBounds.Width, RestoreBounds.Height, model.LastPreset)); }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(model.T("Error") + " · " + error.Message, Title);
            }
        }
        base.OnClosed(e);
    }

    private sealed record Choice(string Key, string Label);
}
