using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace NestingPro.CorelBridge;

internal static class CorelToolbar
{
    // CorelDRAW 2026 UICategories.cdrCmdCategoryMacros and cuiBarTop.
    private const string MacroCategory = "2cc24a3e-fe24-4708-9a74-9c75406eebcd";
    private const int DockTop = 1;
    private static readonly (string Command, string Caption)[] Buttons =
    [
        ("TrueShapeNesting", "True Shape Nesting"),
        ("RectangleNesting", "Rectangle Nesting"),
        ("Multiply", "Multiply"),
        ("SmartDivide", "Smart Divide"),
        ("CadTools", "CAD Tools"),
        ("QuickExtendNodes", "Quick Extend Nodes"),
        ("GeometryValidation", "Geometry Validation"),
        ("Settings", "Settings")
    ];

    public static void Show(string? gms)
    {
        dynamic app = CorelDraw2026.Connect(allowActivation: true);
        dynamic bars = app.FrameWork.CommandBars;
        const string title = "Nesting Pro";
        string[] macros = ResolveCommands(app, gms);
        for (int index = 1; index <= (int)bars.Count; index++)
        {
            dynamic bar = bars[index];
            if (!string.Equals((string)bar.Name, title, StringComparison.OrdinalIgnoreCase))
                continue;

            if ((int)bar.Controls.Count != Buttons.Length || Enumerable.Range(1, Buttons.Length).Any(button =>
                !string.Equals((string)bar.Controls[button].Caption, Buttons[button - 1].Caption, StringComparison.Ordinal)))
                throw new InvalidOperationException("A different Nesting Pro toolbar already exists. Rename it in CorelDRAW Customization before creating this toolbar.");
            bar.Visible = true;
            return;
        }

        Create(bars, title, macros);
    }

    public static void RunFixture(string output)
    {
        string report = Path.GetFullPath(output);
        string finish = report + ".finish";
        if (File.Exists(report) || File.Exists(finish))
            throw new ArgumentException("Choose a new output file for the toolbar fixture.");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        dynamic app = CorelDraw2026.Connect(allowActivation: true);
        string[] macros = ResolveCommands(app, null);
        object? previous = (int)app.Documents.Count > 0 ? (object)app.ActiveDocument : null;
        dynamic drawing = app.CreateDocument();
        try
        {
            drawing.Unit = 3;
            dynamic curve = drawing.ActiveLayer.CreateRectangle2(40d, 60d, 70d, 45d);
            curve.ConvertToCurves();
            curve.CreateSelection();
            drawing.Dirty = false;
            string context = new CorelWriteSession((object)app).Context;
            string title = $"Nesting Pro QA {Guid.NewGuid():N}"[..21];
            dynamic bar = Create(app.FrameWork.CommandBars, title, macros);
            try
            {
                var buttons = new List<object>();
                for (int index = 1; index <= Buttons.Length; index++)
                {
                    dynamic button = bar.Controls[index];
                    buttons.Add(new { Command = macros[index - 1], Caption = (string)button.Caption });
                }
                File.WriteAllText(report, JsonSerializer.Serialize(new
                {
                    CorelDRAW = (string)app.Version, Document = (string)drawing.Name, Toolbar = title, Context = context, Buttons = buttons
                }));
                Console.WriteLine($"Click the eight CorelDRAW buttons, then create {finish} to close the fixture.");
                long started = Stopwatch.GetTimestamp();
                while (!File.Exists(finish))
                {
                    if (Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMinutes(20))
                        throw new InvalidOperationException("The CorelDRAW toolbar fixture timed out.");
                    Thread.Sleep(200);
                }
                drawing.Activate();
                if ((bool)drawing.Dirty || (int)drawing.Pages.Count != 1 || new CorelWriteSession((object)app).Context != context)
                    throw new InvalidOperationException("The toolbar check changed the source document or its selection.");
            }
            finally { bar.Delete(); }
        }
        finally
        {
            drawing.Dirty = false;
            drawing.Close();
            if (previous is not null)
                ((dynamic)previous).Activate();
        }
    }

    private static string[] ResolveCommands(dynamic app, string? file)
    {
        file ??= Registry.GetValue(@"HKEY_CURRENT_USER\Software\NestingPro\Installer", "CorelGmsPath2026", null) as string
            ?? throw new InvalidOperationException("Install the CorelDRAW integration or supply the loaded Nesting Pro GMS path.");
        file = Path.GetFullPath(file);
        if (!File.Exists(file))
            throw new FileNotFoundException("The Nesting Pro GMS file was not found.", file);
        if ((int)app.VersionMajor != 27 || (int)app.Documents.Count == 0)
            throw new InvalidOperationException("Open a document in CorelDRAW 2026 before showing the toolbar.");

        dynamic projects = app.GMSManager.Projects;
        var matches = Buttons.ToDictionary(button => $"NestingProCommands.{button.Command}", _ => (string?)null,
            StringComparer.OrdinalIgnoreCase);
        bool targetLoaded = false;
        for (int index = 1; index <= (int)projects.Count; index++)
        {
            dynamic project = projects[index];
            if (!string.Equals((string)project.FullFileName, file, StringComparison.OrdinalIgnoreCase))
                continue;
            targetLoaded = true;
            dynamic macros = project.Macros;
            for (int item = 1; item <= (int)macros.Count; item++)
            {
                string command = macros[item].Name;
                // Corel draws a button for a bare module name, but its click requires the owning VBA project.
                if (matches.ContainsKey(command))
                    matches[command] = $"{(string)project.Name}.{command}";
            }
            break;
        }
        if (!targetLoaded)
            throw new InvalidOperationException("Load the Nesting Pro GMS in the CorelDRAW Scripts docker and try again.");
        return Buttons.Select(button => matches[$"NestingProCommands.{button.Command}"] ??
            throw new InvalidOperationException($"The loaded GMS does not expose {button.Command} as a toolbar command.")).ToArray();
    }

    private static object Create(dynamic bars, string title, string[] macros)
    {
        dynamic bar = bars.Add(title, DockTop, false);
        try
        {
            bar.Visible = true;
            for (int index = 0; index < Buttons.Length; index++)
            {
                // CorelDRAW 27 can return an unrelated shared command when AddCustomButton
                // is called again for an existing macro. Reuse the original native GUID.
                const string registration = @"HKEY_CURRENT_USER\Software\NestingPro\Toolbar\27";
                string macro = macros[index];
                dynamic button;
                if (Registry.GetValue(registration, macro, null) is string id &&
                    Guid.TryParse(id, out _))
                {
                    button = bar.Controls.Add(id, 0, false);
                    if (!string.Equals((string)button.ID, id, StringComparison.OrdinalIgnoreCase) || (string)button.Caption != Buttons[index].Caption)
                    {
                        bar.Controls.Remove((int)bar.Controls.Count);
                        button = Register();
                    }
                }
                else
                    button = Register();

                object Register()
                {
                    dynamic created = bar.Controls.AddCustomButton(MacroCategory, macro.ToUpperInvariant(), 0, false);
                    string bound = (string)created.Caption;
                    if (!string.Equals(bound, macro, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(bound, macro[(macro.IndexOf('.') + 1)..], StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"CorelDRAW returned an unrelated command for {macro}.");

                    Registry.SetValue(registration, macro, (string)created.ID);
                    return (object)created;
                }
                button.Caption = Buttons[index].Caption;
                button.ToolTipText = Buttons[index].Caption;
            }
            if ((int)bar.Controls.Count != Buttons.Length)
                throw new InvalidOperationException("The CorelDRAW toolbar did not contain all eight buttons.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i <= Buttons.Length; i++)
            {
                dynamic control = bar.Controls[i];
                if (!ids.Add((string)control.ID) || (string)control.Caption != Buttons[i - 1].Caption)
                    throw new InvalidOperationException("CorelDRAW did not create eight distinct macro commands. Check the installed GMS and workspace bindings.");
            }
            return (object)bar;
        }
        catch
        {
            bar.Delete();
            throw;
        }
    }
}
