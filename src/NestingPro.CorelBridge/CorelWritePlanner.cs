using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.Kerf;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.NodeExtension;
using NestingPro.Geometry.Validation;

namespace NestingPro.CorelBridge;

internal sealed record WriteLayoutOptions(NestingMode Mode = NestingMode.TrueShape, double? Width = null, double? Height = null,
    double Gap = 0, double Padding = 0, int Sheets = 1, int? Copies = null, bool MaximumCopies = false, bool Rotate = false,
    IReadOnlySet<uint>? Containers = null, bool AllowInside = true, double Tolerance = 0.001,
    NestingSearchOptions? Search = null, MultiplyOptions? Multiply = null, LayoutPreparationOptions? Preparation = null,
    bool MultiplyFirstSource = false);

internal sealed record WriteCadOptions(ReliefSizeType? SizeType = null, double MinAngle = 5, double MaxAngle = 180,
    double Clearance = 0, double ExtensionOffset = 0, double Tolerance = 0.01,
    IReadOnlyDictionary<uint, CornerNode[]>? Nodes = null);

internal static class CorelWritePlanner
{
    public static CorelWritePlan Layout(CorelWriteSession session, WriteLayoutOptions options, CancellationToken token = default)
        => PreviewLayout(session, session.Sources, session.CurrentSize, options, token).ToWritePlan(token);

    public static CorelLayoutDraft PreviewLayout(CorelWriteSession? session, ImmutableArray<WriteSource> sources,
        SheetSize currentSize, WriteLayoutOptions options, CancellationToken token = default)
    {
        if (sources.IsEmpty)
            throw new InvalidOperationException("Select closed curves, shapes or groups first.");
        if (options.Sheets is < 1 or > 100 || options.Width.HasValue != options.Height.HasValue ||
            options.Containers?.Any(id => sources.All(source => source.Id != id)) == true)
            throw new ArgumentException("Specify both dimensions, 1–100 sheets and selected container IDs only.", nameof(options));

        PreparedLayout prepared = LayoutPreparation.Prepare(sources, options, token);
        var library = new SheetStockLibrary();
        SheetSize size = options.Width is double width ? new SheetSize(width, options.Height!.Value) : currentSize;
        if (options.Containers is null || options.Containers.Count == 0 || options.Width.HasValue)
            library.Set(StockSheet.Rectangle(Guid.NewGuid(), session is null ? "Sample sheet" : "Drawing sheet", size, options.Sheets));
        StockSnapshot stock = library.Snapshot();
        bool fractionalOutput = prepared.Parts.SelectMany(part => part.Vectors).SelectMany(vector => vector.Contours)
            .Any(contour => contour.Segments.Any(segment => segment is CubicBezier))
            || prepared.Parts.Any(part => !part.Input.Part.Spec.Toolpaths.IsDefaultOrEmpty);
        double nativeGuard = session is not null ? 2 * NativeCurveWriter.CoordinateStepMm : 0;
        var placement = new TrueShapeOptions(
            MinimumGapMm: options.Gap > 0 || fractionalOutput ? options.Gap + nativeGuard : 0,
            EdgePaddingMm: options.Padding > 0 || fractionalOutput ? options.Padding + nativeGuard : 0,
            AllowInside: options.AllowInside, ToleranceMm: options.Tolerance);
        var nesting = new MultiSheetOptions(MaximumSheets: options.Sheets, Placement: placement,
            Mode: options.Mode, SearchPerSheet: options.Search);
        var byPart = prepared.Parts.ToDictionary(part => part.Input.Part.Spec.Id);
        var messages = prepared.Notices.ToBuilder();
        var inputs = prepared.Parts.Select(part => part.Input).ToArray();
        MultiSheetPlan layout;
        if ((options.Copies is not null || options.MaximumCopies || options.Multiply is not null) &&
            inputs.Any(input => input.Role == NestingObjectRole.Part))
        {
            IEnumerable<MultiSheetPart> prototypes = inputs.Where(input => input.Role == NestingObjectRole.Part);
            if (options.MultiplyFirstSource)
                prototypes = prototypes.Take(1);
            MultiplyPreview result = MultiplyNesting.Preview(stock, prototypes,
                options.Multiply ?? new MultiplyOptions(CopiesPerSource: options.Copies, AutoRotate: options.Rotate),
                nesting, inputs.Where(input => input.Role == NestingObjectRole.Container), token);
            layout = result.Plan;
            var expanded = byPart.Values.Where(part => part.Input.Role == NestingObjectRole.Container)
                .ToDictionary(part => part.Input.Part.Spec.Id);
            foreach (MultiplyCopy copy in result.Copies)
                expanded.Add(copy.Object.Part.Spec.Id, byPart[copy.SourceId] with { Input = copy.Object });
            byPart = expanded;
            if (result.BudgetLimited)
                messages.Add("The copy search reached its candidate limit.");
        }
        else
            layout = MultiSheetNesting.Preview(stock, inputs, nesting, token);

        return new CorelLayoutDraft(session, stock, layout, byPart, options, messages.ToImmutable(), prepared.Skipped);
    }

    public static CorelWritePlan Cad(CorelWriteSession session, string operation, double size, CancellationToken token = default,
        WriteCadOptions? settings = null)
    {
        if (session.Sources.IsEmpty)
            throw new InvalidOperationException("Select closed contours first.");
        var results = ImmutableArray.CreateBuilder<WriteObject>();
        settings ??= new();
        var messages = ImmutableArray.CreateBuilder<string>();
        bool partial = false;
        foreach (WriteSource source in session.Sources.SelectMany(root => root.Leaves))
        {
            token.ThrowIfCancellationRequested();
            PartGeometry original = CorelWriteSession.Geometry(source, Math.Min(0.001, settings.Tolerance), token);
            ImmutableArray<Contour> contours;
            ContourFillRule rule = original.FillRule;
            CornerNode[]? selected = settings.Nodes?.GetValueOrDefault(source.Id);
            if (settings.Nodes is not null && selected is null)
                continue;
            bool toolpath = operation is "lead" or "lead-out";
            if (operation == "kerf")
            {
                KerfResult kerf = KerfCompensation.Apply(original, new(new KerfTool.Laser(size), ToleranceMm: settings.Tolerance), token);
                contours = kerf.ToolCenterPaths;
                rule = kerf.CompensatedGeometry?.FillRule ?? rule;
                if (!kerf.IsValid)
                    messages.Add($"Shape {source.Id}: {string.Join(", ", kerf.Findings.Select(finding => finding.Code))}");
            }
            else if (toolpath)
            {
                var anchor = selected is [{ } corner, ..] ? new ToolpathAnchor(corner.ContourId, corner.Index)
                    : new ToolpathAnchor(original.OuterContours[0].Id, 0);
                var lead = new ExtensionLead(anchor, size, ExtensionStyle.Straight);
                NodeExtensionResult leads = NodeExtension.Create(original,
                    operation == "lead" ? new(lead, null) : new(null, lead), cancellationToken: token);
                contours = leads.IsValid ? leads.Toolpaths : [];
                if (!leads.IsValid)
                    messages.Add($"Shape {source.Id}: {string.Join(", ", leads.Issues.Select(issue => issue.Code))}");
            }
            else if (operation == "chamfer")
            {
                ChamferResult result = CornerRelief.Chamfer(original, new(ChamferMode.Symmetric, size,
                    MinTurnDegrees: settings.MinAngle, MaxTurnDegrees: settings.MaxAngle, ToleranceMm: settings.Tolerance), selected, token);
                contours = result.Applied.IsEmpty ? [] : result.CutGeometry.OuterContours.AddRange(result.CutGeometry.InnerContours);
                messages.Add($"#{source.Id}: {result.Applied.Length} / {result.Skipped.Length}");
            }
            else
            {
                (ReliefMethod method, ReliefTarget target) = operation switch
                {
                    "dogbone-inner" => (ReliefMethod.DogBone, ReliefTarget.Inner),
                    "dogbone-outer" => (ReliefMethod.DogBone, ReliefTarget.Outer),
                    "extend" => (ReliefMethod.ExtendNodes, ReliefTarget.Inner),
                    "tbone" => (ReliefMethod.TBone, ReliefTarget.Inner),
                    "fillet" => (ReliefMethod.Fillet, ReliefTarget.All),
                    "inverted-fillet" => (ReliefMethod.InvertedFillet, ReliefTarget.All),
                    _ => throw new ArgumentException($"Unknown CAD operation: {operation}.")
                };
                CornerReliefResult result = CornerRelief.Apply(original, new(method, size,
                    settings.SizeType ?? ReliefSizeType.Radius, Target: target, MinTurnDegrees: settings.MinAngle,
                    MaxTurnDegrees: settings.MaxAngle, ClearanceMm: settings.Clearance, ExtensionOffsetMm: settings.ExtensionOffset,
                    ToleranceMm: settings.Tolerance), selected, token);
                messages.Add($"#{source.Id}: {result.Applied.Length} / {result.Skipped.Length}");
                foreach (var skip in result.Skipped.GroupBy(item => item.Reason))
                    messages.Add($"#{source.Id} · {skip.Key}: {skip.Count()}");
                contours = result.Applied.IsEmpty ? [] : result.CutGeometry.OuterContours.AddRange(result.CutGeometry.InnerContours);
            }

            if (contours.IsEmpty)
            {
                messages.Add($"Shape {source.Id}: no verified change.");
                partial = true;
                continue;
            }
            results.Add(new WriteObject($"Nesting Pro {operation} {source.Id}", [new WriteVector(source.Id, contours, rule, toolpath)]));
        }
        return new CorelWritePlan(session, [new WritePage(operation, null, results.ToImmutable())], messages.ToImmutable(), partial);
    }
}
