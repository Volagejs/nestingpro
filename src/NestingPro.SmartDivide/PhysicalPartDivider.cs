using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Topology;

namespace NestingPro.SmartDivide;

public sealed record PhysicalPartDivision(
    ImmutableArray<PartGeometry> Parts, ImmutableArray<Contour> UnchangedOpenContours,
    ImmutableArray<GeometryIssue> Issues)
{
    public bool CanDivide => Issues.All(issue => issue.Code == GeometryIssueCode.OpenContour);
}

public static class PhysicalPartDivider
{
    public static PhysicalPartDivision Divide(
        IEnumerable<Contour> sourceShapeContours, ContourFillRule fillRule,
        double toleranceMm = 0.01, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceShapeContours);
        Contour[] contours = sourceShapeContours.ToArray();
        TopologyResult topology = ContourTopology.Analyze(contours, fillRule, toleranceMm, cancellationToken);
        if (topology.Issues.Any(issue => issue.Code != GeometryIssueCode.OpenContour))
            return new PhysicalPartDivision([], contours.Where(contour => !contour.IsClosed).ToImmutableArray(),
                topology.Issues);

        ILookup<Guid?, Contour> holesByOwner = topology.Boundaries
            .Where(boundary => boundary.Role == BoundaryRole.Hole)
            .ToLookup(boundary => boundary.ParentId, boundary => boundary.Source);

        var parts = ImmutableArray.CreateBuilder<PartGeometry>();
        foreach (TopologyBoundary boundary in topology.Boundaries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (boundary.Role == BoundaryRole.Outer)
                parts.Add(new PartGeometry([boundary.Source], holesByOwner[boundary.Source.Id].ToImmutableArray(),
                    fillRule));
        }

        return new PhysicalPartDivision(parts.ToImmutable(), contours.Where(contour => !contour.IsClosed).ToImmutableArray(),
            topology.Issues);
    }
}
