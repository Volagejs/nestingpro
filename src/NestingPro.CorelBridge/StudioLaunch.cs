using System.Diagnostics;

namespace NestingPro.CorelBridge;

internal static class StudioLaunch
{
    public static void Run(string[] args)
    {
        if (args is not ["--studio", var tool, "--activate", "--context", var context] ||
            tool is not ("TrueShape" or "Rectangle" or "Multiply" or "SmartDivide" or "CadTools"))
            throw new ArgumentException("A CorelDRAW studio launch requires a supported tool and the selected document context.");

        string desktop = Path.Combine(AppContext.BaseDirectory, "NestingPro.Desktop.exe");
        if (!File.Exists(desktop))
            throw new FileNotFoundException("Install the Nesting Pro desktop application next to the CorelDRAW bridge.", desktop);
        var start = new ProcessStartInfo(desktop) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
        start.ArgumentList.Add("--corel");
        start.ArgumentList.Add(tool);
        start.ArgumentList.Add("--context");
        start.ArgumentList.Add(context);
        using var launched = Process.Start(start)
            ?? throw new InvalidOperationException("The Nesting Pro desktop application could not be started.");
    }
}
