using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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

            var store = new PresetStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NestingPro"));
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
            if (args.Args is ["--smoke", var report])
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
            await model.Refresh(true);
            if (model.Frame is not { Placed: 2 })
                throw new InvalidOperationException($"Multiply sample failed: {model.Status}");
            File.WriteAllText(path, "WPF vector preview, TR/EN switching, light/dark, labels, read-only sample, Smart Divide, CAD and Multiply passed.");
        }
        finally { window.Close(); }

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
