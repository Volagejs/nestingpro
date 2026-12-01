using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Topology;

namespace NestingPro.Geometry.Validation;

[Flags]
public enum SourceRestrictions { None = 0, Locked = 1, Bitmap = 2, Effect = 4, PowerClip = 8, InvalidGroup = 16 }

public enum ValidationCode
{
    Contour, EmptyRegion, DuplicateContourId, IncorrectBoundaryRole, SmallHole, Precision,
    LockedShape, Bitmap, UnsupportedEffect, PowerClip, InvalidGroup,
    UnknownPart, DuplicatePart, MissingPart, GeometryChanged, Rotation, Grain,
    Overlap, OutsideSheet, PartClearance, EdgeClearance, DuplicateCut, UnsafeToolpath, ToolpathSweepOverlap,
    LockedPosition, UnknownSheet, StockRestriction
}

public sealed record ValidationFinding(ValidationCode Code, Guid SubjectId, Guid? OtherId = null,
    GeometryIssueCode? ContourIssue = null);

public sealed record RegionValidation(ImmutableArray<ValidationFinding> Findings)
{
    public bool IsValid => Findings.IsEmpty;
}

public static class GeometryValidator
{
    public static RegionValidation Validate(Guid subjectId, PartGeometry geometry,
        double toleranceMm = 0.001, double minimumHoleWidthMm = 0.01,
        SourceRestrictions restrictions = SourceRestrictions.None, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        if (!double.IsFinite(toleranceMm) || toleranceMm < BezierFlattener.MinimumToleranceMm)
            throw new ArgumentOutOfRangeException(nameof(toleranceMm));
        if (!double.IsFinite(minimumHoleWidthMm) || minimumHoleWidthMm < 0)
            throw new ArgumentOutOfRangeException(nameof(minimumHoleWidthMm));

        var findings = ImmutableArray.CreateBuilder<ValidationFinding>();
        foreach ((SourceRestrictions restriction, ValidationCode code) in new[]
        {
            (SourceRestrictions.Locked, ValidationCode.LockedShape),
            (SourceRestrictions.Bitmap, ValidationCode.Bitmap),
            (SourceRestrictions.Effect, ValidationCode.UnsupportedEffect),
            (SourceRestrictions.PowerClip, ValidationCode.PowerClip),
            (SourceRestrictions.InvalidGroup, ValidationCode.InvalidGroup)
        })
        {
            if (restrictions.HasFlag(restriction))
                findings.Add(new(code, subjectId));
        }

        if (geometry.OuterContours.IsEmpty)
            findings.Add(new(ValidationCode.EmptyRegion, subjectId));
        Contour[] contours = geometry.OuterContours.Concat(geometry.InnerContours).ToArray();
        foreach (var duplicate in contours.GroupBy(contour => contour.Id).Where(group => group.Count() > 1))
            findings.Add(new(ValidationCode.DuplicateContourId, duplicate.Key));
        if (findings.Any(finding => finding.Code == ValidationCode.DuplicateContourId))
            return new RegionValidation(findings.ToImmutable());

        try
        {
            TopologyResult topology = Inspect(contours, geometry.FillRule, toleranceMm, cancellationToken);
            foreach (GeometryIssue issue in topology.Issues)
                findings.Add(new(ValidationCode.Contour, issue.ContourId, issue.OtherContourId, issue.Code));

            var expectedHoles = geometry.InnerContours.Select(contour => contour.Id).ToHashSet();
            foreach (TopologyBoundary boundary in topology.Boundaries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (expectedHoles.Contains(boundary.Source.Id) != (boundary.Role == BoundaryRole.Hole))
                    findings.Add(new(ValidationCode.IncorrectBoundaryRole, boundary.Source.Id, boundary.ParentId));

                if (boundary.Role != BoundaryRole.Hole || minimumHoleWidthMm == 0)
                    continue;
                ImmutableArray<PointMm> polygon = BezierFlattener.Flatten(boundary.Source, toleranceMm, cancellationToken);
                double width = polygon.Max(point => point.X) - polygon.Min(point => point.X);
                double height = polygon.Max(point => point.Y) - polygon.Min(point => point.Y);
                if (Math.Min(width, height) < minimumHoleWidthMm ||
                    Math.Abs(PolygonOperations.SignedArea(polygon)) < minimumHoleWidthMm * minimumHoleWidthMm)
                    findings.Add(new(ValidationCode.SmallHole, boundary.Source.Id, boundary.ParentId));
            }
        }
        catch (Exception error) when (error is InvalidOperationException or OverflowException)
        {
            findings.Add(new(ValidationCode.Precision, subjectId));
        }

        return new RegionValidation(findings.ToImmutable());
    }

    // Inspect open toolpaths in addition to the fill topology of closed boundaries.
    public static TopologyResult Inspect(IEnumerable<Contour> contours, ContourFillRule fillRule,
        double toleranceMm, CancellationToken cancellationToken = default)
    {
        Contour[] input = contours.ToArray();
        TopologyResult result = ContourTopology.Analyze(input, fillRule, toleranceMm, cancellationToken);
        var findings = result.Issues.ToBuilder();
        if (input.Any(contour => !contour.IsClosed))
            InspectOpenEdges(input, toleranceMm, findings, cancellationToken);
        return result with { Issues = findings.ToImmutable() };
    }

    private static void InspectOpenEdges(Contour[] contours, double toleranceMm,
        ImmutableArray<GeometryIssue>.Builder findings, CancellationToken token)
    {
        var edges = new List<GridEdge>();
        for (int pathIndex = 0; pathIndex < contours.Length; pathIndex++)
        {
            token.ThrowIfCancellationRequested();
            Contour contour = contours[pathIndex];
            var path = BezierFlattener.Flatten(contour, toleranceMm, token).Select(PolygonGrid.ToGrid).ToArray();
            if (!contour.IsClosed && path.Distinct().Count() != path.Length)
                findings.Add(new(GeometryIssueCode.RepeatedVertex, contour.Id));

            for (int i = 1; i < path.Length; i++)
            {
                if (path[i - 1] != path[i])
                    edges.Add(new GridEdge(pathIndex, i - 1, contour.IsClosed ? path.Length - 1 : int.MaxValue,
                        path[i - 1], path[i]));
                else if (!contour.IsClosed)
                    findings.Add(new(GeometryIssueCode.ZeroLengthEdge, contour.Id));
            }
        }

        var reported = new HashSet<(GeometryIssueCode Code, int First, int Second)>();
        GridEdge[] ordered = edges.OrderBy(edge => edge.Bounds.Left).ToArray();
        for (int i = 0; i < ordered.Length; i++)
        {
            GridEdge a = ordered[i];
            for (int j = i + 1; j < ordered.Length && ordered[j].Bounds.Left <= a.Bounds.Right; j++)
            {
                token.ThrowIfCancellationRequested();
                GridEdge b = ordered[j];
                if (contours[a.Path].IsClosed && contours[b.Path].IsClosed)
                    continue;
                if (b.Bounds.Bottom > a.Bounds.Top || a.Bounds.Bottom > b.Bounds.Top)
                    continue;
                EdgeContact contact = a.Contact(b);
                if (contact == EdgeContact.None || (contact == EdgeContact.Touch && a.IsAdjacent(b)))
                    continue;

                GeometryIssueCode code = contact switch
                {
                    EdgeContact.Overlap => GeometryIssueCode.OverlappingEdges,
                    _ when a.Path == b.Path => GeometryIssueCode.SelfIntersection,
                    EdgeContact.Cross => GeometryIssueCode.CrossingContours,
                    _ => GeometryIssueCode.TouchingContours
                };
                int first = Math.Min(a.Path, b.Path);
                int second = Math.Max(a.Path, b.Path);
                if (reported.Add((code, first, second)))
                    findings.Add(new(code, contours[first].Id, first == second ? null : contours[second].Id));
            }
        }
    }
}
