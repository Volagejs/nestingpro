using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public enum StockSheetKind { Standard, Remnant }
public enum StockSelection { RemnantsOnly, RemnantsThenStandard, StandardOnly }
public enum NestingObjectRole { Part, Container, Excluded }

public sealed record StockMaterial(string? MaterialType = null, double? ThicknessMm = null,
    string? Color = null, string? Layer = null);

public sealed record StockSheet(Guid Id, string StockCode, StockSheetKind Kind, PartGeometry Geometry, int Quantity,
    StockMaterial? Material = null, double? GrainDegrees = null, Guid? ParentStockId = null)
{
    public static StockSheet Rectangle(Guid id, string code, SheetSize size, int quantity, StockMaterial? material = null,
        double? grainDegrees = null)
    {
        BoundsMm bounds = size.UsableBounds(default, default);
        var a = bounds.Minimum;
        var b = new PointMm(bounds.Maximum.X, a.Y);
        var c = bounds.Maximum;
        var d = new PointMm(a.X, c.Y);
        var outer = new Contour(Guid.NewGuid(), true,
            [new LineSegment(a, b), new LineSegment(b, c), new LineSegment(c, d), new LineSegment(d, a)]);
        return new(id, code, StockSheetKind.Standard, new([outer], [], ContourFillRule.EvenOdd), quantity, material, grainDegrees);
    }
}

public sealed record StockMeasurements(BoundsMm Bounds, double UsableAreaMm2)
{
    public double WidthMm => Bounds.Maximum.X - Bounds.Minimum.X;
    public double HeightMm => Bounds.Maximum.Y - Bounds.Minimum.Y;
}

public sealed record StockEntry(StockSheet Sheet, StockMeasurements Measurements);

public sealed class StockSnapshot
{
    internal StockSnapshot(Guid inventoryId, long revision, ImmutableArray<StockEntry> entries)
    {
        InventoryId = inventoryId;
        Revision = revision;
        Entries = entries;
    }

    public Guid InventoryId { get; }
    public long Revision { get; }
    public ImmutableArray<StockEntry> Entries { get; }
}

internal static class StockGeometry
{
    public const double InspectionToleranceMm = 0.001;

    public static StockEntry Inspect(StockSheet sheet, double tolerance = InspectionToleranceMm, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (sheet.Id == Guid.Empty || string.IsNullOrWhiteSpace(sheet.StockCode) || !Enum.IsDefined(sheet.Kind) ||
            sheet.Quantity < 0 || sheet.ParentStockId == Guid.Empty || sheet.ParentStockId == sheet.Id ||
            sheet.GrainDegrees is double grain && !double.IsFinite(grain))
            throw new ArgumentException("Invalid stock identifier, code, kind, quantity, lineage, or grain direction.", nameof(sheet));
        ValidateMaterial(sheet.Material);
        PartGeometry geometry = sheet.Geometry;
        if (geometry is null || geometry.OuterContours.IsDefaultOrEmpty || geometry.OuterContours.Length != 1 ||
            geometry.InnerContours.IsDefault || geometry.OuterContours.Any(c => c is null) ||
            geometry.InnerContours.Any(c => c is null) || !Enum.IsDefined(geometry.FillRule))
            throw new ArgumentException("Each physical sheet requires one exterior and explicit hole contours.", nameof(sheet));

        RegionValidation validation = GeometryValidator.Validate(sheet.Id, geometry, tolerance, cancellationToken: token);
        if (!validation.IsValid)
            throw new ArgumentException($"Invalid stock boundary for '{sheet.StockCode}': {string.Join(", ", validation.Findings)}", nameof(sheet));
        Footprint material = NestingPolygons.Prepare(geometry, default, tolerance, token);
        return new StockEntry(sheet with { StockCode = sheet.StockCode.Trim() },
            new StockMeasurements(CurveBounds.Of(geometry, token), Area(material.Paths)));
    }

    public static void ValidateMaterial(StockMaterial? material)
    {
        if (material?.ThicknessMm is double thickness && (!double.IsFinite(thickness) || thickness <= 0))
            throw new ArgumentOutOfRangeException(nameof(material), "Stock thickness must be positive and finite.");
    }

    public static double Area(Paths64 paths)
    {
        Int128 twiceArea = 0;
        foreach (Path64 path in paths)
            twiceArea += PolygonGrid.SignedTwiceArea(path);
        return (double)twiceArea / (2 * PolygonGrid.Scale * PolygonGrid.Scale);
    }
}
