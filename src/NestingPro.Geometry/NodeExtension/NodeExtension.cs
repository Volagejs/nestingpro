using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerDetection;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Kerf;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.NodeExtension;

public readonly record struct ToolpathAnchor(Guid ContourId, int SegmentIndex, double Parameter = 0);

public enum ExtensionStyle { Tangential, Straight, Circular }
public enum ExtensionSide { Waste, Left, Right }
public enum ExtensionEnd { Start, End }

public sealed record ExtensionLead(ToolpathAnchor Anchor, double LengthMm, ExtensionStyle Style,
    ExtensionSide Side = ExtensionSide.Waste, double AngleDegrees = 90);

public sealed record NodeExtensionOptions(ExtensionLead? LeadIn, ExtensionLead? LeadOut);

public sealed record ExtensionClearance(PartGeometry? Sheet = null, ImmutableArray<PartGeometry> OtherParts = default,
    double ToolRadiusMm = 0, double EdgePaddingMm = 0, double PartGapMm = 0, double ToleranceMm = 0.001);

public enum NodeExtensionIssueCode
{
    InvalidNominalGeometry, InvalidSheet, InvalidObstacle, AnchorNotFound, DegenerateTangent, Precision,
    EntersKeptMaterial, TouchesOtherPart, OutsideUsableSheet, LeadsIntersect, InvalidToolCenterGeometry
}

public sealed record NodeExtensionIssue(NodeExtensionIssueCode Code, ExtensionEnd? End = null);

public sealed record ExtensionPath(ExtensionEnd End, ToolpathAnchor Anchor, Contour Path, double LengthMm,
    PointMm? ArcCenter = null, double? ArcRadiusMm = null, double? ArcSweepDegrees = null);

public sealed record NodeExtensionResult(PartGeometry NominalGeometry, ExtensionPath? LeadIn, ExtensionPath? LeadOut,
    ImmutableArray<NodeExtensionIssue> Issues)
{
    public bool IsValid => Issues.IsEmpty;
    public ImmutableArray<Contour> Toolpaths => (LeadIn, LeadOut) switch
    {
        (null, null) => [],
        ({ } start, null) => [start.Path],
        (null, { } end) => [end.Path],
        ({ } start, { } end) => [start.Path, end.Path]
    };
}

public static class NodeExtension
{
    public static NodeExtensionResult Create(PartGeometry nominal, NodeExtensionOptions options,
        ExtensionClearance? clearance = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nominal);
        return CreateCore(nominal, nominal, options, clearance, cancellationToken);
    }

    public static NodeExtensionResult CreateForKerf(KerfResult kerf, NodeExtensionOptions options,
        ExtensionClearance? clearance = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(kerf);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (!kerf.IsValid || kerf.CompensatedGeometry is not KerfCenterGeometry center)
            return new NodeExtensionResult(kerf.NominalGeometry, null, null, [new(NodeExtensionIssueCode.InvalidToolCenterGeometry)]);

        var pathGeometry = kerf.Settings.Side == KerfSide.Center ? kerf.NominalGeometry
            : new PartGeometry(center.OuterContours, center.InnerContours, center.FillRule);
        return CreateCore(kerf.NominalGeometry, pathGeometry, options, clearance, cancellationToken, kerf.ToolRadiusMm);
    }

    private static NodeExtensionResult CreateCore(PartGeometry nominal, PartGeometry anchorGeometry, NodeExtensionOptions options,
        ExtensionClearance? clearance, CancellationToken cancellationToken, double kerfRadiusMm = 0)
    {
        ArgumentNullException.ThrowIfNull(options);
        clearance ??= new ExtensionClearance();
        ValidateOptions(options, clearance);
        cancellationToken.ThrowIfCancellationRequested();
        double physicalRadius = Math.Max(clearance.ToolRadiusMm, kerfRadiusMm);
        bool compensated = !ReferenceEquals(nominal, anchorGeometry);

        // Keep a small validation grid tolerance so short, tangent curved leads
        // can be distinguished from the contour they leave.
        double tolerance = Math.Max(BezierFlattener.MinimumToleranceMm, clearance.ToleranceMm / 8);
        var issues = ImmutableArray.CreateBuilder<NodeExtensionIssue>();
        if (!GeometryValidator.Validate(Guid.Empty, anchorGeometry, tolerance, cancellationToken: cancellationToken).IsValid)
            issues.Add(new(compensated ? NodeExtensionIssueCode.InvalidToolCenterGeometry
                : NodeExtensionIssueCode.InvalidNominalGeometry));
        if (clearance.Sheet is PartGeometry sheet &&
            !GeometryValidator.Validate(Guid.Empty, sheet, tolerance, cancellationToken: cancellationToken).IsValid)
            issues.Add(new(NodeExtensionIssueCode.InvalidSheet));

        ImmutableArray<PartGeometry> otherParts = clearance.OtherParts.IsDefault ? [] : clearance.OtherParts;
        if (otherParts.Any(part => !GeometryValidator.Validate(Guid.Empty, part, tolerance,
                cancellationToken: cancellationToken).IsValid))
            issues.Add(new(NodeExtensionIssueCode.InvalidObstacle));
        if (issues.Count > 0)
            return new NodeExtensionResult(nominal, null, null, issues.ToImmutable());

        var safety = new ExtensionSafety(anchorGeometry, clearance.Sheet, otherParts, tolerance, cancellationToken,
            compensated ? nominal : null);
        var contourById = anchorGeometry.OuterContours.Select(contour => (Contour: contour, IsHole: false))
            .Concat(anchorGeometry.InnerContours.Select(contour => (Contour: contour, IsHole: true)))
            .ToDictionary(item => item.Contour.Id);

        ExtensionPath? leadIn = TryLead(options.LeadIn, ExtensionEnd.Start);
        ExtensionPath? leadOut = TryLead(options.LeadOut, ExtensionEnd.End);
        if (leadIn is not null && leadOut is not null && safety.LeadsIntersect(leadIn, leadOut))
            issues.Add(new(NodeExtensionIssueCode.LeadsIntersect));

        // An invalid combination is never returned as a partial production plan.
        return issues.Count == 0
            ? new NodeExtensionResult(nominal, leadIn, leadOut, [])
            : new NodeExtensionResult(nominal, null, null, issues.ToImmutable());

        ExtensionPath? TryLead(ExtensionLead? settings, ExtensionEnd end)
        {
            if (settings is null)
                return null;
            cancellationToken.ThrowIfCancellationRequested();
            if (!contourById.TryGetValue(settings.Anchor.ContourId, out var owner) ||
                settings.Anchor.SegmentIndex >= owner.Contour.Segments.Length)
            {
                issues.Add(new(NodeExtensionIssueCode.AnchorNotFound, end));
                return null;
            }

            try
            {
                var anchor = LocateAnchor(owner.Contour, settings.Anchor, end);
                if (anchor.Tangent.Length == 0)
                {
                    issues.Add(new(NodeExtensionIssueCode.DegenerateTangent, end));
                    return null;
                }

                var boundary = BezierFlattener.Flatten(owner.Contour, tolerance, cancellationToken);
                bool materialOnLeft = (PolygonOperations.SignedArea(boundary) > 0) ^ owner.IsHole;
                bool extendToLeft = settings.Side == ExtensionSide.Left ||
                    (settings.Side == ExtensionSide.Waste && !materialOnLeft);
                ExtensionPath? lead = MakeLead(settings, end, anchor, extendToLeft, clearance.ToleranceMm);
                if (lead is null)
                {
                    issues.Add(new(NodeExtensionIssueCode.Precision, end));
                    return null;
                }

                if (!safety.InOwnWaste(lead))
                    issues.Add(new(NodeExtensionIssueCode.EntersKeptMaterial, end));
                if (!safety.InUsableSheet(lead, physicalRadius + clearance.EdgePaddingMm))
                    issues.Add(new(NodeExtensionIssueCode.OutsideUsableSheet, end));
                if (!safety.AwayFromOtherParts(lead, physicalRadius + clearance.PartGapMm))
                    issues.Add(new(NodeExtensionIssueCode.TouchesOtherPart, end));
                return lead;
            }
            catch (Exception ex) when (ex is ArgumentOutOfRangeException or InvalidOperationException or OverflowException)
            {
                issues.Add(new(NodeExtensionIssueCode.Precision, end));
                return null;
            }
        }
    }

    private static (PointMm Position, Direction2 Tangent) LocateAnchor(Contour contour, ToolpathAnchor anchor,
        ExtensionEnd end)
    {
        int index = anchor.SegmentIndex;
        double t = anchor.Parameter;
        CurveSegment segment = contour.Segments[index];
        PointMm position = t == 0 ? segment.Start : t == 1 ? segment.End : SegmentTrim.Evaluate(segment, t);
        if (t == 0 && end == ExtensionEnd.End)
        {
            segment = contour.Segments[(index + contour.Segments.Length - 1) % contour.Segments.Length];
            t = 1;
        }
        else if (t == 1 && end == ExtensionEnd.Start)
        {
            segment = contour.Segments[(index + 1) % contour.Segments.Length];
            t = 0;
        }

        Direction2 tangent = Direction2.Between(segment.Start, segment.End);
        if (segment is CubicBezier cubic)
        {
            Direction2 a = Direction2.Between(cubic.Start, cubic.Control1);
            Direction2 b = Direction2.Between(cubic.Control1, cubic.Control2);
            Direction2 c = Direction2.Between(cubic.Control2, cubic.End);
            tangent = t switch
            {
                0 => a.Length != 0 ? a : b.Length != 0 ? b : c,
                1 => c.Length != 0 ? c : b.Length != 0 ? b : a,
                _ => a * ((1 - t) * (1 - t)) + b * (2 * (1 - t) * t) + c * (t * t)
            };
        }

        return (position, tangent);
    }

    private static ExtensionPath? MakeLead(ExtensionLead settings, ExtensionEnd end,
        (PointMm Position, Direction2 Tangent) anchor, bool toLeft, double tolerance)
    {
        bool atStart = end == ExtensionEnd.Start;
        Direction2 forward = anchor.Tangent.Unit;
        Direction2 along = atStart ? -forward : forward;
        Direction2 normal = toLeft ? forward.Left : -forward.Left;
        double angle = settings.AngleDegrees * Math.PI / 180;
        Guid pathId = Guid.NewGuid();

        if (settings.Style != ExtensionStyle.Circular)
        {
            Direction2 direction = settings.Style == ExtensionStyle.Tangential ? along
                : along * Math.Cos(angle) + normal * Math.Sin(angle);
            PointMm free = (direction * settings.LengthMm).From(anchor.Position);
            LineSegment line = atStart ? new LineSegment(free, anchor.Position) : new LineSegment(anchor.Position, free);
            return new ExtensionPath(end, settings.Anchor, new Contour(pathId, false, [line]), settings.LengthMm);
        }

        double radius = settings.LengthMm / angle;
        PointMm center = (normal * radius).From(anchor.Position);
        Direction2 radial = -normal;
        double startAngle = Math.Atan2(radial.Y, radial.X);
        double sweep = Math.CopySign(angle, radial.Left.Dot(along));
        (double sin, double cos) = Math.SinCos(startAngle + sweep);
        PointMm freeEnd = (new Direction2(cos, sin) * radius).From(center);
        PointMm entry = anchor.Position, exit = freeEnd;
        if (atStart)
        {
            (entry, exit) = (exit, entry);
            startAngle += sweep;
            sweep = -sweep;
        }

        if (!CircularReliefArc.TryCreateSweep(center, entry, exit, radius, startAngle, sweep, tolerance,
                out var arc, out _))
            return null;
        return new ExtensionPath(end, settings.Anchor, new Contour(pathId, false, arc), settings.LengthMm,
            center, radius, sweep * 180 / Math.PI);
    }

    private static void ValidateOptions(NodeExtensionOptions options, ExtensionClearance clearance)
    {
        ValidateLead(options.LeadIn, nameof(options.LeadIn));
        ValidateLead(options.LeadOut, nameof(options.LeadOut));
        if (!IsValidDistance(clearance.ToolRadiusMm) || !IsValidDistance(clearance.EdgePaddingMm) ||
            !IsValidDistance(clearance.PartGapMm) || !double.IsFinite(clearance.ToleranceMm) ||
            clearance.ToleranceMm < BezierFlattener.MinimumToleranceMm || clearance.ToleranceMm > 1)
            throw new ArgumentOutOfRangeException(nameof(clearance));

        static bool IsValidDistance(double value) => double.IsFinite(value) && value >= 0 && value <= PointMm.CoordinateLimit;

        static void ValidateLead(ExtensionLead? lead, string name)
        {
            if (lead is null)
                return;
            if (!IsValidDistance(lead.LengthMm) || lead.LengthMm < 8 / PolygonGrid.Scale ||
                !Enum.IsDefined(lead.Style) || !Enum.IsDefined(lead.Side) || lead.Anchor.ContourId == Guid.Empty ||
                lead.Anchor.SegmentIndex < 0 || !double.IsFinite(lead.Anchor.Parameter) ||
                lead.Anchor.Parameter < 0 || lead.Anchor.Parameter > 1)
                throw new ArgumentOutOfRangeException(name);
            if (lead.Style != ExtensionStyle.Tangential &&
                (!double.IsFinite(lead.AngleDegrees) || lead.AngleDegrees < 1 ||
                 lead.AngleDegrees > 180 || (lead.Style == ExtensionStyle.Straight && lead.AngleDegrees >= 180)))
                throw new ArgumentOutOfRangeException(name);
        }
    }
}
