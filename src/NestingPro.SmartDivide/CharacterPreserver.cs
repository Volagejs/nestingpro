using System.Collections.Immutable;
using NestingPro.Core;

namespace NestingPro.SmartDivide;

public sealed record CharacterParts(Guid CharacterId, ImmutableArray<PartGeometry> Parts);

public sealed record CharacterPreservation(
    PhysicalPartDivision Division, ImmutableArray<CharacterParts> Characters,
    ImmutableArray<PartGeometry> PartsWithoutCharacter);

public static class CharacterPreserver
{
    // Supply associations from editable text or from explicit preview confirmation.
    // A character may contain several physical parts, each with its own holes.
    public static CharacterPreservation Preserve(
        IEnumerable<Contour> sourceShapeContours, ContourFillRule fillRule,
        IReadOnlyDictionary<Guid, Guid> characterByOuterContour, double toleranceMm = 0.01,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(characterByOuterContour);
        PhysicalPartDivision division = PhysicalPartDivider.Divide(
            sourceShapeContours, fillRule, toleranceMm, cancellationToken);
        if (!division.CanDivide)
            return new CharacterPreservation(division, [], []);

        var outsideIds = division.Parts.Select(part => part.OuterContours[0].Id).ToHashSet();
        foreach ((Guid contourId, Guid characterId) in characterByOuterContour)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (characterId == Guid.Empty || !outsideIds.Contains(contourId))
                throw new ArgumentException("Character associations require an outer contour and a character identifier.",
                    nameof(characterByOuterContour));
        }

        var grouped = new Dictionary<Guid, List<PartGeometry>>();
        var unassigned = ImmutableArray.CreateBuilder<PartGeometry>();
        foreach (PartGeometry part in division.Parts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!characterByOuterContour.TryGetValue(part.OuterContours[0].Id, out Guid characterId))
            {
                unassigned.Add(part);
                continue;
            }

            if (!grouped.TryGetValue(characterId, out List<PartGeometry>? parts))
            {
                parts = [];
                grouped.Add(characterId, parts);
            }
            parts.Add(part);
        }

        var characters = grouped.Select(group =>
            new CharacterParts(group.Key, group.Value.ToImmutableArray())).ToImmutableArray();
        return new CharacterPreservation(division, characters, unassigned.ToImmutable());
    }
}
