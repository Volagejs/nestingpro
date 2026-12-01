using NestingPro.Core;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Validation;
using Xunit;

namespace NestingPro.Tests;

public class NestingOptimizerTests
{
    private static readonly TrueShapeOptions Touching = new(AllowCommonLine: true);

    [Fact]
    public void MultiStartPlacesMorePartsAndRunsBothGeneticAndLocalSearch()
    {
        var (sheet, parts) = PackingProblem();
        TrueShapeResult baseline = TrueShapeNesting.Place(sheet, parts, Touching);
        Assert.Equal(2, baseline.Placements.Length);

        NestingSearchResult result = NestingOptimizer.Search(sheet, parts, Touching, new(MaximumEvaluations: 24, Seed: 12));

        TrueShapeResult best = Verify(sheet, parts, result, Touching);
        Assert.Equal(3, best.Placements.Length);
        Assert.Empty(best.Unplaced);
        Assert.Equal(new NestingUsage(4, 6, 24), result.Usage);
        Assert.Equal(24, result.Evaluations);
        Assert.True(result.MultiStartEvaluations > 0);
        Assert.True(result.GeneticEvaluations > 0);
        Assert.True(result.LocalEvaluations > 0);
        Assert.Equal(result.Evaluations, 1 + result.MultiStartEvaluations + result.GeneticEvaluations + result.LocalEvaluations);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(19)]
    public void SearchCountCapsTheNumberOfCompletedLayoutsIncludingBaseline(int count)
    {
        var (sheet, parts) = PackingProblem();
        var samples = new List<NestingSearchProgress>();
        var result = NestingOptimizer.Search(sheet, parts, Touching,
            new(MaximumEvaluations: count, MaximumParallelism: 4), progress: new InlineProgress(samples.Add));

        Assert.Equal(NestingSearchStop.EvaluationLimit, result.Stop);
        Assert.Equal(count, result.Evaluations);
        Assert.Equal(Enumerable.Range(1, count), samples.Select(value => value.Evaluations));
        Assert.Equal(samples.OrderBy(value => value.BestPlacedCount), samples);
        if (count == 1)
            Assert.Equal(TrueShapeNesting.Place(sheet, parts, Touching).Placements, result.BestLayout!.Placements.ToArray());
        Verify(sheet, parts, result, Touching);
    }

    [Fact]
    public void SinglePassUsesTheSamePlacementAndConstraintsAsTheOriginalMotor()
    {
        var (sheet, parts) = PackingProblem();
        TrueShapeResult baseline = TrueShapeNesting.Place(sheet, parts, Touching);
        var result = NestingOptimizer.Search(sheet, parts, Touching);
        var best = Verify(sheet, parts, result, Touching);
        Assert.Equal(NestingSearchStop.SinglePass, result.Stop);
        Assert.Equal(1, result.Evaluations);
        Assert.Equal(baseline.Placements.ToArray(), best.Placements.ToArray());
        Assert.Equal(baseline.Unplaced.Select(p => (p.PartId, p.Reason)), best.Unplaced.Select(p => (p.PartId, p.Reason)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TimerPreservesTheBestCompletedLayoutWithOrWithoutACountLimit(bool useCount)
    {
        var (sheet, parts) = PackingProblem();
        var clock = new ManualTimeProvider();
        TimeSpan deadline = TimeSpan.FromSeconds(15);
        var result = NestingOptimizer.Search(sheet, parts, Touching,
            new(MaximumEvaluations: useCount ? 40 : null, MaximumDuration: deadline),
            progress: new InlineProgress(value =>
            {
                if (value.Evaluations == 3)
                    clock.Advance(deadline);
            }), timeProvider: clock);

        Assert.Equal(NestingSearchStop.TimeLimit, result.Stop);
        Assert.Equal(3, result.Evaluations);
        Assert.Equal(deadline, result.Elapsed);
        Assert.Equal(3, Verify(sheet, parts, result, Touching).Placements.Length);
    }

    [Fact]
    public void CountLimitWinsWhenReachedBeforeTheTimer()
    {
        var (sheet, parts) = PackingProblem();
        var clock = new ManualTimeProvider();
        TimeSpan deadline = TimeSpan.FromSeconds(15);
        var result = NestingOptimizer.Search(sheet, parts, Touching,
            new(MaximumEvaluations: 5, MaximumDuration: deadline, MaximumParallelism: 4),
            progress: new InlineProgress(value =>
            {
                if (value.Evaluations == 5)
                    clock.Advance(deadline);
            }), timeProvider: clock);

        Assert.Equal(NestingSearchStop.EvaluationLimit, result.Stop);
        Assert.Equal(5, result.Evaluations);
        Verify(sheet, parts, result, Touching);
    }

    [Fact]
    public void TimerInterruptsInputProcessingAndReportsNoCompletedLayout()
    {
        var (sheet, parts) = PackingProblem();
        var clock = new ManualTimeProvider();
        TimeSpan deadline = TimeSpan.FromSeconds(1);
        var result = NestingOptimizer.Search(sheet, SlowInput(), Touching,
            new(MaximumDuration: deadline), timeProvider: clock);

        Assert.Equal(NestingSearchStop.TimeLimit, result.Stop);
        Assert.Equal(0, result.Evaluations);
        Assert.Null(result.BestLayout);
        Assert.Null(result.Usage);

        IEnumerable<NestingPart> SlowInput()
        {
            clock.Advance(deadline);
            yield return parts[0];
            throw new InvalidOperationException("Cancelled input should not be read further.");
        }
    }

    [Fact]
    public void SystemTimerStopsAnActiveParallelSearch()
    {
        var (sheet, parts) = CacheProblem();
        TimeSpan budget = TimeSpan.FromMilliseconds(75);
        var result = NestingOptimizer.Search(sheet, parts, Touching with { MinimumGapMm = 0.4 },
            new(MaximumDuration: budget, MaximumParallelism: 4));

        Assert.Equal(NestingSearchStop.TimeLimit, result.Stop);
        Assert.InRange(result.Elapsed, budget - TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(10));
        if (result.BestLayout is not null)
            Verify(sheet, parts, result, Touching with { MinimumGapMm = 0.4 });
    }

    [Fact]
    public void StopKeepsAValidatedLayoutAndPreCancellationReturnsNone()
    {
        var (sheet, parts) = PackingProblem();
        using var stop = new CancellationTokenSource();
        var search = new NestingSearchOptions(MaximumEvaluations: 30);
        var afterBaseline = NestingOptimizer.Search(sheet, parts, Touching, search, stop.Token,
            new InlineProgress(_ => stop.Cancel()));

        Assert.Equal(NestingSearchStop.Cancelled, afterBaseline.Stop);
        Assert.Equal(1, afterBaseline.Evaluations);
        Assert.Equal(2, Verify(sheet, parts, afterBaseline, Touching).Placements.Length);

        var alreadyStopped = NestingOptimizer.Search(sheet, parts, Touching, search, stop.Token);
        Assert.Equal(NestingSearchStop.Cancelled, alreadyStopped.Stop);
        Assert.Equal(0, alreadyStopped.Evaluations);
        Assert.Null(alreadyStopped.BestLayout);
    }

    [Fact]
    public void RotationGenesImproveLengthAndRespectGrainAndLockedAngles()
    {
        var sheet = new NestingSheet(Guid.NewGuid(), Rect(0, 0, 10, 10), 0);
        NestingPart turnable = Part(Rect(0, 0, 3, 5), [0, 90]);
        NestingPart fixedPart = Part(Rect(0, 0, 2, 3), [0, 90]);
        fixedPart = fixedPart with { Spec = fixedPart.Spec with { GrainDegrees = 0 } };
        NestingPart noRotation = Part(Rect(0, 0, 1, 2), []);
        NestingPart[] parts = [turnable, fixedPart, noRotation];
        var baseline = NestingOptimizer.Search(sheet, parts, Touching);
        Assert.Equal(5, baseline.Usage!.Value.UsedLengthMm);

        var result = NestingOptimizer.Search(sheet, parts, Touching, new(MaximumEvaluations: 40, Seed: 7));
        var best = Verify(sheet, parts, result, Touching);
        Assert.Equal(3, best.Placements.Length);
        Assert.Equal(3, result.Usage!.Value.UsedLengthMm);
        Assert.Equal(90, best.Placements.Single(p => p.Id == turnable.Spec.Id).Transform.RotationDegrees);
        Assert.Equal(0, best.Placements.Single(p => p.Id == fixedPart.Spec.Id).Transform.RotationDegrees);
        Assert.Equal(0, best.Placements.Single(p => p.Id == noRotation.Spec.Id).Transform.RotationDegrees);
    }

    [Fact]
    public void LengthAndAreaObjectivesSelectDifferentValidRotations()
    {
        var sheet = new NestingSheet(Guid.NewGuid(), Rect(0, 0, 20, 20));
        NestingPart part = Part(Rect(0, 0, 1, 8), [0, 75]);
        NestingSearchOptions search = new(MaximumEvaluations: 20, Seed: 4);
        var byLength = NestingOptimizer.Search(sheet, [part], Touching, search);
        var byArea = NestingOptimizer.Search(sheet, [part], Touching, search with { Objective = NestingObjective.MinimizeArea });

        Assert.Equal(75, Assert.Single(Verify(sheet, [part], byLength, Touching).Placements).Transform.RotationDegrees);
        Assert.Equal(0, Assert.Single(Verify(sheet, [part], byArea, Touching).Placements).Transform.RotationDegrees);
        Assert.True(byLength.Usage!.Value.UsedLengthMm < byArea.Usage!.Value.UsedLengthMm);
        Assert.True(byArea.Usage.Value.UsedAreaMm2 < byLength.Usage.Value.UsedAreaMm2);
    }

    [Fact]
    public void RepeatingTheSeedWithParallelWorkersProducesTheSameVerifiedLayout()
    {
        var (sheet, parts) = CacheProblem();
        var placement = Touching with { MinimumGapMm = 0.4, EdgePaddingMm = 0.5 };
        var options = new NestingSearchOptions(MaximumEvaluations: 29, Seed: 33, CacheCapacity: 2,
            Objective: NestingObjective.MinimizeArea);
        var serial = NestingOptimizer.Search(sheet, parts, placement, options);
        var parallel = NestingOptimizer.Search(sheet, parts, placement, options with { MaximumParallelism = 4 });

        Assert.Equal(29, parallel.Evaluations);
        Assert.Equal(serial.GeneticEvaluations, parallel.GeneticEvaluations);
        Assert.Equal(serial.LocalEvaluations, parallel.LocalEvaluations);
        Assert.Equal(serial.Usage, parallel.Usage);
        Assert.Equal(Verify(sheet, parts, serial, placement).Placements.ToArray(),
            Verify(sheet, parts, parallel, placement).Placements.ToArray());
    }

    [Fact]
    public void EquivalentContoursUseTheSameNfpAndIfpWithoutChangingTheLayout()
    {
        var (sheet, parts) = CacheProblem();
        var placement = Touching with { MinimumGapMm = 0.4, EdgePaddingMm = 0.5 };
        var options = new NestingSearchOptions(MaximumEvaluations: 16, Seed: 39);
        var cached = NestingOptimizer.Search(sheet, parts, placement, options);
        var uncached = NestingOptimizer.Search(sheet, parts, placement, options with { CacheCapacity = 0 });

        Assert.True(cached.CacheHits.Rotations > 0);
        Assert.True(cached.CacheHits.NoFit > 0);
        Assert.True(cached.CacheHits.InnerFit > 0);
        Assert.Equal(default, uncached.CacheHits);
        Assert.Equal(Verify(sheet, parts, uncached, placement).Placements.ToArray(),
            Verify(sheet, parts, cached, placement).Placements.ToArray());

        // In one pass the three congruent parts have distinct part and contour IDs.
        var onePass = NestingOptimizer.Search(sheet, parts.Take(3), placement, new(MaximumEvaluations: 1));
        Assert.True(onePass.CacheHits.NoFit > 0);
        Assert.True(onePass.CacheHits.InnerFit > 0);
        Assert.True(onePass.CacheHits.Rotations > 0);
    }

    [Fact]
    public void NewJobsUseUpdatedGeometryAndClearancesAndKeepToolpathConstraints()
    {
        var sheet = new NestingSheet(Guid.NewGuid(), Rect(0, 0, 9, 4));
        NestingPart first = Part(Rect(0, 0, 2, 2), [0, 90]);
        var trace = new Contour(Guid.NewGuid(), false, [new LineSegment(new(-0.25, 1), new(2.25, 1))]);
        var withTool = first with { Spec = first.Spec with { Toolpaths = [trace], ToolRadiusMm = 0.15 } };
        NestingPart second = Part(Rect(0, 0, 2, 2), [0]);
        NestingSearchOptions search = new(MaximumEvaluations: 12);

        var initial = NestingOptimizer.Search(sheet, [first, second], Touching, search);
        var changedOptions = Touching with { MinimumGapMm = 0.5, EdgePaddingMm = 0.5, ToleranceMm = 0.002 };
        var changed = NestingOptimizer.Search(sheet, [withTool, second], changedOptions, search);
        Assert.Equal(2, Verify(sheet, [first, second], initial, Touching).Placements.Length);
        Assert.Equal(2, Verify(sheet, [withTool, second], changed, changedOptions).Placements.Length);
        Assert.True(changed.Usage!.Value.UsedAreaMm2 > initial.Usage!.Value.UsedAreaMm2);

        var narrowed = sheet with { Material = Rect(0, 0, 6, 3) };
        var widenedPart = second with { Spec = second.Spec with { Geometry = Rect(0, 0, 4, 2) } };
        var final = NestingOptimizer.Search(narrowed, [withTool, widenedPart], changedOptions, search);
        Assert.Single(Verify(narrowed, [withTool, widenedPart], final, changedOptions).Placements);
    }

    [Fact]
    public void NeverReturnsAnUnverifiedLayoutForAnInvalidSheet()
    {
        var (sheet, parts) = PackingProblem();
        sheet = sheet with { Material = new([], [], ContourFillRule.EvenOdd) };
        var result = NestingOptimizer.Search(sheet, parts, Touching, new(MaximumEvaluations: 7));
        Assert.Null(result.BestLayout);
        Assert.Null(result.Usage);
        Assert.Contains(result.ValidationFailure!.Findings, finding => finding.Code == ValidationCode.EmptyRegion);
    }

    [Fact]
    public void InvalidLimitsAndDuplicateIdentitiesAreRejected()
    {
        var (sheet, parts) = PackingProblem();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NestingOptimizer.Search(sheet, parts, searchOptions: new(MaximumEvaluations: 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NestingOptimizer.Search(sheet, parts, searchOptions: new(MaximumDuration: TimeSpan.Zero)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NestingOptimizer.Search(sheet, parts, searchOptions: new(MaximumParallelism: 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NestingOptimizer.Search(sheet, parts, searchOptions: new(CacheCapacity: -1)));
        Assert.Throws<ArgumentException>(() => NestingOptimizer.Search(sheet, [parts[0], parts[0]]));
    }

    private static TrueShapeResult Verify(NestingSheet sheet, NestingPart[] requested, NestingSearchResult result,
        TrueShapeOptions options)
    {
        TrueShapeResult best = Assert.IsType<TrueShapeResult>(result.BestLayout);
        Assert.True(best.Validation.IsValid);
        Assert.Equal(sheet.Id, best.SheetId);
        Assert.Equal(requested.Select(p => p.Spec.Id).Order(), best.Placements.Select(p => p.Id)
            .Concat(best.Unplaced.Select(p => p.PartId)).Order());
        HashSet<Guid> placed = best.Placements.Select(p => p.Id).ToHashSet();
        RegionValidation verified = PlacementValidation.Validate(sheet.Material,
            requested.Where(p => placed.Contains(p.Spec.Id)).Select(p => p.Spec), best.Placements,
            new(options.MinimumGapMm, options.EdgePaddingMm, options.ToleranceMm, sheet.GrainDegrees, options.AllowCommonLine));
        Assert.True(verified.IsValid, string.Join(", ", verified.Findings));
        return best;
    }

    private static (NestingSheet Sheet, NestingPart[] Parts) PackingProblem() =>
        (new(Guid.NewGuid(), Rect(0, 0, 6, 4)),
         [Part(Rect(0, 0, 3, 2), [0]), Part(Rect(0, 0, 2, 4), [0]), Part(Rect(0, 0, 4, 2), [0])]);

    private static (NestingSheet Sheet, NestingPart[] Parts) CacheProblem()
    {
        var material = new PartGeometry([Loop(new(0, 0), new(15, 0), new(15, 5), new(9, 5), new(9, 10), new(0, 10))],
            [Loop(new(1, 5), new(3, 5), new(3, 7), new(1, 7))], ContourFillRule.EvenOdd);
        return (new(Guid.NewGuid(), material),
            [Part(Rect(0, 0, 2, 3), [0, 90]), Part(Rect(0, 0, 2, 3), [0, 90]),
             Part(Rect(0, 0, 2, 3), [0, 90]), Part(Rect(0, 0, 3, 4), [0, 90])]);
    }

    private static NestingPart Part(PartGeometry geometry, double[] angles) =>
        new(new CutPartSpec(Guid.NewGuid(), geometry, [.. angles]));

    private static PartGeometry Rect(double x, double y, double right, double top) =>
        new([Loop(new(x, y), new(right, y), new(right, top), new(x, top))], [], ContourFillRule.EvenOdd);

    private static Contour Loop(params PointMm[] points) =>
        new(Guid.NewGuid(), true, points.Select((point, index) => new LineSegment(point, points[(index + 1) % points.Length])));

    private sealed class InlineProgress(Action<NestingSearchProgress> report) : IProgress<NestingSearchProgress>
    {
        public void Report(NestingSearchProgress value) => report(value);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long ticks;
        private ManualTimer? timer;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            timer = new ManualTimer(callback, state, ticks + dueTime.Ticks);

        public void Advance(TimeSpan time)
        {
            ticks += time.Ticks;
            timer?.Check(ticks);
        }

        private sealed class ManualTimer(TimerCallback callback, object? state, long due) : ITimer
        {
            private bool disposed;
            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

            public void Check(long time)
            {
                if (disposed || time < due)
                    return;
                disposed = true;
                callback(state);
            }

            public void Dispose() => disposed = true;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
