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
    NestingSearchOptions? Search = null, MultiplyOptions? Multiply = null);

internal sealed record WriteCadOptions(ReliefSizeType? SizeType = null, double MinAngle = 5, double MaxAngle = 180,
    double Clearance = 0, double ExtensionOffset = 0, double Tolerance = 0.01,
    IReadOnlyDictionary<uint, CornerNode[]>? Nodes = null);

internal static class CorelWritePlanner
{
    public static CorelWritePlan Layout(CorelWriteSession session, WriteLayoutOptions options, CancellationToken token = default)
    {
        if (session.Sources.IsEmpty)
            throw new InvalidOperationException("Select closed curves, shapes or groups first.");
        if (options.Sheets is < 1 or > 100 || options.Width.HasValue != options.Height.HasValue ||
            options.Containers?.Any(id => session.Sources.All(source => source.Id != id)) == true)
            throw new ArgumentException("Specify both dimensions, 1–100 sheets and selected container IDs only.", nameof(options));

        var settings = new TrueShapeOptions(MinimumGapMm: options.Gap, EdgePaddingMm: options.Padding,
            AllowInside: options.AllowInside, ToleranceMm: options.Tolerance);
        var inputs = session.Sources.Select(source => new MultiSheetPart(
            new NestingPart(new(source.PartId, CorelWriteSession.Geometry(source, settings.ToleranceMm, token),
                options.Rotate ? [0, 90, 180, 270] : [0])),
            Role: options.Containers?.Contains(source.Id) == true ? NestingObjectRole.Container : NestingObjectRole.Part)).ToArray();
        var library = new SheetStockLibrary();
        SheetSize size = options.Width is double width ? new SheetSize(width, options.Height!.Value) : session.CurrentSize;
        if (options.Containers is null || options.Containers.Count == 0 || options.Width.HasValue)
            library.Set(StockSheet.Rectangle(Guid.NewGuid(), "Drawing sheet", size, options.Sheets));
        StockSnapshot stock = library.Snapshot();
        bool fractionalOutput = session.Sources.SelectMany(source => source.Leaves).SelectMany(leaf => leaf.Curves)
            .Any(contour => contour.Segments.Any(segment => segment is CubicBezier));
        double nativeGuard = 2 * NativeCurveWriter.CoordinateStepMm;
        var guarded = settings with { MinimumGapMm = settings.MinimumGapMm > 0 || fractionalOutput
            ? settings.MinimumGapMm + nativeGuard : 0,
            EdgePaddingMm = settings.EdgePaddingMm > 0 || fractionalOutput ? settings.EdgePaddingMm + nativeGuard : 0 };
        var nesting = new MultiSheetOptions(MaximumSheets: options.Sheets, RetainRemnants: false,
            Placement: guarded, Mode: options.Mode, SearchPerSheet: options.Search);
        var byPart = session.Sources.ToDictionary(source => source.PartId);
        var messages = ImmutableArray.CreateBuilder<string>();
        MultiSheetPlan layout;
        if (options.Copies is not null || options.MaximumCopies || options.Multiply is not null)
        {
            MultiplyPreview result = MultiplyNesting.Preview(stock, inputs.Where(input => input.Role == NestingObjectRole.Part),
                options.Multiply ?? new MultiplyOptions(CopiesPerSource: options.Copies, AutoRotate: options.Rotate),
                nesting, inputs.Where(input => input.Role == NestingObjectRole.Container), token);
            layout = result.Plan;
            foreach (MultiplyCopy copy in result.Copies)
                byPart.Add(copy.Object.Part.Spec.Id, byPart[copy.SourceId]);
            messages.Add($"Copies / Kopya: {result.PlacedCopyCount}");
            if (result.BudgetLimited)
                messages.Add("The copy search reached its candidate limit.");
        }
        else
            layout = MultiSheetNesting.Preview(stock, inputs, nesting, token);

        foreach (var waiting in layout.Unplaced)
            messages.Add($"Shape {byPart[waiting.PartId].Id}: {waiting.Reason}");
        var pages = ImmutableArray.CreateBuilder<WritePage>();
        foreach (MultiSheetLayout sheet in layout.Sheets)
        {
            token.ThrowIfCancellationRequested();
            var objects = sheet.Placements.Select(placement =>
            {
                WriteSource source = byPart[placement.Id];
                return new WriteObject(string.IsNullOrWhiteSpace(source.Name) ? $"Nesting Pro {source.Id}" : source.Name,
                    source.Leaves.Select(leaf => new WriteVector(leaf.Id,
                        NativeCurveWriter.Transform(leaf.Curves, placement.Transform, default), leaf.FillRule)).ToImmutableArray());
            }).ToImmutableArray();
            pages.Add(new WritePage($"Nesting Pro {sheet.Number}", CurveBounds.Of(sheet.Sheet.Material, token), objects,
                sheet.Sheet.Material, new(options.Gap, options.Padding, settings.ToleranceMm, AllowInside: options.AllowInside),
                sheet.ContainerObjectId.HasValue));
        }
        messages.Add($"Sheets / Levha: {pages.Count}; placed / yerlesen: {layout.Sheets.Sum(sheet => sheet.Placements.Length)}.");
        return new CorelWritePlan(session, pages.ToImmutable(), messages.ToImmutable(), !layout.Unplaced.IsEmpty);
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
