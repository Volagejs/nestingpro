using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;

namespace NestingPro.Geometry.Nesting;

public sealed record SheetLayoutStatistics(int Number, int Placed, double TotalAreaMm2, double UsableAreaMm2,
    double PartsAreaMm2, double EnvelopeAreaMm2, double CutLengthMm, double FreeAreaMm2,
    int? RemnantCount, double? ReusableAreaMm2, double? WasteAreaMm2, string? StockCode, int? RemainingUnits)
{
    public double TotalUse => TotalAreaMm2 > 0 ? PartsAreaMm2 / TotalAreaMm2 : 0;
    public double UsableUse => UsableAreaMm2 > 0 ? PartsAreaMm2 / UsableAreaMm2 : 0;
    public double EnvelopeUse => UsableAreaMm2 > 0 ? EnvelopeAreaMm2 / UsableAreaMm2 : 0;
    public double? WasteRatio => WasteAreaMm2 is double waste && TotalAreaMm2 > 0 ? waste / TotalAreaMm2 : null;
}

public static class StockLayoutStatistics
{
    public static ImmutableArray<SheetLayoutStatistics> Measure(MultiSheetPlan plan, StockSnapshot stock,
        IEnumerable<MultiSheetPart> objects, double edgePaddingMm, CancellationToken token = default)
    {
        if (plan.InventoryId != stock.InventoryId || plan.StockRevision != stock.Revision)
            throw new StockConflictException("The statistics require the stock snapshot used for the preview.");
        FitPolygons.ValidateArguments(edgePaddingMm, plan.Options.Placement?.ToleranceMm ?? 0.001);
        var specs = objects.Select(item => NestingObjects.Resolve(item, plan.Options.ObjectDefaults))
            .ToDictionary(item => item.Part.Spec.Id, item => item.Part.Spec);
        var stockById = stock.Entries.ToDictionary(entry => entry.Sheet.Id);
        var unitsUsed = plan.Sheets.Where(sheet => sheet.StockId.HasValue).ToLookup(sheet => sheet.StockId!.Value);
        var remnants = plan.Remnants.ToLookup(remnant => remnant.SourceSheetId);
        var rows = ImmutableArray.CreateBuilder<SheetLayoutStatistics>();
        double tolerance = plan.Options.Placement?.ToleranceMm ?? 0.001;
        double arcTolerance = Math.Max(1, tolerance * PolygonGrid.Scale / 4);

        foreach (MultiSheetLayout layout in plan.Sheets)
        {
            token.ThrowIfCancellationRequested();
            PartGeometry material = layout.Sheet.Material;
            Footprint sheet = NestingPolygons.Prepare(material, default, tolerance, token);
            double total = StockGeometry.Area(sheet.Paths);
            double usable = StockGeometry.Area(NestingPolygons.Offset(sheet.Paths,
                -NestingPolygons.Margin(edgePaddingMm), arcTolerance, token));
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            double net = 0, length = 0;
            foreach (var placement in layout.Placements)
            {
                var spec = specs[placement.Id];
                Footprint nominal = NestingPolygons.Prepare(spec.Geometry, placement.Transform, tolerance, token);
                net += StockGeometry.Area(nominal.Paths);
                // The envelope follows the manufactured footprint, including open leads and swept kerf.
                Footprint cut = spec.Toolpaths.IsDefaultOrEmpty ? nominal :
                    NestingPolygons.Prepare(spec.Geometry, placement.Transform, tolerance, token, spec);
                minX = Math.Min(minX, (double)cut.Bounds.Left / PolygonGrid.Scale);
                minY = Math.Min(minY, (double)cut.Bounds.Bottom / PolygonGrid.Scale);
                maxX = Math.Max(maxX, (double)cut.Bounds.Right / PolygonGrid.Scale);
                maxY = Math.Max(maxY, (double)cut.Bounds.Top / PolygonGrid.Scale);
                var paths = spec.Toolpaths.IsDefaultOrEmpty ? spec.Geometry.OuterContours.AddRange(spec.Geometry.InnerContours)
                    : spec.Toolpaths.Any(path => path.IsClosed) ? spec.Toolpaths
                    : spec.Geometry.OuterContours.AddRange(spec.Geometry.InnerContours).AddRange(spec.Toolpaths);
                foreach (Contour path in paths)
                {
                    var points = BezierFlattener.Flatten(path, tolerance, token);
                    for (int i = 1; i < points.Length; i++)
                        length += Math.Sqrt(Math.Pow(points[i].X - points[i - 1].X, 2) + Math.Pow(points[i].Y - points[i - 1].Y, 2));
                }
            }
            double free = Math.Max(0, usable - net);
            double? reusable = null, waste = null;
            int? remnantCount = null, remaining = null;
            string? code = null;
            if (layout.StockId is Guid id)
            {
                var entry = stockById[id];
                code = entry.Sheet.StockCode;
                remaining = entry.Sheet.Quantity - unitsUsed[id].Count();
                if (plan.Options.RetainRemnants && !plan.RemnantFindings.Any(finding => finding.SubjectId == layout.Sheet.Id))
                {
                    var generated = remnants[layout.Sheet.Id];
                    remnantCount = generated.Count();
                    reusable = generated.Sum(item => item.Entry.Measurements.UsableAreaMm2);
                    waste = Math.Max(0, total - net - reusable.Value);
                }
            }
            rows.Add(new(layout.Number, layout.Placements.Length, total, usable, net,
                layout.Placements.IsEmpty ? 0 : (maxX - minX) * (maxY - minY), length, free,
                remnantCount, reusable, waste, code, remaining));
        }
        return rows.ToImmutable();
    }
}
