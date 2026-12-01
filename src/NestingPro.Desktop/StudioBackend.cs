using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using NestingPro.Core;
using NestingPro.CorelBridge;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Kerf;
using NestingPro.Geometry.Validation;
using NestingPro.Presentation;

namespace NestingPro.Desktop;

internal sealed class StudioBackend : IStudioBackend
{
    private readonly CorelWriteSession? write;
    private readonly SmartDivideSession? divide;
    private readonly bool document;
    private readonly string? captureError;
    private static readonly ImmutableArray<MultiSheetPart> Example = CreateExample();

    public StudioBackend() { }

    public StudioBackend(StudioTool tool, string? context)
    {
        document = true;
        object app = CorelDraw2026.Connect(allowActivation: true, context: context);
        if (context is not null)
            CorelDraw2026.VerifyLaunchContext(app, context);
        if (tool == StudioTool.SmartDivide)
            divide = new SmartDivideSession(app);
        try { write = new CorelWriteSession(app, context); }
        catch (InvalidOperationException error) when (divide is not null) { captureError = error.Message; }
        divide ??= new SmartDivideSession(app);
    }

    public bool IsDocument => document;
    public PreviewFrame Calculate(StudioRequest request, CancellationToken token)
    {
        request.Preset.Validate();
        long start = Stopwatch.GetTimestamp();
        PreviewFrame frame = document ? Native(request, token) : Sample(request, token);
        return frame with { Elapsed = Stopwatch.GetElapsedTime(start) };
    }

    public int Apply(PreviewFrame frame) => frame.DocumentPlan switch
    {
        CorelWritePlan plan when write is not null => write.Apply(plan, frame.Partial),
        SmartDividePlan plan when divide is not null => divide.Apply(plan),
        _ => throw new InvalidOperationException("The document preview is unavailable.")
    };

    private PreviewFrame Native(StudioRequest request, CancellationToken token)
    {
        StudioPreset preset = request.Preset;
        if (request.Tool == StudioTool.SmartDivide && divide is not null)
            return SmartFrame(divide.Preview(DivideOptions(request), token), true);

        if (write is null)
            throw new InvalidOperationException(captureError ?? "No supported selection.");
        var source = write.Sources.SelectMany(root => root.Leaves).Select(leaf =>
            new VectorShape($"#{leaf.Id}", leaf.Curves, leaf.FillRule, PreviewRole.Original)).ToImmutableArray();
        CorelWritePlan actual;
        if (request.Tool == StudioTool.CadTools)
        {
            RequireSizeType(preset);
            var nodes = ParseNodes(request.Nodes, write.Sources.SelectMany(root => root.Leaves).ToDictionary(leaf => leaf.Id, leaf => leaf.Curves));
            actual = CorelWritePlanner.Cad(write, Method(preset.CadMethod), preset.Size, token,
                new(preset.SizeType, preset.MinimumAngle, preset.MaximumAngle, preset.Clearance, preset.ExtensionOffset,
                    preset.ToolTolerance, nodes));
        }
        else
            return LayoutFrame(PrepareLayout(request, write.Sources, write.CurrentSize, write, token), source, true, token);
        var pages = actual.Pages.Where(page => !page.Objects.IsEmpty).Select((page, index) =>
        {
            var objects = page.Objects.SelectMany((item, color) => item.Curves.Select(curve =>
                new VectorShape($"#{curve.SourceId}", curve.Contours, curve.Rule, ColorIndex: color % 6))).ToImmutableArray();
            if (page.Material is PartGeometry sheet)
                objects = objects.Insert(0, new VectorShape((index + 1).ToString(CultureInfo.InvariantCulture),
                    sheet.OuterContours.AddRange(sheet.InnerContours), sheet.FillRule,
                    page.Custom ? PreviewRole.Container : PreviewRole.Sheet));
            return new PreviewSheet((index + 1).ToString(CultureInfo.InvariantCulture), objects, page.SheetBounds);
        }).ToImmutableArray();
        return new(pages, source, actual.Messages, actual.Pages.Sum(page => page.Objects.Length),
            actual.Partial ? actual.Messages.Count(message => message.StartsWith("Shape ", StringComparison.Ordinal)) : 0,
            actual.Pages.Count(page => page.Material is not null), default, !pages.IsEmpty, actual.Partial, actual);
    }

    private static PreviewFrame Sample(StudioRequest request, CancellationToken token)
    {
        StudioPreset preset = request.Preset;
        var original = Example.Select((item, i) => Vector(item.Part.Spec.Geometry, $"#{i + 1}", PreviewRole.Original)).ToImmutableArray();
        if (request.Tool == StudioTool.SmartDivide)
        {
            var contours = original.SelectMany(item => item.Contours).Concat(new[]
            {
                Circle(1770, 200, 160), Circle(1770, 200, 75)
            }).ToImmutableArray();
            ShapeInput[] input = preset.Divide == SmartMode.Repair
                ? contours.Take(2).Select((contour, i) => Shape((uint)i + 1, [contour])).ToArray()
                : [Shape(1, contours)];
            return SmartFrame(SmartDividePlanner.Build(input, DivideOptions(request), token), false);

            static ShapeInput Shape(uint id, ImmutableArray<Contour> paths) => new(id, 0, "Sample", 1, 3, 0,
                ContourFillRule.EvenOdd, new StyleKey(0, null, 0, null, 0, false, false), SourceRestrictions.None, null, paths, []);
        }
        if (request.Tool == StudioTool.CadTools)
            return SampleCad(request, token);

        var sources = Example.Select((item, i) =>
        {
            PartGeometry g = item.Part.Spec.Geometry;
            uint id = (uint)i + 1;
            var curves = g.OuterContours.AddRange(g.InnerContours).Select((path, index) =>
                new Contour(CorelDraw2026.ContourId(id, index + 1), path.IsClosed, path.Segments)).ToImmutableArray();
            return new WriteSource(id, $"#{id}", "Sample", 1, 3, g.FillRule, null, curves, []);
        }).ToImmutableArray();
        return LayoutFrame(PrepareLayout(request, sources, new(1490, 2990), null, token), original, false, token);
    }

    private static CorelLayoutDraft PrepareLayout(StudioRequest request, ImmutableArray<WriteSource> sources,
        SheetSize page, CorelWriteSession? session, CancellationToken token)
    {
        StudioPreset p = request.Preset;
        var containers = request.ContainerIds.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(UInt).ToHashSet();
        if (containers.Count > 0 && sources.All(source => containers.Contains(source.Id)))
            throw new ArgumentException("Choose at least one cutting part.");

        SmartDivideOptions? divide = p.PrepareDivide switch
        {
            PreparationDivide.Physical => DivideOptions(request with { Preset = p with { Divide = SmartMode.Physical } }),
            PreparationDivide.Characters => DivideOptions(request with
            {
                Preset = p with { Divide = SmartMode.Characters }, Relations = SelectRelations(3)
            }),
            _ => null
        };
        SmartDivideOptions? repair = p.PrepareRepair ? DivideOptions(request with
        {
            Preset = p with { Divide = SmartMode.Repair }, Relations = SelectRelations(2)
        }) : null;
        if (p.PrepareRepair && repair!.Repairs.Count == 0)
            throw new ArgumentException("Enter the confirmed outer:hole pairs before repair.");
        if ((p.PrepareRepair || p.PrepareDivide == PreparationDivide.Characters) &&
            request.Relations.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Any(item => item.Split(':').Length switch
                {
                    2 => !p.PrepareRepair,
                    3 => p.PrepareDivide != PreparationDivide.Characters,
                    _ => true
                }))
            throw new FormatException("Use shape:group:path,path or outer:hole.");

        CornerReliefOptions? relief = null;
        ChamferOptions? chamfer = null;
        if (p.PrepareCorners)
        {
            if (p.CadMethod == CadMethod.Chamfer)
                chamfer = new(ChamferMode.Symmetric, p.Size, MinTurnDegrees: p.MinimumAngle,
                    MaxTurnDegrees: p.MaximumAngle, ToleranceMm: p.ToolTolerance);
            else
            {
                ReliefMethod method = p.CadMethod switch
                {
                    CadMethod.DogBoneInner or CadMethod.DogBoneOuter => ReliefMethod.DogBone,
                    CadMethod.Extend => ReliefMethod.ExtendNodes, CadMethod.TBone => ReliefMethod.TBone,
                    CadMethod.Fillet => ReliefMethod.Fillet, CadMethod.InvertedFillet => ReliefMethod.InvertedFillet,
                    _ => throw new ArgumentException("Select a corner method for preparation.")
                };
                ReliefTarget target = p.CadMethod switch
                {
                    CadMethod.DogBoneOuter => ReliefTarget.Outer,
                    CadMethod.Fillet or CadMethod.InvertedFillet => ReliefTarget.All, _ => ReliefTarget.Inner
                };
                relief = new(method, p.Size, p.SizeType ?? throw new ArgumentException("Choose Radius, Diameter or Tool Diameter."),
                    Target: target, MinTurnDegrees: p.MinimumAngle, MaxTurnDegrees: p.MaximumAngle,
                    ClearanceMm: p.Clearance, ExtensionOffsetMm: p.ExtensionOffset, ToleranceMm: p.ToolTolerance);
            }
        }

        var preparation = new LayoutPreparationOptions(divide, repair, relief, chamfer, p.LeadInMm, p.LeadOutMm,
            p.KerfWidthMm > 0 ? new(new KerfTool.Laser(p.KerfWidthMm), ToleranceMm: p.ToolTolerance) : null,
            p.SkipInvalid, p.ToolTolerance, p.ConvertText);
        var options = new WriteLayoutOptions(
            Mode: request.Tool == StudioTool.Rectangle ? NestingMode.Rectangle : NestingMode.TrueShape,
            Width: p.UsePage ? null : p.Width, Height: p.UsePage ? null : p.Height,
            Gap: p.Gap, Padding: p.EdgePadding, Sheets: p.Sheets, Rotate: p.Rotate,
            Containers: containers, AllowInside: p.AllowInside, Tolerance: p.Tolerance, Search: Search(request),
            Multiply: request.Tool == StudioTool.Multiply ? Multiply(p) : null, Preparation: preparation,
            MultiplyFirstSource: session is null);
        if (session is not null && request.Tool == StudioTool.TrueShape && !request.Optimize && containers.Count == 0)
        {
            var quick = CorelWritePlanner.PreviewLayout(session, sources, page, options with { Mode = NestingMode.Rectangle }, token);
            if (quick.Unplaced == 0 && quick.Plan.Sheets.Length == 1)
                return quick;
        }
        return CorelWritePlanner.PreviewLayout(session, sources, page, options, token);

        string SelectRelations(int length) => string.Join(';', request.Relations
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(item => item.Split(':').Length == length));
    }

    internal static PreviewFrame LayoutFrame(CorelLayoutDraft draft, ImmutableArray<VectorShape> original, bool document,
        CancellationToken token)
    {
        var pages = ImmutableArray.CreateBuilder<PreviewSheet>();
        ImmutableArray<WritePage> vectors = draft.Pages(token);
        foreach (WritePage page in vectors)
        {
            string label = page.SheetNumber!.Value.ToString(CultureInfo.InvariantCulture);
            var shapes = ImmutableArray.CreateBuilder<VectorShape>();
            shapes.Add(Vector(page.Material!, label, page.Custom ? PreviewRole.Container : PreviewRole.Sheet));
            foreach (var (item, color) in page.Objects.Select((item, color) => (item, color)))
                foreach (WriteVector curve in item.Curves)
                    shapes.Add(new(draft.Label(item.PartId), curve.Contours, curve.Rule,
                        curve.Toolpath && curve.Contours.All(path => !path.IsClosed) ? PreviewRole.Guide : PreviewRole.Part,
                        color % 6, item.PartId));
            pages.Add(new(label, shapes.ToImmutable(), page.SheetBounds));
        }
        return new(pages.ToImmutable(), original, draft.Details, vectors.Sum(page => page.Objects.Length), draft.Unplaced,
            vectors.Length, default, document && vectors.Any(page => !page.Objects.IsEmpty), draft.Unplaced > 0,
            document ? draft.ToWritePlan(vectors) : null, Stock: draft.Statistics(token),
            Evaluations: draft.Plan.SearchEvaluations, Editing: draft);
    }
    private static SmartDivideOptions DivideOptions(StudioRequest request)
    {
        var pairs = new HashSet<(uint, uint)>();
        var relations = new Dictionary<(uint, int), int>();
        foreach (string item in request.Relations.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = item.Split(':', StringSplitOptions.TrimEntries);
            if (request.Preset.Divide == SmartMode.Repair && fields.Length == 2)
                pairs.Add((UInt(fields[0]), UInt(fields[1])));
            else if (request.Preset.Divide == SmartMode.Characters && fields.Length == 3)
                foreach (string path in fields[2].Split(','))
                    relations.Add((UInt(fields[0]), Int(path.Trim())), Int(fields[1]));
            else if (request.Preset.Divide != SmartMode.Physical)
                throw new FormatException("Use shape:group:path,path or outer:hole.");
        }
        return new((SmartDivideOperation)request.Preset.Divide, relations, pairs,
            request.AcceptAppearance, request.Preset.ConvertText, request.Preset.ToolTolerance);
    }

    private static PreviewFrame SmartFrame(SmartDividePlan plan, bool document)
    {
        var originals = plan.Inputs.Where(item => !item.Contours.IsEmpty).Select(item =>
            new VectorShape($"#{item.Id}", item.Contours, item.FillRule, PreviewRole.Original)).ToImmutableArray();
        var bySource = plan.Edits.ToDictionary(edit => edit.Source.Id);
        var consumed = plan.Edits.SelectMany(edit => edit.ConsumedHoles).Select(hole => hole.Id).ToHashSet();
        var shapes = ImmutableArray.CreateBuilder<VectorShape>();
        foreach (ShapeInput item in plan.Inputs)
        {
            if (bySource.TryGetValue(item.Id, out ShapeEdit? edit))
                foreach (var paths in edit.Outputs)
                    shapes.Add(new($"#{item.Id}", paths, edit.ConsumedHoles.IsEmpty ? item.FillRule : ContourFillRule.EvenOdd,
                        ColorIndex: shapes.Count % 6));
            else if (!consumed.Contains(item.Id) && !item.Contours.IsEmpty)
                shapes.Add(new($"#{item.Id}", item.Contours, item.FillRule,
                    plan.Errors.IsEmpty ? PreviewRole.Part : PreviewRole.Warning, shapes.Count % 6));
        }
        return new([new("1", shapes.ToImmutable())], originals, plan.Errors.AddRange(plan.Warnings), plan.ProposedCount,
            plan.Errors.Length, 0, plan.Elapsed, document && !plan.Edits.IsEmpty && plan.Errors.IsEmpty, false, plan,
            plan.OriginalCount, plan.OuterCount, plan.HoleCount);
    }

    private static PreviewFrame SampleCad(StudioRequest request, CancellationToken token)
    {
        StudioPreset p = request.Preset;
        RequireSizeType(p);
        PartGeometry geometry = new([Polygon(new(0, 0), new(80, 0), new(80, 30), new(40, 30), new(40, 65), new(0, 65))],
            [Polygon(new(12, 12), new(32, 12), new(32, 25), new(12, 25))], ContourFillRule.EvenOdd);
        var original = Vector(geometry, "#1", PreviewRole.Original);
        var nodes = ParseNodes(request.Nodes, new Dictionary<uint, ImmutableArray<Contour>> { [1] = original.Contours })?.GetValueOrDefault(1u);
        var details = ImmutableArray.CreateBuilder<string>();
        var shapes = ImmutableArray.CreateBuilder<VectorShape>();
        int changed = 0, skipped = 0;
        if (p.CadMethod == CadMethod.Chamfer)
        {
            ChamferResult result = CornerRelief.Chamfer(geometry, new(ChamferMode.Symmetric, p.Size,
                MinTurnDegrees: p.MinimumAngle, MaxTurnDegrees: p.MaximumAngle, ToleranceMm: p.ToolTolerance), nodes, token);
            changed = result.Applied.Length;
            skipped = result.Skipped.Length;
            shapes.Add(Vector(result.CutGeometry, "#1"));
            AddSkips(result.Skipped);
        }
        else if (p.CadMethod == CadMethod.Kerf)
        {
            var result = NestingPro.Geometry.Kerf.KerfCompensation.Apply(geometry,
                new(new NestingPro.Geometry.Kerf.KerfTool.Laser(p.Size), ToleranceMm: p.ToolTolerance), token);
            changed = result.ToolCenterPaths.Length;
            shapes.Add(new("#1", result.ToolCenterPaths, result.CompensatedGeometry?.FillRule ?? geometry.FillRule));
            details.AddRange(result.Findings.Select(finding => finding.Code.ToString()));
        }
        else if (p.CadMethod is CadMethod.LeadIn or CadMethod.LeadOut)
        {
            var node = nodes?.FirstOrDefault() ?? new CornerNode(geometry.OuterContours[0].Id, 0);
            var lead = new NestingPro.Geometry.NodeExtension.ExtensionLead(new(node.ContourId, node.Index), p.Size,
                NestingPro.Geometry.NodeExtension.ExtensionStyle.Straight);
            var result = NestingPro.Geometry.NodeExtension.NodeExtension.Create(geometry,
                p.CadMethod == CadMethod.LeadIn ? new(lead, null) : new(null, lead), cancellationToken: token);
            changed = result.Toolpaths.Length;
            shapes.Add(Vector(geometry, "#1"));
            shapes.Add(new("#1", result.Toolpaths, geometry.FillRule, PreviewRole.Guide));
            details.AddRange(result.Issues.Select(issue => issue.Code.ToString()));
        }
        else
        {
            ReliefMethod method = p.CadMethod switch { CadMethod.Extend => ReliefMethod.ExtendNodes, CadMethod.TBone => ReliefMethod.TBone,
                CadMethod.Fillet => ReliefMethod.Fillet, CadMethod.InvertedFillet => ReliefMethod.InvertedFillet, _ => ReliefMethod.DogBone };
            ReliefTarget target = p.CadMethod switch { CadMethod.DogBoneOuter => ReliefTarget.Outer,
                CadMethod.Fillet or CadMethod.InvertedFillet => ReliefTarget.All, _ => ReliefTarget.Inner };
            var result = CornerRelief.Apply(geometry, new(method, p.Size, p.SizeType!.Value, Target: target,
                MinTurnDegrees: p.MinimumAngle, MaxTurnDegrees: p.MaximumAngle, ClearanceMm: p.Clearance,
                ExtensionOffsetMm: p.ExtensionOffset, ToleranceMm: p.ToolTolerance), nodes, token);
            changed = result.Applied.Length;
            skipped = result.Skipped.Length;
            shapes.Add(Vector(result.CutGeometry, "#1"));
            AddSkips(result.Skipped);
        }
        return new([new("1", shapes.ToImmutable())], [original], details.ToImmutable(), changed, skipped, 0, default);

        void AddSkips(ImmutableArray<SkippedRelief> omissions) =>
            details.AddRange(omissions.GroupBy(item => item.Reason).Select(group => $"{group.Key} · {group.Count()}"));
    }

    private static Dictionary<uint, CornerNode[]>? ParseNodes(string nodes, IReadOnlyDictionary<uint, ImmutableArray<Contour>> sources)
    {
        if (string.IsNullOrWhiteSpace(nodes))
            return null;
        var resolved = new Dictionary<uint, List<CornerNode>>();
        foreach (string item in nodes.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = item.Split(':', StringSplitOptions.TrimEntries);
            if (fields.Length != 3 || !sources.TryGetValue(UInt(fields[0]), out var paths))
                throw new FormatException("Use shape:contour:node.");
            int path = Int(fields[1]) - 1, index = Int(fields[2]) - 1;
            if (path < 0 || path >= paths.Length || index < 0 || index >= paths[path].Segments.Length)
                throw new FormatException("Unknown contour or node.");
            uint id = UInt(fields[0]);
            if (!resolved.TryGetValue(id, out var list))
                resolved.Add(id, list = []);
            list.Add(new(paths[path].Id, index));
        }
        return resolved.ToDictionary(entry => entry.Key, entry => entry.Value.ToArray());
    }

    private static void RequireSizeType(StudioPreset p)
    {
        if (p.CadMethod is not (CadMethod.Chamfer or CadMethod.Kerf or CadMethod.LeadIn or CadMethod.LeadOut) && p.SizeType is null)
            throw new InvalidOperationException("Choose Radius, Diameter or Tool Diameter.");
    }

    private static string Method(CadMethod method) => method switch
    {
        CadMethod.DogBoneInner => "dogbone-inner", CadMethod.DogBoneOuter => "dogbone-outer", CadMethod.Extend => "extend",
        CadMethod.TBone => "tbone", CadMethod.Fillet => "fillet", CadMethod.InvertedFillet => "inverted-fillet",
        CadMethod.Chamfer => "chamfer", CadMethod.Kerf => "kerf", CadMethod.LeadIn => "lead", CadMethod.LeadOut => "lead-out",
        _ => throw new ArgumentOutOfRangeException(nameof(method))
    };

    private static NestingSearchOptions? Search(StudioRequest request) => !request.Optimize || request.Preset.Search == SearchMode.Off ||
        request.Tool == StudioTool.Rectangle ? null : new(
            MaximumEvaluations: request.Preset.Search is SearchMode.Count or SearchMode.Both ? request.Preset.Count : null,
            MaximumDuration: request.Preset.Search is SearchMode.Time or SearchMode.Both ? TimeSpan.FromSeconds(request.Preset.Seconds) : null,
            MaximumParallelism: 2);

    private static MultiplyOptions Multiply(StudioPreset p) => new(p.MaximumCopies ? null : p.Copies,
        p.Grid ? p.Rows : null, p.Grid ? p.Columns : null, p.HorizontalGap, p.VerticalGap, p.Rotate,
        p.Grid ? p.Alternate ? MultiplyArrangement.AlternatingGrid : MultiplyArrangement.Grid : MultiplyArrangement.Packed);

    private static uint UInt(string text) => uint.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
    private static int Int(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
    private static VectorShape Vector(PartGeometry p, string label, PreviewRole role = PreviewRole.Part) =>
        new(label, p.OuterContours.AddRange(p.InnerContours), p.FillRule, role);

    private static ImmutableArray<MultiSheetPart> CreateExample()
    {
        var parts = ImmutableArray.CreateBuilder<MultiSheetPart>();
        for (int i = 0; i < 6; i++)
        {
            double x = (i % 2) * 800, y = (i / 2) * 730;
            double width = 560 + (i % 3) * 75;
            if (i % 2 == 0)
                Add(Polygon(new(x, y), new(x + width, y), new(x + width, y + 220), new(x + 300, y + 220),
                    new(x + 300, y + 540), new(x, y + 540)), Polygon(new(x + 75, y + 70), new(x + 220, y + 70),
                    new(x + 220, y + 165), new(x + 75, y + 165)));
            else if (i == 1)
                Add(Octagon(x + 200, y + 230, 80), Octagon(x + 200, y + 230, 38));
            else
                Add(Octagon(x + 350, y + 290, 280), Octagon(x + 350, y + 290, 138));
        }
        return parts.ToImmutable();

        void Add(Contour outer, Contour inner) => parts.Add(new(new NestingPart(new CutPartSpec(Guid.NewGuid(),
            new PartGeometry([outer], [inner], ContourFillRule.EvenOdd), [0]))));
    }

    private static Contour Polygon(params PointMm[] points) => new(Guid.NewGuid(), true,
        points.Select((point, i) => new LineSegment(point, points[(i + 1) % points.Length])));

    private static Contour Octagon(double x, double y, double r)
    {
        double offset = r / 2;
        return Polygon(new(x + r, y - offset), new(x + r, y + offset), new(x + offset, y + r), new(x - offset, y + r),
            new(x - r, y + offset), new(x - r, y - offset), new(x - offset, y - r), new(x + offset, y - r));
    }

    private static Contour Circle(double x, double y, double r)
    {
        double k = r * 0.5522847498307936;
        PointMm a = new(x + r, y), b = new(x, y + r), c = new(x - r, y), d = new(x, y - r);
        return new(Guid.NewGuid(), true, [new CubicBezier(a, new(x + r, y + k), new(x + k, y + r), b),
            new CubicBezier(b, new(x - k, y + r), new(x - r, y + k), c),
            new CubicBezier(c, new(x - r, y - k), new(x - k, y - r), d),
            new CubicBezier(d, new(x + k, y - r), new(x + r, y - k), a)]);
    }
}
