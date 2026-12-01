using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public enum NestingParticipation { Process, Exclude, FixedObstacle, Container }
public enum ApproximationProfile { Auto, High, Middle, Low, Custom }

public sealed record NestingObjectSettings(NestingParticipation? Participation = null,
    double? ToleranceMm = null, ImmutableArray<double> AllowedAngles = default, ApproximationProfile? Approximation = null);

public static class NestingObjects
{
    /// <summary>Applies global defaults, then explicit object settings. An empty angle list fixes the angle at zero.</summary>
    public static MultiSheetPart Resolve(MultiSheetPart source, NestingObjectSettings? defaults = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var settings = source.Settings ?? new();
        var global = defaults ?? new();
        NestingParticipation? participation = settings.Participation ?? (source.Role == NestingObjectRole.Part
            ? global.Participation : null);
        double? tolerance = settings.Approximation == ApproximationProfile.Auto ? null : ProfileTolerance(settings)
            ?? source.Part.Spec.ApproximationMm ?? ProfileTolerance(global);
        if (tolerance is double mm)
            FitPolygons.ValidateArguments(0, mm);
        ImmutableArray<double> angles = !settings.AllowedAngles.IsDefault ? settings.AllowedAngles
            : !source.Part.Spec.AllowedAngles.IsDefault ? source.Part.Spec.AllowedAngles : global.AllowedAngles;
        if (!angles.IsDefaultOrEmpty && settings.AllowedAngles.IsDefault == false && angles.Any(angle => !double.IsFinite(angle)))
            throw new ArgumentException("Object rotations must be finite.", nameof(source));
        if (participation.HasValue && !Enum.IsDefined(participation.Value))
            throw new ArgumentOutOfRangeException(nameof(source));

        NestingObjectRole role = participation switch
        {
            NestingParticipation.Process or NestingParticipation.FixedObstacle => NestingObjectRole.Part,
            NestingParticipation.Exclude => NestingObjectRole.Excluded,
            NestingParticipation.Container => NestingObjectRole.Container,
            _ => source.Role
        };
        bool obstacle = participation == NestingParticipation.FixedObstacle ||
            (participation is null && source.Part.Spec.IsObstacle);
        if (obstacle && source.Part.LockedTransform is null)
            throw new ArgumentException("A fixed obstacle needs an explicit placement.", nameof(source));
        CutPartSpec spec = source.Part.Spec;
        if (obstacle)
            spec = spec with { AllowedAngles = [source.Part.LockedTransform!.Value.RotationDegrees], GrainDegrees = null,
                Toolpaths = [], ToolRadiusMm = 0 };
        return source with
        {
            Role = role,
            Settings = null,
            Part = source.Part with { Spec = spec with
            {
                AllowedAngles = obstacle ? spec.AllowedAngles : angles,
                ApproximationMm = tolerance,
                IsObstacle = obstacle
            } }
        };
    }

    public static ImmutableArray<MultiSheetPart> ApplyToColor(IEnumerable<MultiSheetPart> objects, string color,
        NestingObjectSettings changes)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentException.ThrowIfNullOrWhiteSpace(color);
        ArgumentNullException.ThrowIfNull(changes);
        return objects.Select(item => string.Equals(item.Material?.Color?.Trim(), color.Trim(), StringComparison.OrdinalIgnoreCase)
            ? item with { Settings = new NestingObjectSettings(changes.Participation ?? item.Settings?.Participation,
                changes.ToleranceMm ?? item.Settings?.ToleranceMm,
                changes.AllowedAngles.IsDefault ? item.Settings?.AllowedAngles ?? default : changes.AllowedAngles,
                changes.Approximation ?? item.Settings?.Approximation) }
            : item).ToImmutableArray();
    }

    /// <summary>Samples a full turn at the given step. An empty list requests no rotation.</summary>
    public static ImmutableArray<double> AtAngleStep(double stepDegrees)
    {
        if (!double.IsFinite(stepDegrees) || stepDegrees is < 1 or > 360)
            throw new ArgumentOutOfRangeException(nameof(stepDegrees));
        return Enumerable.Range(0, (int)Math.Ceiling(360 / stepDegrees))
            .Select(index => index * stepDegrees).Where(angle => angle < 360).ToImmutableArray();
    }

    private static double? ProfileTolerance(NestingObjectSettings settings) => settings.Approximation switch
    {
        ApproximationProfile.Auto => null,
        ApproximationProfile.High => 0.0005,
        ApproximationProfile.Middle => 0.001,
        ApproximationProfile.Low => 0.01,
        ApproximationProfile.Custom => settings.ToleranceMm ?? throw new ArgumentException("A custom profile requires a tolerance."),
        null => settings.ToleranceMm,
        _ => throw new ArgumentOutOfRangeException(nameof(settings))
    };

    internal static double Tolerance(CutPartSpec spec, double fallback) => spec.ApproximationMm ?? fallback;
}
