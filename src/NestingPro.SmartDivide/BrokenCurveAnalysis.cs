using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Topology;

namespace NestingPro.SmartDivide;

public sealed record SeparatedContour(uint SourceShapeId, Contour Contour, SourceAppearance Appearance);
public sealed record RepairCandidate(SeparatedContour Outline, SeparatedContour PotentialHole, bool AppearanceDiffers);
public sealed record RepairAnalysis(ImmutableArray<RepairCandidate> Candidates, ImmutableArray<GeometryIssue> Issues);

public static class BrokenCurveAnalysis
{
    public static RepairAnalysis Analyze(
        IEnumerable<SeparatedContour> selectedContours, double toleranceMm = 0.01,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selectedContours);
        var selection = new Dictionary<Guid, SeparatedContour>();
        var sourceIds = new HashSet<uint>();
        foreach (SeparatedContour item in selectedContours)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!sourceIds.Add(item.SourceShapeId))
                throw new ArgumentException("Each previously separated shape must provide one contour.", nameof(selectedContours));
            selection.Add(item.Contour.Id, item);
        }

        // Even-Odd suggests possible relationships across separate sources. Containment
        // alone cannot establish the original fill rule or prove a hole was intended.
        TopologyResult topology = ContourTopology.Analyze(
            selection.Values.Select(item => item.Contour), ContourFillRule.EvenOdd, toleranceMm, cancellationToken);

        var candidates = ImmutableArray.CreateBuilder<RepairCandidate>();
        foreach (TopologyBoundary boundary in topology.Boundaries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (boundary.Role != BoundaryRole.Hole || boundary.ParentId is not Guid parent)
                continue;

            SeparatedContour outline = selection[parent];
            SeparatedContour hole = selection[boundary.Source.Id];
            candidates.Add(new RepairCandidate(outline, hole, outline.Appearance != hole.Appearance));
        }
        return new RepairAnalysis(candidates.ToImmutable(), topology.Issues);
    }
}
