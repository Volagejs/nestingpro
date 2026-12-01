namespace NestingPro.Presentation;

public sealed class PreviewCoordinator(IStudioBackend backend) : IDisposable
{
    private CancellationTokenSource? current;
    private long revision;
    private long acceptedRevision = -1;
    private StudioRequest? acceptedRequest;
    private StudioRequest? requested;
    public PreviewFrame? Frame { get; private set; }
    public bool IsCurrent => acceptedRevision == revision;
    public bool CanApply => IsCurrent && Frame?.CanApply == true && backend.IsDocument;

    public bool Replace(PreviewFrame original, PreviewFrame replacement)
    {
        if (!IsCurrent || !ReferenceEquals(Frame, original))
            return false;
        Frame = replacement;
        return true;
    }

    public void Invalidate()
    {
        revision++;
        requested = null;
        current?.Cancel();
    }

    public async Task<bool> RefreshAsync(StudioRequest request, TimeSpan delay)
    {
        current?.Cancel();
        var operation = new CancellationTokenSource();
        current = operation;
        requested = request with { Optimize = false };
        long started = ++revision;
        try
        {
            await Task.Delay(delay, operation.Token);
            PreviewFrame frame = await Task.Run(() => backend.Calculate(request, operation.Token), operation.Token);
            if (operation.IsCancellationRequested || started != revision)
                return false;
            Frame = frame;
            acceptedRevision = started;
            acceptedRequest = requested;
            return true;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { return false; }
        catch (Exception) when (started != revision || operation.IsCancellationRequested) { return false; }
        finally
        {
            if (ReferenceEquals(current, operation))
                current = null;
            operation.Dispose();
        }
    }

    public void Stop()
    {
        bool hasCurrentSettings = requested is not null && requested == acceptedRequest;
        current?.Cancel();
        if (hasCurrentSettings)
            acceptedRevision = ++revision;
    }

    public int Apply(bool acceptPartial)
    {
        if (!CanApply || Frame is not { } frame || frame.Partial && !acceptPartial)
            throw new InvalidOperationException("Apply requires the current verified preview and explicit partial approval.");
        int count = backend.Apply(frame);
        acceptedRevision = -1;
        acceptedRequest = null;
        return count;
    }

    public void Dispose() => Invalidate();
}
