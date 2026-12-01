using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;

namespace NestingPro.Geometry.Validation;

public sealed record CutPartSpec(Guid Id, PartGeometry Geometry, ImmutableArray<double> AllowedAngles,
    double? GrainDegrees = null, ImmutableArray<Contour> Toolpaths = default, double ToolRadiusMm = 0,
    double? ApproximationMm = null, bool IsObstacle = false);

public sealed record CutPlacement(Guid Id, RigidTransform Transform, PartGeometry? ReportedGeometry = null);
public sealed record SheetValidationOptions(double MinimumPartGapMm, double EdgePaddingMm,
    double FlatteningToleranceMm = 0.001, double? SheetGrainDegrees = null, bool AllowCommonLine = false,
    bool AllowInside = true);

public static class PlacementValidation
{
    public static RegionValidation Validate(PartGeometry sheet, IEnumerable<CutPartSpec> expected,
        IEnumerable<CutPlacement> placements, SheetValidationOptions options, CancellationToken token = default)
    {
        RequireDistance(options.MinimumPartGapMm);
        RequireDistance(options.EdgePaddingMm);
        var findings = ImmutableArray.CreateBuilder<ValidationFinding>();
        RegionValidation sheetValidation = GeometryValidator.Validate(Guid.Empty, sheet, options.FlatteningToleranceMm,
            cancellationToken: token);
        findings.AddRange(sheetValidation.Findings);
        if (!sheetValidation.IsValid)
            return new RegionValidation(findings.ToImmutable());

        double tolerance = options.FlatteningToleranceMm;
        Region container = CreateRegion(sheet, default, tolerance, token);
        var expectedParts = expected.ToDictionary(part => part.Id);
        var seen = new HashSet<Guid>();
        var parts = new List<(CutPartSpec Spec, Region Shape, RigidTransform Transform)>();
        foreach (CutPlacement placement in placements)
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(placement.Id))
            {
                findings.Add(new(ValidationCode.DuplicatePart, placement.Id));
                continue;
            }
            if (!expectedParts.TryGetValue(placement.Id, out CutPartSpec? spec))
            {
                findings.Add(new(ValidationCode.UnknownPart, placement.Id));
                continue;
            }

            double degrees = placement.Transform.RotationDegrees;
            if (!double.IsFinite(degrees))
            {
                findings.Add(new(ValidationCode.Rotation, placement.Id));
                continue;
            }
            if (spec.AllowedAngles.IsDefaultOrEmpty ? !NearAngle(0, degrees, 360)
                : !spec.AllowedAngles.Any(angle => NearAngle(angle, degrees, 360)))
                findings.Add(new(ValidationCode.Rotation, placement.Id));
            if (spec.GrainDegrees is double grain && (options.SheetGrainDegrees is not double sheetGrain ||
                !NearAngle(grain + degrees, sheetGrain, 180)))
                findings.Add(new(ValidationCode.Grain, placement.Id));

            if (!spec.Toolpaths.IsDefaultOrEmpty && (!double.IsFinite(spec.ToolRadiusMm) ||
                spec.ToolRadiusMm is < 0 or > PointMm.CoordinateLimit))
            {
                findings.Add(new(ValidationCode.UnsafeToolpath, spec.Id));
                continue;
            }
            double partTolerance = Math.Min(tolerance, spec.ApproximationMm ?? tolerance);
            if (!double.IsFinite(partTolerance) || partTolerance < BezierFlattener.MinimumToleranceMm)
            {
                findings.Add(new(ValidationCode.Precision, spec.Id));
                continue;
            }
            RegionValidation validation = GeometryValidator.Validate(spec.Id, spec.Geometry, partTolerance, cancellationToken: token);
            findings.AddRange(validation.Findings);
            if (!validation.IsValid)
                continue;
            try
            {
                if (placement.ReportedGeometry is PartGeometry observed &&
                    !SameGeometry(spec.Geometry, observed, placement.Transform))
                    findings.Add(new(ValidationCode.GeometryChanged, spec.Id));
                Region region = CreateRegion(spec.Geometry, placement.Transform, partTolerance, token);
                if (HasArea(PolygonOperation.Difference, region, container))
                    findings.Add(new(ValidationCode.OutsideSheet, spec.Id));
                else if (TooClose(region, container, options.EdgePaddingMm, token))
                    findings.Add(new(ValidationCode.EdgeClearance, spec.Id));
                parts.Add((spec, region, placement.Transform));
            }
            catch (Exception error) when (error is ArgumentOutOfRangeException or InvalidOperationException or OverflowException)
            {
                findings.Add(new(ValidationCode.Precision, spec.Id));
            }
        }

        foreach (Guid missing in expectedParts.Keys.Where(id => !seen.Contains(id)))
            findings.Add(new(ValidationCode.MissingPart, missing));

        var traces = new List<ToolTrace>();
        for (int i = 0; i < parts.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var a = parts[i];
            for (int j = i + 1; j < parts.Count; j++)
            {
                token.ThrowIfCancellationRequested();
                var b = parts[j];
                double gap = options.MinimumPartGapMm + a.Shape.ErrorMm + b.Shape.ErrorMm;
                if (!a.Shape.Bounds.IsNear(b.Shape.Bounds, gap))
                    continue;
                if (HasArea(PolygonOperation.Intersection, a.Shape, b.Shape))
                    findings.Add(new(ValidationCode.Overlap, a.Spec.Id, b.Spec.Id));
                else if (!options.AllowInside && (!a.Spec.Geometry.InnerContours.IsEmpty || !b.Spec.Geometry.InnerContours.IsEmpty) &&
                    !PolygonOperations.Combine(PolygonOperation.Intersection, a.Shape.Exteriors, b.Shape.Exteriors,
                        ContourFillRule.NonZero).IsEmpty)
                    findings.Add(new(ValidationCode.Overlap, a.Spec.Id, b.Spec.Id));
                else if (TooClose(a.Shape, b.Shape, options.MinimumPartGapMm, token))
                    findings.Add(new(ValidationCode.PartClearance, a.Spec.Id, b.Spec.Id));
                if (!options.AllowCommonLine && a.Shape.ErrorMm == 0 && b.Shape.ErrorMm == 0 &&
                    SharesCut(a.Shape, b.Shape, token))
                    findings.Add(new(ValidationCode.DuplicateCut, a.Spec.Id, b.Spec.Id));
            }

            if (a.Spec.Toolpaths.IsDefaultOrEmpty)
                continue;
            RequireDistance(a.Spec.ToolRadiusMm);
            foreach (Contour path in a.Spec.Toolpaths)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    double pathTolerance = Math.Min(tolerance, a.Spec.ApproximationMm ?? tolerance);
                    PointMm[] line = BezierFlattener.Flatten(path, pathTolerance, token)
                        .Select(a.Transform.Apply).ToArray();
                    GridEdge[] edges = Edges(line).ToArray();
                    double margin = a.Spec.ToolRadiusMm + (path.Segments.Any(s => s is CubicBezier) ? pathTolerance : 0);
                    double padding = options.EdgePaddingMm + margin + container.ErrorMm;
                    bool unsafePath = !InMaterial(container, line[0]) || !InMaterial(container, line[^1]) ||
                        PathsTooClose(edges, container.Edges, padding + 2 / PolygonGrid.Scale, token);
                    unsafePath |= parts.Where(other => other.Spec.Id != a.Spec.Id).Any(other =>
                        InMaterial(other.Shape, line[0]) || InMaterial(other.Shape, line[^1]) ||
                        PathsTooClose(edges, other.Shape.Edges, margin + options.MinimumPartGapMm + other.Shape.ErrorMm +
                            2 / PolygonGrid.Scale, token));
                    if (unsafePath)
                        findings.Add(new(ValidationCode.UnsafeToolpath, a.Spec.Id, path.Id));
                    traces.Add(new(a.Spec.Id, path.Id, edges, Bounds(edges), margin));
                }
                catch (Exception error) when (error is ArgumentOutOfRangeException or InvalidOperationException or OverflowException)
                {
                    findings.Add(new(ValidationCode.Precision, a.Spec.Id, path.Id));
                }
            }
        }

        CheckToolTraces(traces, findings, token);
        return new RegionValidation(findings.ToImmutable());
    }

    private static void CheckToolTraces(List<ToolTrace> traces, ImmutableArray<ValidationFinding>.Builder findings,
        CancellationToken token)
    {
        var collisions = new HashSet<(Guid First, Guid Second)>();
        for (int i = 0; i < traces.Count; i++)
        for (int j = i + 1; j < traces.Count; j++)
        {
            token.ThrowIfCancellationRequested();
            ToolTrace a = traces[i], b = traces[j];
            if (a.PartId == b.PartId)
            {
                // Companion paths may meet at their vector endpoints. A shared
                // interval would traverse the same cut twice.
                if (a.Bounds.IsNear(b.Bounds, 0) && AnyEdge(a.Edges, b.Edges, 0,
                    (left, right) => left.Contact(right) == EdgeContact.Overlap, token))
                    findings.Add(new(ValidationCode.DuplicateCut, a.PathId, b.PathId));
                continue;
            }

            double required = a.MarginMm + b.MarginMm + 2 / PolygonGrid.Scale;
            if (a.Bounds.IsNear(b.Bounds, required) && !collisions.Contains((a.PartId, b.PartId)) &&
                PathsTooClose(a.Edges, b.Edges, required, token))
            {
                collisions.Add((a.PartId, b.PartId));
                findings.Add(new(ValidationCode.ToolpathSweepOverlap, a.PartId, b.PartId));
            }
        }
    }

    private static Region CreateRegion(PartGeometry geometry, RigidTransform transform, double tolerance,
        CancellationToken token)
    {
        Contour[] contours = geometry.OuterContours.Concat(geometry.InnerContours).ToArray();
        double error = 0;
        var raw = new List<IReadOnlyList<PointMm>>();
        foreach (Contour contour in contours)
        {
            double rounding = 0;
            PointMm[] polygon = BezierFlattener.Flatten(contour, tolerance, token)
                .Select(transform.Apply).ToArray();
            foreach (PointMm point in polygon)
                rounding = Math.Max(rounding, PolygonGrid.QuantizationError(point, PolygonGrid.ToGrid(point)));

            error = Math.Max(error, rounding + (contour.Segments.Any(segment => segment is CubicBezier) ? tolerance : 0));
            raw.Add(polygon);
        }

        var normalized = PolygonOperations.Combine(PolygonOperation.Union, raw, [], geometry.FillRule);
        if (normalized.IsEmpty)
            throw new InvalidOperationException("Region disappeared on the calculation grid.");

        IReadOnlyList<PointMm>[] boundaries = normalized.Select(path => (IReadOnlyList<PointMm>)path).ToArray();
        GridEdge[] edges = boundaries.SelectMany(path => Edges(path.Append(path[0]))).ToArray();
        return new Region(boundaries, edges, Bounds(edges), error);
    }

    private static bool SameGeometry(PartGeometry source, PartGeometry observed, RigidTransform transform)
    {
        return source.FillRule == observed.FillRule && Match(source.OuterContours, observed.OuterContours) &&
            Match(source.InnerContours, observed.InnerContours);

        bool Match(ImmutableArray<Contour> original, ImmutableArray<Contour> reported)
        {
            if (original.Length != reported.Length)
                return false;
            Dictionary<Guid, Contour> byId = reported.GroupBy(contour => contour.Id)
                .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());
            foreach (Contour from in original)
            {
                if (!byId.TryGetValue(from.Id, out Contour? to) ||
                    from.IsClosed != to.IsClosed || from.Segments.Length != to.Segments.Length)
                    return false;
                for (int i = 0; i < from.Segments.Length; i++)
                {
                    CurveSegment a = from.Segments[i];
                    CurveSegment b = to.Segments[i];
                    if (a.GetType() != b.GetType() || !Near(a.Start, b.Start) || !Near(a.End, b.End))
                        return false;
                    if (a is CubicBezier u && b is CubicBezier v &&
                        (!Near(u.Control1, v.Control1) || !Near(u.Control2, v.Control2)))
                        return false;
                }
            }
            return true;
        }

        bool Near(PointMm original, PointMm reported)
        {
            PointMm expected = transform.Apply(original);
            return double.Hypot(expected.X - reported.X, expected.Y - reported.Y) <= 1e-7;
        }
    }

    private static IEnumerable<GridEdge> Edges(IEnumerable<PointMm> points)
    {
        using var iterator = points.GetEnumerator();
        if (!iterator.MoveNext())
            yield break;
        Point64 previous = PolygonGrid.ToGrid(iterator.Current);
        while (iterator.MoveNext())
        {
            Point64 next = PolygonGrid.ToGrid(iterator.Current);
            yield return new GridEdge(0, 0, int.MaxValue, previous, next);
            previous = next;
        }
    }

    private static bool HasArea(PolygonOperation operation, Region subject, Region clip) =>
        PolygonOperations.Combine(operation, subject.Boundaries, clip.Boundaries, ContourFillRule.NonZero)
            .Any(path => PolygonOperations.SignedArea(path) != 0);

    private static bool InMaterial(Region region, PointMm point) =>
        region.Boundaries.Count(path => PolygonOperations.Locate(point, path) != PolygonLocation.Outside) % 2 == 1;

    private static bool SharesCut(Region a, Region b, CancellationToken token) =>
        AnyEdge(a.Edges, b.Edges, 0, (left, right) => left.Contact(right) == EdgeContact.Overlap, token);

    private static bool TooClose(Region a, Region b, double margin, CancellationToken token)
    {
        double required = margin + a.ErrorMm + b.ErrorMm;
        return required > 0 && AnyEdge(a.Edges, b.Edges, required,
            (left, right) => DistanceSquared(left, right) + 1e-18 < required * required, token);
    }

    private static GridBounds Bounds(IEnumerable<GridEdge> edges) =>
        edges.Select(edge => edge.Bounds).Aggregate((a, b) => a.Union(b));

    private static bool PathsTooClose(GridEdge[] a, GridEdge[] b, double margin, CancellationToken token) =>
        AnyEdge(a, b, margin, (left, right) => DistanceSquared(left, right) <= margin * margin, token);

    private static bool AnyEdge(IEnumerable<GridEdge> left, GridEdge[] right, double margin,
        Func<GridEdge, GridEdge, bool> predicate, CancellationToken token)
    {
        foreach (GridEdge a in left)
        foreach (GridEdge b in right)
        {
            token.ThrowIfCancellationRequested();
            if (a.Bounds.IsNear(b.Bounds, margin) && predicate(a, b))
                return true;
        }

        return false;
    }

    private static double DistanceSquared(GridEdge a, GridEdge b)
    {
        if (a.Bounds.IsNear(b.Bounds, 0) && a.Contact(b) != EdgeContact.None)
            return 0;

        // Subtract grid points before converting to doubles, so the measured gap
        // does not change with the absolute position of the two edges.
        double gridDistance = Math.Min(Math.Min(PointDistance(a.A, b), PointDistance(a.B, b)),
            Math.Min(PointDistance(b.A, a), PointDistance(b.B, a)));
        return gridDistance / ((double)PolygonGrid.Scale * PolygonGrid.Scale);

        static double PointDistance(Point64 point, GridEdge edge)
        {
            double x = point.X - edge.A.X, y = point.Y - edge.A.Y;
            double dx = edge.B.X - edge.A.X, dy = edge.B.Y - edge.A.Y;
            double lengthSquared = dx * dx + dy * dy;
            if (lengthSquared == 0)
                return x * x + y * y;
            double t = Math.Clamp((x * dx + y * dy) / lengthSquared, 0, 1);
            x -= t * dx;
            y -= t * dy;
            return x * x + y * y;
        }
    }

    private static bool NearAngle(double first, double second, double modulus) =>
        Math.Abs(Math.IEEERemainder(first - second, modulus)) <= 1e-8;

    private static void RequireDistance(double value)
    {
        if (!double.IsFinite(value) || value < 0 || value > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(value));
    }

    private sealed record Region(IReadOnlyList<PointMm>[] Boundaries, GridEdge[] Edges, GridBounds Bounds, double ErrorMm)
    {
        public IEnumerable<IReadOnlyList<PointMm>> Exteriors => Boundaries.Where(path => PolygonOperations.SignedArea(path) > 0);
    }
    private sealed record ToolTrace(Guid PartId, Guid PathId, GridEdge[] Edges, GridBounds Bounds, double MarginMm);
}
