using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Validation;

namespace NestingPro.TestData;

internal static class SyntheticDrawings
{
    public static MultiSheetPart[] Parts(int count, bool repeatedContour = false) => Enumerable.Range(0, count).Select(index =>
    {
        PartGeometry geometry = repeatedContour ? Component(0) with { InnerContours = [] } : Component(index % 3);
        return new MultiSheetPart(new NestingPart(new CutPartSpec(Id(1, index), geometry, repeatedContour ? [0] : [0, 90])));
    }).ToArray();

    // Irregular profiles with varied sizes and two holes. One profile uses an original cubic.
    public static PartGeometry Component(int variant)
    {
        double width = 14 + variant, height = 10 + variant;
        PointMm a = new(0, 0), b = new(width, 0), c = new(width, 4);
        PointMm d = new(width - 3, 4), e = new(width - 3, height), f = new(0, height);
        CurveSegment top = variant == 2 ? new CubicBezier(e, new(8, height + 2), new(3, height + 2), f)
            : new LineSegment(e, f);
        var outer = new Contour(Id(2, variant), true,
            [new LineSegment(a, b), new LineSegment(b, c), new LineSegment(c, d),
                new LineSegment(d, e), top, new LineSegment(f, a)]);
        return new([outer], [Box(Id(3, variant), 2, 2, 5, 4), Box(Id(4, variant), 6, 6, 8, 8)], ContourFillRule.EvenOdd);
    }

    public static Contour[] Compound(int count) => Enumerable.Range(0, count).Select(index =>
    {
        int glyph = index / 3, role = index % 3;
        double x = glyph % 61 * 30, y = glyph / 61 * 30;
        return role switch
        {
            0 => Box(Id(5, index), x, y, x + 18, y + 24),
            1 => Box(Id(5, index), x + 3, y + 3, x + 15, y + 9),
            _ => Box(Id(5, index), x + 3, y + 13, x + 15, y + 21)
        };
    }).ToArray();

    public static StockSnapshot Stock(int objectCount, bool smallSheets)
    {
        var library = new SheetStockLibrary();
        // True Shape uses a practical small-sheet workload and exercises inventory turnover at each scale.
        SheetSize dimensions = smallSheets ? new(60, 29) : new(430, 310);
        return library.Set(StockSheet.Rectangle(Id(6, 0), "Synthetic sheet", dimensions,
            (objectCount + (smallSheets ? 3 : 199)) / (smallSheets ? 4 : 200) + 1));
    }

    public static TrueShapeOptions Clearance { get; } = new(MinimumGapMm: 2, EdgePaddingMm: 3, ToleranceMm: 0.02);
    public static TrueShapeOptions RepeatedClearance { get; } = Clearance with { MaximumCandidatesPerRotation = 256 };

    public static Contour Box(Guid id, double x0, double y0, double x1, double y1)
    {
        PointMm a = new(x0, y0), b = new(x1, y0), c = new(x1, y1), d = new(x0, y1);
        return new(id, true, [new LineSegment(a, b), new LineSegment(b, c), new LineSegment(c, d), new LineSegment(d, a)]);
    }

    private static Guid Id(short kind, int index) => new(index, kind, 1, new byte[8]);
}
