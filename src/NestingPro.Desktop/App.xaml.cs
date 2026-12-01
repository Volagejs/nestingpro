using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using NestingPro.Core;
using NestingPro.CorelBridge;
using NestingPro.Presentation;

namespace NestingPro.Desktop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs args)
    {
        base.OnStartup(args);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            if (args.Args is ["--smoke", var report])
            {
                await Smoke(report);
                Shutdown(0);
                return;
            }
            if (args.Args is ["--corel-smoke", var nativeReport])
            {
                await CorelStudioFixture.Run(nativeReport);
                Shutdown(0);
                return;
            }

            string defaultPresets = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NestingPro");
            string presetDirectory = Registry.GetValue(@"HKEY_CURRENT_USER\Software\NestingPro\Installer", "PresetDirectory", null)
                is string installed && Path.IsPathFullyQualified(installed) ? installed : defaultPresets;
            var store = new PresetStore(presetDirectory);
            WorkspaceSettings preferences;
            try { preferences = store.LoadSettings(); }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                preferences = new WorkspaceSettings();
            }

            bool document = args.Args.FirstOrDefault() == "--corel";
            string? option = args.Args.Skip(document ? 1 : 0).FirstOrDefault();
            StudioTool tool = option is not null && Enum.TryParse(option, true, out StudioTool parsed) && Enum.IsDefined(parsed)
                ? parsed : StudioTool.TrueShape;
            int contextIndex = Array.IndexOf(args.Args, "--context");
            string? context = contextIndex >= 0 ? args.Args.ElementAtOrDefault(contextIndex + 1)
                ?? throw new ArgumentException("Missing CorelDRAW selection context.") : null;
            var model = new StudioViewModel(document ? new StudioBackend(tool, context) : new StudioBackend(), store, preferences, tool);
            var window = new StudioWindow(model, preferences, store);
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();
        }
        catch (Exception error)
        {
            if (args.Args is ["--smoke" or "--corel-smoke", var report])
                File.WriteAllText(report + ".error.txt", error.ToString());
            else
                MessageBox.Show(error.Message, "Nesting Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static async Task Smoke(string output)
    {
        string path = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var store = new PresetStore(Path.Combine(Path.GetDirectoryName(path)!, "smoke-presets"));
        string packagedPreset = Path.Combine(AppContext.BaseDirectory, "docs", "samples", "150x300-krom.json");
        if (File.Exists(packagedPreset) && store.Import(packagedPreset) != StudioPreset.Default)
            throw new InvalidOperationException("The shipped sample preset did not match the reference settings.");
        var preferences = new WorkspaceSettings(StudioLanguage.Turkish, StudioTheme.Dark);
        using var model = new StudioViewModel(new StudioBackend(), store, preferences, StudioTool.TrueShape);
        var window = new StudioWindow(model, preferences, null);
        try
        {
            await model.Refresh(false);
            if (model.Frame is not { Placed: > 0, SheetCount: > 0 } || model.ApplyCommand.CanExecute(null))
                throw new InvalidOperationException($"Sample plan or read-only policy failed: {model.Status}");
            var canvas = window.Workspace;
            var root = (FrameworkElement)window.Content;
            Layout(root, 1260, 760);
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.DataBind);
            if (AutomationProperties.GetName(canvas) != "Çalışma alanı" || !canvas.Focusable)
                throw new InvalidOperationException("Turkish viewport accessibility failed.");
            if (window.FindName("ApplyButton") is not Button { IsEnabled: false })
                throw new InvalidOperationException("The sample apply button must be disabled.");
            PreviewScreenshot(root, path + ".tr.dark.png", 96);
            model.Language = StudioLanguage.English;
            model.Theme = StudioTheme.Light;
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.DataBind);
            Layout(root, 900, 650);
            if (AutomationProperties.GetName(canvas) != "Workspace" ||
                UIElementAutomationPeer.CreatePeerForElement(canvas)?.GetClassName() != "VectorViewport")
                throw new InvalidOperationException("English viewport automation peer failed.");
            if (System.Windows.Input.KeyboardNavigation.GetTabNavigation(window) != System.Windows.Input.KeyboardNavigationMode.Cycle ||
                !window.InputBindings.OfType<System.Windows.Input.KeyBinding>().Any(binding =>
                    binding.Key == System.Windows.Input.Key.Enter && binding.Modifiers == System.Windows.Input.ModifierKeys.Control) ||
                window.FindName("LiveStatus") is not TextBlock status || AutomationProperties.GetLiveSetting(status) != AutomationLiveSetting.Polite)
                throw new InvalidOperationException("Keyboard navigation or live status accessibility failed.");
            var width = Find<TextBox>(root, "Width");
            if (width is null || AutomationProperties.GetName(width) != "Sheet width (mm)" ||
                AutomationProperties.GetLabeledBy(width) is not Label)
                throw new InvalidOperationException("Numeric input labeling failed.");
            PreviewScreenshot(root, path + ".en.light.150dpi.png", 144);
            model.Live = false;
            await VerifyManual(model);
            var inspector = (TabControl)window.FindName("Inspector");
            inspector.SelectedItem = window.FindName("ManualTab");
            Layout(root, 1100, 730);
            if (Find<TextBox>(root, "PositionX") is not { IsEnabled: true } positionX ||
                AutomationProperties.GetLabeledBy(positionX) is not Label ||
                Find<ComboBox>(root, "ManualPart") is not { Items.Count: > 0, SelectedItem: not null })
                throw new InvalidOperationException("Manual accessibility and data bindings failed.");
            PreviewScreenshot(root, path + ".manual.png", 96);
            inspector.SelectedItem = window.FindName("StockTab");
            Layout(root, 1100, 730);
            if (!model.StockRows.Any(row => row.Metrics.Any(metric => metric.StartsWith("Net part area", StringComparison.Ordinal))))
                throw new InvalidOperationException("Stock tab did not bind measured areas.");
            PreviewScreenshot(root, path + ".stock.png", 96);
            model.Tool = StudioTool.SmartDivide;
            await model.Refresh(true);
            if (model.Frame is not { HoleCount: > 0, Placed: > 0 })
                throw new InvalidOperationException($"Smart Divide sample failed: {model.Status}");
            model.Tool = StudioTool.CadTools;
            if (model.Fields.First(field => field.Key == "SizeType") is { } size)
                size.Value = "Radius";
            await model.Refresh(true);
            if (model.Frame is not { Placed: > 0 })
                throw new InvalidOperationException($"CAD sample failed: {model.Status}");
            model.Tool = StudioTool.Multiply;
            model.Fields.First(field => field.Key == "Copies").Value = "2";
            model.Fields.First(field => field.Key == "Search").Value = "Off";
            model.Fields.First(field => field.Key == "PrepareCorners").Value = true;
            model.Fields.First(field => field.Key == "CadMethod").Value = "Chamfer";
            model.Fields.First(field => field.Key == "KerfWidthMm").Value = "0.4";
            await model.Refresh(true);
            if (model.Frame is not { Placed: 2, Stock.Length: > 0 })
                throw new InvalidOperationException($"Prepared Multiply sample failed: {model.Status} " +
                    $"({model.Frame?.Placed}/{model.Frame?.Unplaced}) {string.Join(" | ", model.Details)}");
            model.Fields.First(field => field.Key == "Grid").Value = true;
            model.Fields.First(field => field.Key == "Rows").Value = "1";
            model.Fields.First(field => field.Key == "Columns").Value = "1";
            model.Fields.First(field => field.Key == "Sheets").Value = "2";
            model.Fields.First(field => field.Key == "KerfWidthMm").Value = "0";
            await model.Refresh(true);
            if (model.Frame is not { SheetCount: 2, Editing: CorelLayoutDraft multi })
                throw new InvalidOperationException($"The two-sheet sample failed: {model.Status}");
            var first = multi.Sheets.First().Sheet.Id;
            var second = multi.Sheets.Last().Sheet.Id;
            Guid moving = multi.Positions.Single(position => position.SheetId == first).PartId;
            if (!await model.EditLayout(draft => draft.Move(moving, second, new(800, 1000), 0)) ||
                model.Frame is not { SheetCount: 1 } final || final.Pages.Single().Label != "2" ||
                final.Stock.Single().Number != 2 || model.ManualSheets.Last().Label != "Sheet 2")
                throw new InvalidOperationException($"The manual move between sheets lost its stock identity: {model.Status}");
            model.Language = StudioLanguage.Turkish;
            if (model.ManualSheets.Last().Label != "Levha 2")
                throw new InvalidOperationException("The destination sheet label failed to localize after editing.");
            File.WriteAllText(path, "WPF preview, TR/EN, accessibility, Smart Divide, CAD, prepared Multiply, manual coordinates, cross-sheet edits, placement rejection, lock, Undo/Redo and live stock passed.");
        }
        finally { window.Close(); }

        static async Task VerifyManual(StudioViewModel model)
        {
            var editor = (CorelLayoutDraft)model.Frame!.Editing!;
            var item = editor.Positions.First(position => editor.Label(position.PartId) == "#2");
            model.ManualPart = item.PartId;
            var initialFrame = model.Frame;
            var initialStock = initialFrame.Stock.Single();
            if (await model.EditLayout(draft => draft.Move(item.PartId, item.SheetId, new(-100, -100), 0)) ||
                !ReferenceEquals(model.Frame, initialFrame))
                throw new InvalidOperationException("An invalid move replaced the verified preview.");
            model.ManualX = "1100";
            model.ManualY = "2600";
            model.ManualAngle = "90";
            await Execute(model.PlaceCommand);
            var movedFrame = model.Frame!;
            var edited = (CorelLayoutDraft)movedFrame.Editing!;
            var updated = edited.Positions.Single(position => position.PartId == item.PartId);
            if (updated.Transform.RotationDegrees != 90 || edited.PositionAt(item.PartId, updated.Transform) != new PointMm(1100, 2600) ||
                movedFrame.Stock.Single().EnvelopeAreaMm2 <= initialStock.EnvelopeAreaMm2 ||
                editor.Positions.Single(position => position.PartId == item.PartId) != item)
                throw new InvalidOperationException($"The manual move did not update coordinates and stock: {model.Status}");
            await Execute(model.LockCommand);
            if (!model.PartLocked || model.PlaceCommand.CanExecute(null))
                throw new InvalidOperationException("Lock must disable edits to the selected position.");
            await Execute(model.UndoPositionCommand);
            if (model.PartLocked || !model.RedoPositionCommand.CanExecute(null))
                throw new InvalidOperationException("Undo must restore an unlocked position.");
            await Execute(model.RedoPositionCommand);
            if (!model.PartLocked)
                throw new InvalidOperationException("Redo must restore the lock.");
            model.Fields.First(field => field.Key == "Gap").Value = "5";
            if (model.CanEditLayout || model.PlaceCommand.CanExecute(null))
                throw new InvalidOperationException("Changed settings must invalidate the manual preview.");
            await model.Refresh(false);

            async Task Execute(Relay command)
            {
                if (!command.CanExecute(null))
                    throw new InvalidOperationException($"The manual command was disabled: {model.Status}");
                command.Execute(null);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                while (model.Busy)
                    await Task.Delay(10, timeout.Token);
            }
        }

        static void Layout(FrameworkElement root, double width, double height)
        {
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
        }

        static T? Find<T>(DependencyObject root, string automationId) where T : FrameworkElement
        {
            if (root is T match && AutomationProperties.GetAutomationId(match) == automationId)
                return match;
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
                if (Find<T>(VisualTreeHelper.GetChild(root, index), automationId) is T child)
                    return child;
            return null;
        }

        static void PreviewScreenshot(FrameworkElement root, string target, double dpi)
        {
            int width = (int)Math.Ceiling(root.ActualWidth * dpi / 96), height = (int)Math.Ceiling(root.ActualHeight * dpi / 96);
            var image = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
            image.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(target);
            encoder.Save(file);
        }
    }
}
