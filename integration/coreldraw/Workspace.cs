using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

public sealed class NestingPro : UserControl
{
    private readonly object application;
    private readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap };

    public NestingPro() : this(null) { }

    public NestingPro(object host)
    {
        application = host;
        var panel = new StackPanel { Margin = new Thickness(12), MinWidth = 145 };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text = "Nesting Pro", FontSize = 20,
            FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });
        Add(panel, "Smart Divide", "smart-divide", "SmartDivide");
        Add(panel, "Kontura göre diz", "true-shape", "TrueShapeNesting");
        Add(panel, "Dikdörtgen diz", "rectangle", "RectangleNesting");
        Add(panel, "Çoğalt", "multiply", "Multiply");
        Add(panel, "CAD araçları", "cad-tools", "CadTools");
        Add(panel, "Geometriyi kontrol et", "validate", "GeometryValidation");
        panel.Children.Add(status);
    }

    private void Add(Panel panel, string label, string icon, string macro)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var path = Path.Combine(Path.GetDirectoryName(typeof(NestingPro).Assembly.Location),
            "integration", "coreldraw", "icons", icon + ".ico");
        if (File.Exists(path))
            row.Children.Add(new Image { Source = BitmapFrame.Create(new Uri(path)), Width = 20, Height = 20,
                Margin = new Thickness(0, 0, 9, 0) });
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = row, HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(9, 6, 6, 6), Margin = new Thickness(0, 0, 0, 5) };
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        button.Click += delegate { Run(macro); };
        panel.Children.Add(button);
    }

    private void Run(string macro)
    {
        try
        {
            dynamic app = application ?? Activator.CreateInstance(Type.GetTypeFromProgID("CorelDRAW.Application.27", true));
            uint pid;
            GetWindowThreadProcessId(new IntPtr((int)app.AppWindow.Handle), out pid);
            if (pid != Process.GetCurrentProcess().Id)
                throw new InvalidOperationException("Bu CorelDRAW penceresine bağlanılamadı.");
            if (app.Documents.Count == 0 || app.ActiveDocument.SelectionRange.Count == 0)
            {
                status.Text = "Çizimde işlenecek nesneleri seçin.";
                return;
            }
            status.Text = "";
            app.GMSManager.RunMacro("NestingStudio26", "NestingProCommands." + macro);
        }
        catch (Exception error) { status.Text = error.GetBaseException().Message; }
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
