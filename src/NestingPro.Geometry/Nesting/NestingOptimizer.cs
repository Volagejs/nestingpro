using NestingPro.Core;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

public enum NestingSearchStop { SinglePass, EvaluationLimit, TimeLimit, Cancelled }
public enum NestingObjective { MinimizeLength, MinimizeArea }

public sealed record NestingSearchOptions(int? MaximumEvaluations = null, TimeSpan? MaximumDuration = null,
    int Seed = 0, int MaximumParallelism = 1, int CacheCapacity = 1024,
    NestingObjective Objective = NestingObjective.MinimizeLength);

public readonly record struct NestingCacheHits(long Rotations, long NoFit, long InnerFit);
public readonly record struct NestingUsage(double UsedLengthMm, double UsedWidthMm, double UsedAreaMm2);
public sealed record NestingSearchProgress(int Evaluations, int BestPlacedCount, TimeSpan Elapsed);
public sealed record NestingSearchResult(TrueShapeResult? BestLayout, NestingUsage? Usage, NestingSearchStop Stop,
    int Evaluations, int MultiStartEvaluations, int GeneticEvaluations, int LocalEvaluations,
    TimeSpan Elapsed, NestingCacheHits CacheHits, RegionValidation? ValidationFailure);

public static class NestingOptimizer
{
    private const int GenerationSize = 4;

    /// <summary>Searches a single sheet. The best fully verified layout, if available, survives time limits and cancellation.</summary>
    /// <remarks>A count-only search is repeatable for the same input and seed, including across worker counts.
    /// A time-limited search can finish a different set of candidates depending on machine load.</remarks>
    public static NestingSearchResult Search(NestingSheet sheet, IEnumerable<NestingPart> parts,
        TrueShapeOptions? placementOptions = null, NestingSearchOptions? searchOptions = null,
        CancellationToken cancellationToken = default, IProgress<NestingSearchProgress>? progress = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(parts);
        placementOptions ??= new();
        searchOptions ??= new();
        timeProvider ??= TimeProvider.System;
        TrueShapeNesting.ValidateOptions(sheet, placementOptions);
        if (searchOptions.MaximumEvaluations is <= 0 || searchOptions.MaximumParallelism is < 1 or > GenerationSize ||
            searchOptions.CacheCapacity is < 0 or > 16_384 || !Enum.IsDefined(searchOptions.Objective) ||
            (searchOptions.MaximumDuration is TimeSpan span && (span < TimeSpan.FromMilliseconds(1) ||
                span.TotalMilliseconds > uint.MaxValue - 1d)))
            throw new ArgumentOutOfRangeException(nameof(searchOptions), "Invalid nesting search options.");

        long started = timeProvider.GetTimestamp();
        using var deadline = searchOptions.MaximumDuration is TimeSpan limit ? new CancellationTokenSource(limit, timeProvider) : null;
        using var stop = new CancellationTokenSource();
        int interrupted = 0;
        using var cancel = cancellationToken.Register(() => Interrupt(NestingSearchStop.Cancelled));
        using var expire = deadline?.Token.Register(() => Interrupt(NestingSearchStop.TimeLimit));
        CancellationToken token = stop.Token;

        int finished = 0, completed = 0, multiStart = 0, genetic = 0, local = 0;
        NestingCache? cache = null;
        Evaluation? best = null;
        RegionValidation? validationFailure = null;
        bool single = searchOptions.MaximumDuration is null && searchOptions.MaximumEvaluations is null;
        int maximum = single ? 1 : searchOptions.MaximumEvaluations ?? int.MaxValue;

        try
        {
            List<NestingPart> requested = TrueShapeNesting.ReadParts(parts, token);
            cache = new NestingCache(sheet, requested, placementOptions, searchOptions.CacheCapacity, token);
            double[][] angles = new double[requested.Count][];
            for (int i = 0; i < angles.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                angles[i] = TrueShapeNesting.AllowedAngles(requested[i].Spec, sheet.GrainDegrees);
            }

            var generator = new NestingGenomes(requested, angles, searchOptions.Seed, token);
            Record(Evaluate(generator.Baseline()));
            while (completed < maximum)
            {
                CheckBudget();
                int count = Math.Min(GenerationSize, maximum - completed);
                Genome[] batch = new Genome[count];
                for (int i = 0; i < batch.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    batch[i] = generator.Next(Metrics);
                }

                if (searchOptions.MaximumParallelism == 1 || count == 1)
                {
                    foreach (Genome candidate in batch)
                    {
                        token.ThrowIfCancellationRequested();
                        Record(Evaluate(candidate));
                    }
                }
                else
                {
                    var outcomes = new Evaluation?[count];
                    Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = searchOptions.MaximumParallelism }, i =>
                    {
                        try { outcomes[i] = Evaluate(batch[i]); }
                        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                    });
                    // Commit in generation order regardless of which worker finished first.
                    foreach (Evaluation? outcome in outcomes)
                        if (outcome is not null)
                            Record(outcome);
                }
            }

            Evaluation Evaluate(Genome genome)
            {
                CheckBudget();
                var ordered = new NestingPart[requested.Count];
                var forced = new Dictionary<Guid, double>();
                for (int i = 0; i < ordered.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    int index = genome.Order[i];
                    NestingPart part = requested[index];
                    ordered[i] = part;
                    int choice = genome.Angles[index];
                    if (choice >= 0)
                        forced.Add(part.Spec.Id, angles[index][choice]);
                }

                PlacementRun run = TrueShapeNesting.PlaceCore(sheet, ordered, placementOptions, forced, cache, token);
                var evaluated = new Evaluation(genome, run.Layout, Score(run, searchOptions.Objective));
                CheckBudget();
                if (Interlocked.Increment(ref finished) == maximum)
                    MarkStop(single ? NestingSearchStop.SinglePass : NestingSearchStop.EvaluationLimit);
                return evaluated;
            }

            void Record(Evaluation evaluated)
            {
                completed++;
                switch (evaluated.Genome.Kind)
                {
                    case GenomeKind.MultiStart: multiStart++; break;
                    case GenomeKind.Genetic: genetic++; break;
                    case GenomeKind.Local: local++; break;
                }

                if (evaluated.Layout.Validation.IsValid)
                {
                    generator.Retain(evaluated);
                    if (best is null || evaluated.Fitness.CompareTo(best.Fitness) < 0)
                        best = evaluated;
                }
                else
                    validationFailure ??= evaluated.Layout.Validation;

                progress?.Report(new(completed, best?.Layout.Placements.Length ?? 0, timeProvider.GetElapsedTime(started)));
            }

            ShapeMeasures Metrics(NestingPart part)
            {
                try
                {
                    CutPartSpec spec = part.Spec;
                    RegionValidation valid = cache.Validation(spec.Id, () => GeometryValidator.Validate(spec.Id, spec.Geometry,
                        NestingObjects.Tolerance(spec, placementOptions.ToleranceMm), cancellationToken: token));
                    if (!valid.IsValid || !double.IsFinite(spec.ToolRadiusMm) ||
                        spec.ToolRadiusMm < 0 || spec.ToolRadiusMm > PointMm.CoordinateLimit)
                        return default;
                    Footprint region = cache.Rotation(part, 0, () => TrueShapeNesting.PrepareRotation(part,
                        new RigidTransform(default, 0, part.RotationPivot), placementOptions, token)).Occupied;
                    return ShapeMeasures.From(region, token);
                }
                catch (Exception error) when (error is InvalidOperationException or ArgumentOutOfRangeException or OverflowException)
                {
                    return default;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }

        int reason = Volatile.Read(ref interrupted);
        // Time-only searches have an int-sized evaluation counter.
        NestingSearchStop ending = reason == 0 ? NestingSearchStop.EvaluationLimit : (NestingSearchStop)(reason - 1);
        return new(best?.Layout, best?.Fitness.Usage, ending, completed, multiStart, genetic, local,
            timeProvider.GetElapsedTime(started), cache?.Hits ?? default, best is null ? validationFailure : null);

        void Interrupt(NestingSearchStop reason)
        {
            MarkStop(reason);
            stop.Cancel();
        }

        void MarkStop(NestingSearchStop reason) => Interlocked.CompareExchange(ref interrupted, (int)reason + 1, 0);

        void CheckBudget()
        {
            if (searchOptions.MaximumDuration is TimeSpan duration && timeProvider.GetElapsedTime(started) >= duration)
                Interrupt(NestingSearchStop.TimeLimit);
            token.ThrowIfCancellationRequested();
        }
    }

    private static LayoutFitness Score(PlacementRun run, NestingObjective objective)
    {
        if (run.Occupied is not GridBounds occupied || run.Sheet is not GridBounds sheet)
            return default;

        long length = Math.Max(0, occupied.Top - sheet.Bottom);
        long width = Math.Max(0, occupied.Right - sheet.Left);
        Int128 area = (Int128)length * width;
        var usage = new NestingUsage(length / PolygonGrid.Scale, width / PolygonGrid.Scale,
            (double)area / (PolygonGrid.Scale * PolygonGrid.Scale));
        return new LayoutFitness(run.Layout.Placements.Length,
            objective == NestingObjective.MinimizeLength ? length : area,
            objective == NestingObjective.MinimizeLength ? area : length, width, usage);
    }
}

internal sealed record Evaluation(Genome Genome, TrueShapeResult Layout, LayoutFitness Fitness);

internal readonly record struct LayoutFitness(int Placed, Int128 Primary, Int128 Secondary,
    long Width, NestingUsage Usage) : IComparable<LayoutFitness>
{
    public int CompareTo(LayoutFitness other)
    {
        int count = other.Placed.CompareTo(Placed);
        if (count != 0)
            return count;
        int primary = Primary.CompareTo(other.Primary);
        if (primary != 0)
            return primary;
        int secondary = Secondary.CompareTo(other.Secondary);
        return secondary != 0 ? secondary : Width.CompareTo(other.Width);
    }
}
