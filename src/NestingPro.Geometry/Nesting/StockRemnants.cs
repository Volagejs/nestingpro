using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public sealed record GeneratedRemnant(Guid SourceSheetId, StockEntry Entry);

internal static class StockRemnants
{
    public static void Collect(MultiSheetLayout layout, StockSheet source, IReadOnlyDictionary<Guid, NestingPart> parts,
        TrueShapeOptions options, double minimumArea, ImmutableArray<GeneratedRemnant>.Builder output,
        ImmutableArray<ValidationFinding>.Builder findings, CancellationToken token)
    {
        double tolerance = options.ToleranceMm;
        double arcTolerance = Math.Max(1, tolerance * PolygonGrid.Scale / 4);
        try
        {
            Footprint sheet = NestingPolygons.Prepare(source.Geometry, default, tolerance, token);
            Paths64 safeMaterial = NestingPolygons.Offset(sheet.Paths, -Clearance(sheet.ErrorMm), arcTolerance, token);
            if (safeMaterial.Count == 0)
                return;

            var cuts = new Paths64();
            long vertices = 0;
            foreach (CutPlacement placement in layout.Placements.Concat(layout.Obstacles))
            {
                token.ThrowIfCancellationRequested();
                CutPartSpec spec = parts[placement.Id].Spec;
                Footprint used = NestingPolygons.Prepare(spec.Geometry, placement.Transform,
                    Math.Min(tolerance, NestingObjects.Tolerance(spec, tolerance)), token, spec);
                // The nominal perimeter can still be cut when explicit toolpaths only describe lead-ins.
                Paths64 removed = NestingPolygons.Offset(used.Paths,
                    Clearance(used.ErrorMm + spec.ToolRadiusMm), arcTolerance, token);
                vertices += removed.Sum(path => (long)path.Count);
                if (vertices > NestingPolygons.MaxVertices)
                    throw new NestingLimitException("The remnant cut polygons exceed the vertex budget.");
                cuts.AddRange(removed);
            }

            PolyTree64 tree = NestingPolygons.ClipTree(ClipType.Difference, safeMaterial, cuts, token);
            foreach (Paths64 rings in NestingPolygons.ConnectedComponents(tree, token))
            {
                if (StockGeometry.Area(rings) < minimumArea)
                    continue;

                Guid id = Guid.NewGuid();
                var material = new PartGeometry([ContourFrom(rings[0], token)],
                    rings.Skip(1).Select(ring => ContourFrom(ring, token)).ToImmutableArray(), ContourFillRule.NonZero);
                var item = new StockSheet(id, $"R-{id:N}", StockSheetKind.Remnant, material, 1,
                    source.Material, source.GrainDegrees, source.Id);
                try
                {
                    output.Add(new(layout.Sheet.Id, StockGeometry.Inspect(item, token: token)));
                }
                catch (ArgumentException)
                {
                    // Touching cuts or narrow holes can leave a region unfit for further nesting.
                    findings.Add(new(ValidationCode.Precision, layout.Sheet.Id));
                }
            }
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentOutOfRangeException or OverflowException)
        {
            findings.Add(new(ValidationCode.Precision, layout.Sheet.Id));
        }

        long Clearance(double errorMm) => errorMm == 0 ? 0
            : NestingPolygons.Margin(errorMm) + (long)Math.Ceiling(arcTolerance) + 1;
    }

    private static Contour ContourFrom(Path64 path, CancellationToken token)
    {
        var segments = ImmutableArray.CreateBuilder<CurveSegment>(path.Count);
        PointMm prior = PolygonGrid.FromGrid(path[^1]);
        foreach (Point64 vertex in path)
        {
            token.ThrowIfCancellationRequested();
            PointMm point = PolygonGrid.FromGrid(vertex);
            segments.Add(new LineSegment(prior, point));
            prior = point;
        }
        return new Contour(Guid.NewGuid(), true, segments.MoveToImmutable());
    }
}
