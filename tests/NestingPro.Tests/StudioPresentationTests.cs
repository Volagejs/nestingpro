using NestingPro.Presentation;

namespace NestingPro.Tests;

public sealed class StudioPresentationTests
{
    [Fact]
    public void ReferencePresetUsesTheActualSheetSizesAndIndependentClearances()
    {
        StudioPreset preset = StudioPreset.Default;
        Assert.Equal("150x300 krom", preset.Name);
        Assert.Equal(1490, preset.Width);
        Assert.Equal(2990, preset.Height);
        Assert.Equal(10, preset.EdgePadding);
        Assert.Equal(2, preset.Gap);
        Assert.Equal((SearchMode.Time, 15, 1), (preset.Search, preset.Seconds, preset.Count));
        Assert.Null(StudioPreset.BuiltIn.Single(item => item.Name == "Corner Extension 2.750 mm").SizeType);
        Assert.All(StudioPreset.BuiltIn, item => item.Validate());
    }

    [Theory]
    [InlineData(StudioLanguage.Turkish, "2,750", 2.75)]
    [InlineData(StudioLanguage.English, "2.750", 2.75)]
    [InlineData(StudioLanguage.Turkish, "2.50", 2.5)]
    [InlineData(StudioLanguage.English, "2,50", 2.5)]
    public void DecimalEntryAcceptsTurkishAndEnglish(StudioLanguage language, string value, double expected)
    {
        Assert.True(StudioPreset.TryNumber(value, language, out double result));
        Assert.Equal(expected, result);
        Assert.False(StudioPreset.TryNumber("NaN", language, out _));
        Assert.False(StudioPreset.TryNumber("Infinity", language, out _));
        Assert.False(StudioPreset.TryNumber("1,000.23", language, out _));
    }

    [Fact]
    public void PresetsAndLastWorkspaceRoundTripAndExportDoesNotOverwrite()
    {
        string folder = Path.Combine(Path.GetTempPath(), "nestingpro-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PresetStore(folder);
            Assert.Equal(StudioPreset.BuiltIn.ToArray(), store.Load().ToArray());
            StudioPreset customized = StudioPreset.Default with { Name = "Özel ahşap", Width = 800, Gap = 2.75,
                CadMethod = CadMethod.TBone, Grid = true };
            store.Save(customized);
            Assert.Equal(customized, store.Load().Single(item => item.Name == customized.Name));
            var settings = new WorkspaceSettings(StudioLanguage.English, StudioTheme.Light, 1200, 720, customized);
            store.SaveSettings(settings);
            Assert.Equal(settings, store.LoadSettings());
            string share = Path.Combine(folder, "share.json");
            store.Export(customized, share);
            Assert.Equal(customized, store.Import(share));
            Assert.Throws<IOException>(() => store.Export(customized with { Width = 700 }, share));
            Assert.Equal(customized, store.Import(share));
            File.WriteAllText(share, """{"Name":"Broken","Width":-1}""");
            Assert.Throws<ArgumentException>(() => store.Import(share));
            Assert.Equal(customized, store.Load().Single(item => item.Name == customized.Name));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                foreach (string file in Directory.EnumerateFiles(folder))
                    File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }

    [Fact]
    public async Task EditsCancelOlderWorkAndInvalidateApplyUntilTheNewResultArrives()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var backend = new Backend((request, token) =>
        {
            if (request.Preset.Count == 1)
            {
                entered.SetResult();
                if (!release.Wait(TimeSpan.FromSeconds(30)))
                    throw new TimeoutException("The newer preview was not verified in time.");
                token.ThrowIfCancellationRequested();
            }
            return Result(request.Preset.Count);
        });
        using var coordinator = new PreviewCoordinator(backend);

        Task<bool> first = coordinator.RefreshAsync(new(StudioTool.TrueShape, StudioPreset.Default), TimeSpan.Zero);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var second = new StudioRequest(StudioTool.TrueShape, StudioPreset.Default with { Count = 2 });
        try
        {
            Assert.True(await coordinator.RefreshAsync(second, TimeSpan.Zero));
            Assert.Equal(2, coordinator.Frame!.Placed);
            Assert.True(coordinator.CanApply);
        }
        finally { release.Set(); }

        Assert.False(await first);
        coordinator.Invalidate();
        Assert.Equal(2, coordinator.Frame!.Placed);
        Assert.False(coordinator.CanApply);
        Assert.Throws<InvalidOperationException>(() => coordinator.Apply(false));
    }

    [Fact]
    public async Task StopKeepsThePreviouslyVerifiedFrameAndPartialRequiresConsent()
    {
        Action stopActivePreview = null!;
        var backend = new Backend((request, token) =>
        {
            if (request.Optimize)
            {
                stopActivePreview();
                token.ThrowIfCancellationRequested();
            }
            return Result(2, partial: true);
        });
        using var coordinator = new PreviewCoordinator(backend);
        stopActivePreview = coordinator.Stop;
        var request = new StudioRequest(StudioTool.TrueShape, StudioPreset.Default);
        Assert.True(await coordinator.RefreshAsync(request, TimeSpan.Zero));
        Assert.Throws<InvalidOperationException>(() => coordinator.Apply(false));
        Assert.False(await coordinator.RefreshAsync(request with { Optimize = true }, TimeSpan.Zero));
        Assert.Equal(2, coordinator.Frame!.Placed);
        Assert.True(coordinator.CanApply);
        Assert.Equal(2, coordinator.Apply(true));
        Assert.False(coordinator.CanApply);
    }

    [Fact]
    public async Task AManualEditFromAnotherRevisionCannotReplaceOrApplyOverTheNewPreview()
    {
        using var coordinator = new PreviewCoordinator(new Backend((request, _) => Result(request.Preset.Count)));
        var settings = new StudioRequest(StudioTool.TrueShape, StudioPreset.Default);
        Assert.True(await coordinator.RefreshAsync(settings, TimeSpan.Zero));
        var first = coordinator.Frame!;
        var draft = first with { Placed = 3 };
        Assert.True(coordinator.Replace(first, draft));
        Assert.False(coordinator.Replace(first, first));
        coordinator.Invalidate();
        Assert.False(coordinator.Replace(draft, draft with { Placed = 30 }));
        Assert.Throws<InvalidOperationException>(() => coordinator.Apply(false));
        Assert.True(await coordinator.RefreshAsync(settings with { Preset = settings.Preset with { Count = 2 } }, TimeSpan.Zero));
        Assert.False(coordinator.Replace(draft, draft with { Placed = 200 }));
        Assert.Equal(2, coordinator.Apply(false));
    }

    private static PreviewFrame Result(int placed, bool partial = false) =>
        new([], [], [], placed, partial ? 1 : 0, 1, default, true, partial, new object());

    private sealed class Backend(Func<StudioRequest, CancellationToken, PreviewFrame> compute) : IStudioBackend
    {
        public bool IsDocument => true;
        public PreviewFrame Calculate(StudioRequest request, CancellationToken cancellationToken) => compute(request, cancellationToken);
        public int Apply(PreviewFrame frame) => frame.Placed;
    }
}
