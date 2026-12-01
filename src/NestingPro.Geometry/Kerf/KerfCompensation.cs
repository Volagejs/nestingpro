using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Kerf;

public abstract record KerfTool
{
    private KerfTool() { }

    public sealed record Laser(double KerfWidthMm) : KerfTool;
    public sealed record Cnc(double ToolDiameterMm) : KerfTool;
}

// Inside/Outside are relative to each loop. Automatic cuts on the waste side of material.
public enum KerfSide { AutomaticByTopology, Inside, Outside, Center }

public sealed record KerfSettings(KerfTool Tool, KerfSide Side = KerfSide.AutomaticByTopology,
    double ToleranceMm = 0.01);

public enum KerfProblem
{
    InvalidNominalGeometry, BoundaryVanished, BoundarySplit, InvalidOffsetGeometry, TopologyChanged, PrecisionLimit
}

public sealed record KerfFinding(KerfProblem Code, Guid? ContourId = null, ValidationFinding? SourceFinding = null);

// Separate from PartGeometry, so an offset cannot accidentally be supplied as a second nominal input.
public sealed record KerfCenterGeometry(
    ImmutableArray<Contour> OuterContours, ImmutableArray<Contour> InnerContours, ContourFillRule FillRule);

public sealed class KerfResult
{
    internal KerfResult(PartGeometry nominal, KerfCenterGeometry? compensated, ImmutableArray<KerfFinding> findings,
        KerfSettings settings, double radiusMm)
    {
        NominalGeometry = nominal;
        CompensatedGeometry = compensated;
        Findings = findings;
        Settings = settings;
        ToolRadiusMm = radiusMm;
    }

    public PartGeometry NominalGeometry { get; }
    public KerfCenterGeometry? CompensatedGeometry { get; }
    public ImmutableArray<KerfFinding> Findings { get; }
    public KerfSettings Settings { get; }
    public double ToolRadiusMm { get; }
    public bool IsValid => CompensatedGeometry is not null && Findings.IsEmpty;
    public ImmutableArray<Contour> ToolCenterPaths => CompensatedGeometry is null
        ? []
        : CompensatedGeometry.OuterContours.AddRange(CompensatedGeometry.InnerContours);

    public KerfResult Recalculate(KerfSettings settings, CancellationToken token = default) =>
        KerfCompensation.Apply(NominalGeometry, settings, token);

    public CutPartSpec ToPlacementSpec(Guid id, ImmutableArray<double> allowedAngles = default, double? grainDegrees = null)
    {
        RequireValid();
        return new CutPartSpec(id, NominalGeometry, allowedAngles, grainDegrees, ToolCenterPaths, ToolRadiusMm);
    }

    // Conservative polygon envelope for calculations. The controller follows ToolCenterPaths.
    public ImmutableArray<ImmutableArray<PointMm>> GetSweptArea(CancellationToken token = default)
    {
        RequireValid();
        double tolerance = Math.Max(BezierFlattener.MinimumToleranceMm, Settings.ToleranceMm / 4);
        double paddedRadius = ToolRadiusMm + 2 * tolerance + 2 / PolygonGrid.Scale;
        var paths = new Paths64();
        double estimatedVertices = 0;
        foreach (Contour center in ToolCenterPaths)
        {
            token.ThrowIfCancellationRequested();
            var points = BezierFlattener.Flatten(center, tolerance, token);
            // A closed stroke has an inner and outer side.
            estimatedVertices += 2 * KerfPolygonBudget.Estimate(points, paddedRadius, tolerance, token);
            if (estimatedVertices > BezierFlattener.DefaultVertexLimit)
                throw new InvalidOperationException("The swept-area envelope exceeds the calculation vertex limit.");
            paths.Add(PolygonGrid.ToPath(points));
        }

        var offset = new ClipperOffset(arcTolerance: tolerance * PolygonGrid.Scale);
        offset.AddPaths(paths, JoinType.Round, EndType.Joined);
        var sweep = new Paths64();
        offset.Execute(paddedRadius * PolygonGrid.Scale, sweep);
        token.ThrowIfCancellationRequested();
        if (sweep.Count == 0)
            throw new InvalidOperationException("A closed toolpath produced an empty swept-area envelope.");
        return sweep.Select(path => path.Select(PolygonGrid.FromGrid).ToImmutableArray()).ToImmutableArray();
    }

    private void RequireValid()
    {
        if (!IsValid)
            throw new InvalidOperationException("A valid kerf result is required for machine planning.");
    }
}

public static class KerfCompensation
{
    public static KerfResult Apply(PartGeometry nominal, KerfSettings settings, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(nominal);
        ArgumentNullException.ThrowIfNull(settings);
        token.ThrowIfCancellationRequested();
        double width = settings.Tool switch
        {
            KerfTool.Laser laser => laser.KerfWidthMm,
            KerfTool.Cnc cnc => cnc.ToolDiameterMm,
            _ => throw new ArgumentOutOfRangeException(nameof(settings), "A supported tool type is required.")
        };
        if (!double.IsFinite(width) || width < 4 / PolygonGrid.Scale || width > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(settings), "Tool width is outside the supported calculation range.");
        if (!Enum.IsDefined(settings.Side) || !double.IsFinite(settings.ToleranceMm) ||
            settings.ToleranceMm < 8 / PolygonGrid.Scale || settings.ToleranceMm > 1)
            throw new ArgumentOutOfRangeException(nameof(settings), "Compensation side or tolerance is outside the supported range.");

        double radius = width / 2;
        double tolerance = settings.ToleranceMm / 4;
        double samplingTolerance = settings.ToleranceMm / 8;
        RegionValidation source = GeometryValidator.Validate(Guid.Empty, nominal, samplingTolerance, cancellationToken: token);
        if (!source.IsValid)
            return Fail(source.Findings.Select(finding =>
                new KerfFinding(KerfProblem.InvalidNominalGeometry, finding.SubjectId, finding)));

        if (settings.Side == KerfSide.Center)
            return Success(nominal);

        var issues = ImmutableArray.CreateBuilder<KerfFinding>();
        var outside = ImmutableArray.CreateBuilder<Contour>();
        var inside = ImmutableArray.CreateBuilder<Contour>();
        try
        {
            OffsetBoundaries(nominal.OuterContours, outside, false);
            OffsetBoundaries(nominal.InnerContours, inside, true);
            if (issues.Count > 0)
                return Fail(issues);

            var cut = new PartGeometry(outside.ToImmutable(), inside.ToImmutable(), nominal.FillRule);
            RegionValidation validated = GeometryValidator.Validate(Guid.Empty, cut, tolerance, cancellationToken: token);
            if (!validated.IsValid)
                return Fail(validated.Findings.Select(finding =>
                    new KerfFinding(KerfProblem.InvalidOffsetGeometry, finding.SubjectId, finding)));

            var sourceTopology = ContourTopology.Analyze(nominal.OuterContours.Concat(nominal.InnerContours),
                nominal.FillRule, samplingTolerance, token);
            var offsetTopology = ContourTopology.Analyze(cut.OuterContours.Concat(cut.InnerContours),
                cut.FillRule, tolerance, token);
            var sourceParents = sourceTopology.Boundaries.ToDictionary(boundary => boundary.Source.Id,
                boundary => boundary.ParentId);
            foreach (TopologyBoundary boundary in offsetTopology.Boundaries)
            {
                token.ThrowIfCancellationRequested();
                if (!sourceParents.TryGetValue(boundary.Source.Id, out Guid? parentId) || parentId != boundary.ParentId)
                    issues.Add(new(KerfProblem.TopologyChanged, boundary.Source.Id));
            }

            return issues.Count == 0 ? Success(cut) : Fail(issues);
        }
        catch (Exception error) when (error is ArgumentOutOfRangeException or InvalidOperationException or OverflowException)
        {
            return Fail([new(KerfProblem.PrecisionLimit)]);
        }

        void OffsetBoundaries(ImmutableArray<Contour> contours, ImmutableArray<Contour>.Builder output, bool isHole)
        {
            double offset = settings.Side switch
            {
                KerfSide.Outside => radius,
                KerfSide.Inside => -radius,
                KerfSide.AutomaticByTopology => isHole ? -radius : radius,
                _ => throw new InvalidOperationException("The compensation side is invalid.")
            };
            foreach (Contour contour in contours)
            {
                token.ThrowIfCancellationRequested();
                var vertices = BezierFlattener.Flatten(contour, samplingTolerance, token);
                if (KerfPolygonBudget.Estimate(vertices, radius, samplingTolerance, token) > BezierFlattener.DefaultVertexLimit)
                {
                    issues.Add(new(KerfProblem.PrecisionLimit, contour.Id));
                    continue;
                }
                var shifted = PolygonOperations.Offset([vertices], ContourFillRule.EvenOdd, offset, samplingTolerance);
                if (shifted.Length != 1)
                {
                    issues.Add(new(shifted.Length == 0 ? KerfProblem.BoundaryVanished : KerfProblem.BoundarySplit, contour.Id));
                    continue;
                }
                var result = shifted[0];
                if ((PolygonOperations.SignedArea(vertices) > 0) != (PolygonOperations.SignedArea(result) > 0))
                    result = result.Reverse().ToImmutableArray();
                output.Add(KerfSplineFit.Restore(contour.Id, result, tolerance, token));
            }
        }

        KerfResult Fail(IEnumerable<KerfFinding> invalid) => new(nominal, null, invalid.ToImmutableArray(), settings, radius);
        KerfResult Success(PartGeometry cut) => new(nominal,
            new KerfCenterGeometry(cut.OuterContours, cut.InnerContours, cut.FillRule), [], settings, radius);
    }
}
