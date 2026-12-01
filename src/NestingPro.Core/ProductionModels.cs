using System.Collections.Immutable;

namespace NestingPro.Core;

public sealed record PartGeometry(
    ImmutableArray<Contour> OuterContours,
    ImmutableArray<Contour> InnerContours,
    ContourFillRule FillRule);

public readonly record struct BoundsMm(PointMm Minimum, PointMm Maximum);
public readonly record struct RigidTransform(PointMm Translation, double RotationDegrees, PointMm Pivot);
public sealed record SourceAppearance(string? FillColor, string? OutlineColor, string? ColorModel, string Layer);

public enum ValidationStatus { Unchecked, Valid, Invalid }

public sealed record ProductionPart(
    Guid PartId,
    uint SourceShapeId,
    ImmutableArray<Guid> SourceSubPathIds,
    ImmutableArray<Contour> OriginalBezierGeometry,
    PartGeometry NominalGeometry,
    PartGeometry? ModifiedCutGeometry,
    ImmutableArray<Contour> ToolpathGeometry,
    Guid? CharacterGroupId,
    double MaterialAreaSquareMm,
    BoundsMm BoundingBox,
    RigidTransform OriginalTransform,
    SourceAppearance Appearance,
    string? MaterialType,
    ImmutableArray<double> AllowedRotations,
    double? GrainDirectionDegrees,
    bool LockedPosition,
    int Quantity,
    ValidationStatus ValidationStatus,
    ImmutableArray<string> GeometryChanges);

public abstract record PartPlacement(Guid ObjectId, Guid PartId);

public sealed record PlacedPart(Guid ObjectId, Guid PartId, Guid SheetId, RigidTransform Transform)
    : PartPlacement(ObjectId, PartId);

public enum UnplacedReason
{
    TooLarge, Rotation, InsufficientSpace, InvalidGeometry, SheetLimit, Color, Material, Layer
}

public sealed record UnplacedPart(Guid ObjectId, Guid PartId, UnplacedReason Reason)
    : PartPlacement(ObjectId, PartId);

public sealed record ExcludedPart(Guid ObjectId, Guid PartId)
    : PartPlacement(ObjectId, PartId);
