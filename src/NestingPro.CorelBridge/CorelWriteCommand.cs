using System.Globalization;
using System.Runtime.InteropServices;
using NestingPro.Geometry.Nesting;

namespace NestingPro.CorelBridge;

internal static class CorelWriteCommand
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is not ("true" or "rectangle" or "multiply" or "validate" or "cad"))
            throw new ArgumentException("Expected true, rectangle, multiply, validate or cad.");
        string tool = args[0];
        string? context = null, operation = null, svg = null;
        bool activate = false, apply = false, interactive = false;
        double? size = null;
        var containers = new HashSet<uint>();
        var layout = new WriteLayoutOptions(Mode: tool == "rectangle" ? NestingMode.Rectangle : NestingMode.TrueShape);
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--context": context = Next(); break;
                case "--activate": activate = true; break;
                case "--apply": apply = true; break;
                case "--interactive": interactive = true; break;
                case "--operation": operation = Next(); break;
                case "--size": size = Number(Next()); break;
                case "--svg": svg = Next(); break;
                case "--width": layout = layout with { Width = Number(Next()) }; break;
                case "--height": layout = layout with { Height = Number(Next()) }; break;
                case "--gap": layout = layout with { Gap = Number(Next()) }; break;
                case "--padding": layout = layout with { Padding = Number(Next()) }; break;
                case "--sheets": layout = layout with { Sheets = int.Parse(Next(), CultureInfo.InvariantCulture) }; break;
                case "--copies": layout = layout with { Copies = int.Parse(Next(), CultureInfo.InvariantCulture) }; break;
                case "--max": layout = layout with { MaximumCopies = true }; break;
                case "--rectangle": layout = layout with { Mode = NestingMode.Rectangle }; break;
                case "--rotate": layout = layout with { Rotate = true }; break;
                case "--container": containers.Add(uint.Parse(Next(), CultureInfo.InvariantCulture)); break;
                default: throw new ArgumentException($"Unknown option: {args[i]}.");
            }
            string Next() => ++i < args.Length ? args[i] : throw new ArgumentException("Missing option value.");
        }

        if (tool == "validate" && interactive)
        {
            try
            {
                var selection = new CorelWriteSession(CorelDraw2026.Connect(activate && context is null), context);
                Validate(selection, showDialog: true);
                return 0;
            }
            catch (Exception error) when (error is COMException or InvalidOperationException or ArgumentException)
            {
                ShowValidationDialog(error.Message, warning: true);
                return 1;
            }
        }

        var session = new CorelWriteSession(CorelDraw2026.Connect(activate && context is null), context);
        if (tool == "validate")
        {
            Validate(session, showDialog: false);
            return 0;
        }

        if (interactive && tool == "multiply" && layout.Copies is null && !layout.MaximumCopies)
        {
            Console.Write("Copies per source / Kaynak basina kopya (number or max, Enter cancels): ");
            string? value = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(value))
                return 0;
            layout = string.Equals(value, "max", StringComparison.OrdinalIgnoreCase)
                ? layout with { MaximumCopies = true } : layout with { Copies = int.Parse(value, CultureInfo.InvariantCulture) };
        }
        if (interactive && tool == "cad")
        {
            if (operation is null)
            {
                Console.Write("CAD tool (dogbone-inner, dogbone-outer, extend, tbone, fillet, inverted-fillet, chamfer, kerf, lead): ");
                operation = Console.ReadLine()?.Trim();
                if (string.IsNullOrWhiteSpace(operation))
                    return 0;
            }
            if (size is null)
            {
                Console.Write("Measure in mm / Olcu (Enter cancels): ");
                string? value = Console.ReadLine();
                if (string.IsNullOrWhiteSpace(value))
                    return 0;
                size = Number(value);
            }
        }
        if (layout.Copies.HasValue && layout.MaximumCopies)
            throw new ArgumentException("Choose either an explicit copy count or --max.");
        CorelWritePlan plan = tool == "cad"
            ? CorelWritePlanner.Cad(session, operation ?? throw new ArgumentException("Specify --operation."),
                size ?? throw new ArgumentException("Specify --size in millimetres."))
            : CorelWritePlanner.Layout(session, layout with
                { Containers = containers, Copies = tool == "multiply" && !layout.MaximumCopies ? layout.Copies ?? 1 : layout.Copies });
        foreach (string message in plan.Messages)
            Console.WriteLine(message);
        Console.WriteLine($"Verified output vectors / Vektor: {plan.Pages.Sum(page => page.Objects.Sum(item => item.Curves.Length))}.");
        if (plan.Pages.Any(page => !page.Objects.IsEmpty))
        {
            if (interactive && svg is null)
                svg = Path.Combine(Path.GetTempPath(), $"nestingpro-{Guid.NewGuid():N}.svg");
            if (svg is not null)
            {
                VectorPreview.Save(plan, svg);
                Console.WriteLine($"Preview / Onizleme: {Path.GetFullPath(svg)}");
            }
        }
        if (!apply && !interactive || plan.Pages.All(page => page.Objects.IsEmpty))
            return 0;

        string phrase = plan.Partial ? "APPLY PARTIAL" : "APPLY";
        Console.WriteLine($"Type {phrase} to write this preview. Enter cancels. / Onay icin {phrase} yazin.");
        if (!string.Equals(Console.ReadLine()?.Trim(), phrase, StringComparison.Ordinal))
            return 0;
        Console.WriteLine($"Wrote {session.Apply(plan, plan.Partial)} native vectors. Use Ctrl+Z to undo.");
        return 0;
    }

    private static void Validate(CorelWriteSession session, bool showDialog)
    {
        if (session.Sources.IsEmpty)
            throw new InvalidOperationException("Select at least one closed shape.");
        int outerContours = 0, holes = 0;
        foreach (WriteSource source in session.Sources)
        {
            var geometry = CorelWriteSession.Geometry(source, 0.001);
            outerContours += geometry.OuterContours.Length;
            holes += geometry.InnerContours.Length;
            Console.WriteLine($"Shape {source.Id}: {geometry.OuterContours.Length} outer / {geometry.InnerContours.Length} hole(s).");
        }
        if (showDialog)
            ShowValidationDialog($"Shapes: {session.Sources.Length}\nOuter contours: {outerContours}\nHoles: {holes}", warning: false);
    }

    private static void ShowValidationDialog(string message, bool warning) =>
        MessageBoxW(IntPtr.Zero, message, "Nesting Pro — Geometry Validation", 0x00010000u | (warning ? 0x30u : 0x40u));

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

    private static double Number(string value)
    {
        if ((!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) &&
             !double.TryParse(value, NumberStyles.Float, CultureInfo.GetCultureInfo("tr-TR"), out result)) ||
            !double.IsFinite(result))
            throw new ArgumentException($"Invalid number: {value}.");
        return result;
    }
}
