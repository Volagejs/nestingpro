using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using NestingPro.Core;

namespace NestingPro.CorelBridge;

internal static class SmartDivideCommand
{
    public static int Run(string[] arguments)
    {
        if (!arguments.Contains("--letters"))
            return RunCore(arguments);

        // The VBA launcher starts a bridge process for each toolbar or docker click.
        // Serialize quick writes before any process snapshots or changes the selection.
        using var command = new Mutex(false, @"Local\NestingPro.CorelDRAW.SmartDivide");
        bool acquired;
        try { acquired = command.WaitOne(0); }
        catch (AbandonedMutexException) { acquired = true; }
        if (!acquired)
        {
            Console.WriteLine("Smart Divide is already running.");
            return 0;
        }

        try { return RunCore(arguments); }
        finally { command.ReleaseMutex(); }
    }

    private static int RunCore(string[] arguments)
    {
        var mode = SmartDivideOperation.Physical;
        var characterGroups = new Dictionary<(uint Shape, int Subpath), int>();
        var repairs = new HashSet<(uint Outer, uint Hole)>();
        bool approve = false, quick = false, activate = false, convertText = false, acceptAppearance = false, interactive = false;
        string? svg = null, context = null;
        double tolerance = 0.01;

        for (int i = 0; i < arguments.Length; i++)
        {
            switch (arguments[i])
            {
                case "--activate": activate = true; break;
                case "--interactive": interactive = true; break;
                case "--context": context = Next(); break;
                case "--apply": approve = true; break;
                case "--letters": quick = true; convertText = true; mode = SmartDivideOperation.Letters; break;
                case "--quick": quick = true; break;
                case "--characters": mode = SmartDivideOperation.Characters; break;
                case "--repair": mode = SmartDivideOperation.Repair; break;
                case "--convert-text": convertText = true; break;
                case "--accept-appearance": acceptAppearance = true; break;
                case "--svg": svg = Next(); break;
                case "--tolerance": tolerance = ReadTolerance(Next()); break;
                case "--pair":
                    string[] pair = Next().Split(':');
                    if (pair.Length != 2)
                        throw new ArgumentException("Repair pair format: --pair outerShapeId:holeShapeId.");
                    repairs.Add((PositiveId(pair[0]), PositiveId(pair[1])));
                    break;
                case "--group":
                    string[] group = Next().Split(':');
                    if (group.Length != 3)
                        throw new ArgumentException("Character group format: --group shapeId:groupNumber:path,path.");
                    uint shape = PositiveId(group[0]);
                    int character = checked((int)PositiveId(group[1]));
                    foreach (string path in group[2].Split(','))
                        characterGroups.Add((shape, checked((int)PositiveId(path))), character);
                    break;
                default: throw new ArgumentException($"Unknown Smart Divide argument: {arguments[i]}.");
            }

            string Next()
            {
                if (++i == arguments.Length)
                    throw new ArgumentException("Missing Smart Divide argument value.");
                return arguments[i];
            }
        }

        if (quick && (approve || mode != SmartDivideOperation.Letters && (mode != SmartDivideOperation.Physical || convertText)) ||
            repairs.Count > 0 && mode != SmartDivideOperation.Repair ||
            characterGroups.Count > 0 && mode != SmartDivideOperation.Characters ||
            acceptAppearance && mode != SmartDivideOperation.Repair ||
            mode == SmartDivideOperation.Repair && approve && repairs.Count == 0)
            throw new ArgumentException("Apply repair with explicit --pair selections; Quick uses physical curve mode.");

        object app = CorelDraw2026.Connect(activate, context);
        if (context is not null)
            CorelDraw2026.VerifyLaunchContext(app, context);
        var session = new SmartDivideSession(app);
        SmartDivideOptions options = new(mode, characterGroups, repairs, acceptAppearance, convertText, tolerance);
        SmartDividePlan plan = session.Preview(options);
        Report(plan);
        if (interactive && mode == SmartDivideOperation.Repair && !approve && plan.Errors.IsEmpty && plan.HoleCount > 0)
        {
            Console.WriteLine("Choose an outer:hole pair from the list. Enter cancels.");
            string[]? pair = Console.ReadLine()?.Trim().Split(':');
            if (pair is null or [""])
                return 0;
            if (pair.Length != 2)
                throw new ArgumentException("The repair pair must use outer:hole format.");
            repairs.Add((PositiveId(pair[0]), PositiveId(pair[1])));
            Console.WriteLine("Type STYLE to permit a reported appearance/layer change, or press Enter to require a match.");
            bool permit = string.Equals(Console.ReadLine()?.Trim(), "STYLE", StringComparison.Ordinal);
            plan = session.Preview(options with { AcceptAppearanceChanges = permit });
            Report(plan);
            approve = true;
        }

        if (svg is not null && plan.Inputs.Any(input => !input.Contours.IsEmpty))
        {
            using var outputFile = new FileStream(svg, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(outputFile);
            writer.Write(RenderPreview(plan));
            Console.WriteLine($"SVG: {Path.GetFullPath(svg)}");
        }

        if (!plan.Errors.IsEmpty)
        {
            if (mode == SmartDivideOperation.Letters)
                throw new InvalidOperationException(string.Join(Environment.NewLine, plan.Errors));
            return 4;
        }
        if ((!approve && !quick) || plan.Edits.IsEmpty)
            return 0;

        if (approve)
        {
            Console.WriteLine("Type APPLY to commit this preview. Any other input cancels.");
            if (!string.Equals(Console.ReadLine()?.Trim(), "APPLY", StringComparison.Ordinal))
            {
                Console.WriteLine("Cancelled.");
                return 0;
            }
        }

        Console.WriteLine($"Created {session.Apply(plan, immediate: mode == SmartDivideOperation.Letters)} curve(s). Use Ctrl+Z to undo.");
        return 0;
    }

    private static void Report(SmartDividePlan plan)
    {
        Console.WriteLine($"Shapes: {plan.OriginalCount} → {plan.ProposedCount} | outer paths: {plan.OuterCount} | holes: {plan.HoleCount} | errors: {plan.Errors.Length} | {plan.Elapsed.TotalMilliseconds:F0} ms");
        foreach (ShapeEdit edit in plan.Edits)
            Console.WriteLine($"Shape {edit.Source.Id}: {edit.Source.Contours.Length} paths => {edit.Outputs.Length} native curve(s).");
        foreach (string warning in plan.Warnings)
            Console.WriteLine($"Warning: {warning}");
        foreach (string error in plan.Errors)
            Console.Error.WriteLine($"Error: {error}");
    }

    private static uint PositiveId(string value) =>
        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) && id != 0
            ? id : throw new ArgumentException($"Invalid positive integer: {value}.");

    private static double ReadTolerance(string value)
    {
        bool parsed = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double tolerance) ||
            double.TryParse(value, NumberStyles.Float, CultureInfo.GetCultureInfo("tr-TR"), out tolerance);
        if (!parsed || !double.IsFinite(tolerance) || tolerance is < 0.00001 or > 1)
            throw new ArgumentException("Tolerance must be between 0.00001 and 1 mm.");
        return tolerance;
    }

    internal static string RenderPreview(SmartDividePlan plan)
    {
        Contour[] source = plan.Inputs.SelectMany(input => input.Contours).ToArray();
        PointMm[] points = source.SelectMany(contour => contour.Segments).SelectMany(segment =>
            segment is CubicBezier curve
                ? new[] { curve.Start, curve.End, curve.Control1, curve.Control2 } : [segment.Start, segment.End])
            .ToArray();
        double left = points.Min(p => p.X);
        double bottom = points.Min(p => p.Y);
        double width = Math.Max(points.Max(p => p.X) - left, 1);
        double height = Math.Max(points.Max(p => p.Y) - bottom, 1);
        double padding = 0.05 * Math.Max(width, height);
        double offset = width + 2 * padding;
        var svg = new StringBuilder();
        svg.AppendLine(FormattableString.Invariant(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"{left - padding:R} {-bottom - height - padding:R} {2 * offset:R} {height + 2 * padding:R}\">"));
        svg.AppendLine("<title>Smart Divide — original at left, proposed result at right</title>");
        svg.AppendLine("<g transform=\"scale(1,-1)\">");
        foreach (ShapeInput input in plan.Inputs.Where(input => !input.Contours.IsEmpty))
        {
            AddPath(input.Contours, 0, "#485467", input.FillRule);
            for (int index = 0; index < input.Contours.Length; index++)
            {
                PointMm node = input.Contours[index].Segments[0].Start;
                svg.AppendLine(FormattableString.Invariant(
                    $"<text x=\"{node.X:R}\" y=\"{-node.Y:R}\" font-size=\"{padding * 0.45:R}\" fill=\"#243244\" transform=\"scale(1,-1)\">{input.Id}:{index + 1}</text>"));
            }
        }

        string[] colors = ["#116c77", "#9b413e", "#3c5596", "#926315", "#594e8d"];
        int palette = 0;
        var changed = plan.Edits.SelectMany(edit => edit.ConsumedHoles.Select(hole => hole.Id).Append(edit.Source.Id)).ToHashSet();
        foreach (ShapeInput input in plan.Inputs.Where(input => !input.Contours.IsEmpty && !changed.Contains(input.Id)))
            AddPath(input.Contours, offset, "#485467", input.FillRule);
        foreach (ShapeEdit edit in plan.Edits)
        foreach (ImmutableArray<Contour> output in edit.Outputs)
            AddPath(output, offset, colors[palette++ % colors.Length],
                edit.ConsumedHoles.IsEmpty ? edit.Source.FillRule : ContourFillRule.EvenOdd);

        svg.AppendLine("</g></svg>");
        return svg.ToString();

        void AddPath(IEnumerable<Contour> contours, double x, string color, ContourFillRule rule)
        {
            var d = new StringBuilder();
            foreach (Contour contour in contours)
            {
                d.Append($"M {Point(contour.Segments[0].Start)} ");
                foreach (CurveSegment segment in contour.Segments)
                {
                    if (segment is CubicBezier bezier)
                        d.Append($"C {Point(bezier.Control1)} {Point(bezier.Control2)} {Point(bezier.End)} ");
                    else
                        d.Append($"L {Point(segment.End)} ");
                }
                if (contour.IsClosed)
                    d.Append("Z ");
            }
            string fill = contours.All(contour => contour.IsClosed) ? color : "none";
            svg.AppendLine($"<path d=\"{d}\" fill=\"{fill}\" fill-opacity=\"0.18\" fill-rule=\"{(rule == ContourFillRule.EvenOdd ? "evenodd" : "nonzero")}\" stroke=\"{color}\" vector-effect=\"non-scaling-stroke\"/>");

            string Point(PointMm p) => FormattableString.Invariant($"{p.X + x:R},{p.Y:R}");
        }
    }
}
