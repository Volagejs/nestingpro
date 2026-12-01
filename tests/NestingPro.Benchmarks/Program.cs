using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Nesting;
using NestingPro.SmartDivide;
using NestingPro.TestData;

bool quick = args is ["--quick", _];
if (args.Length != 1 && !quick)
{
    Console.Error.WriteLine("NestingPro.Benchmarks [--quick] report.json");
    return 2;
}

string output = Path.GetFullPath(args[^1]);
using var cancellation = new CancellationTokenSource();
using var process = Process.GetCurrentProcess();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
CancellationToken token = cancellation.Token;
int samples = quick ? 1 : 3;
var rows = new List<Run>();
int[] nestingScales = quick ? [10] : [10, 50, 100, 250, 500, 1000, 2000];
int[] contourScales = quick ? [10] : [10, 100, 500, 1000, 5000, 10000];
int[] cadScales = quick ? [10] : [10, 100, 500, 1000, 2000];

try
{
    foreach (bool trueShape in new[] { false, true })
    {
        MeasureNesting(10, trueShape, warmup: true);
        foreach (int size in nestingScales)
            MeasureNesting(size, trueShape);
    }
    Divide(SyntheticDrawings.Compound(10));
    foreach (int size in contourScales)
    {
        Contour[] drawing = SyntheticDrawings.Compound(size);
        Measure("Smart Divide", size, () => Divide(drawing));
    }
    Corners(10);
    foreach (int size in cadScales)
        Measure("CAD symmetric chamfer", size, () => Corners(size));

    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    process.Refresh();
    File.WriteAllText(output, JsonSerializer.Serialize(new Report(RuntimeInformation.OSDescription,
        RuntimeInformation.FrameworkDescription, RuntimeInformation.ProcessArchitecture.ToString(),
        Environment.ProcessorCount, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, process.PeakWorkingSet64, samples, rows),
        new JsonSerializerOptions { WriteIndented = true }));
    return 0;
}
catch (OperationCanceledException) when (token.IsCancellationRequested)
{
    Console.Error.WriteLine("Benchmark cancelled.");
    return 130;
}

void MeasureNesting(int size, bool trueShape, bool warmup = false)
{
    MultiSheetPart[] parts = SyntheticDrawings.Parts(size, repeatedContour: trueShape);
    StockSnapshot stock = SyntheticDrawings.Stock(size, smallSheets: trueShape);
    NestingMode mode = trueShape ? NestingMode.TrueShape : NestingMode.Rectangle;
    var placement = trueShape ? SyntheticDrawings.RepeatedClearance : SyntheticDrawings.Clearance;
    var options = new MultiSheetOptions(RetainRemnants: false, Placement: placement, Mode: mode);
    if (warmup)
        _ = Place();
    else
        Measure(trueShape ? "True Shape" : "Rectangle", size, Place);

    int Place()
    {
        var plan = MultiSheetNesting.Preview(stock, parts, options, token);
        if (plan.Unplaced.Length != 0 || plan.Sheets.Sum(sheet => sheet.Placements.Length) != size ||
            plan.Sheets.Any(sheet => !sheet.Validation.IsValid))
        {
            var sheet = new NestingSheet(Guid.NewGuid(), stock.Entries[0].Sheet.Geometry);
            TrueShapeResult single = trueShape ? TrueShapeNesting.Place(sheet, parts.Take(10).Select(item => item.Part),
                placement, token) : RectangleNesting.Place(sheet, parts.Take(10).Select(item => item.Part),
                placement, cancellationToken: token);
            throw new InvalidOperationException($"{mode} placed {size - plan.Unplaced.Length}/{size}. " +
                string.Join(", ", plan.Unplaced.Select(item => item.Reason).Distinct()) + ". Sample sheet findings: " +
                string.Join(", ", single.Validation.Findings.Select(item => item.Code).Distinct()));
        }
        return plan.Sheets.Length;
    }
}

int Divide(Contour[] contours)
{
    int size = contours.Length;
    var result = PhysicalPartDivider.Divide(contours, ContourFillRule.EvenOdd, 0.01, token);
    if (!result.Issues.IsEmpty || result.Parts.Length != (size + 2) / 3 ||
        result.Parts.Sum(part => part.OuterContours.Length + part.InnerContours.Length) != size)
        throw new InvalidOperationException("The partition must preserve the expected parts and every contour.");
    return result.Parts.Length;
}

int Corners(int size)
{
    PartGeometry[] parts = [SyntheticDrawings.Component(0), SyntheticDrawings.Component(1), SyntheticDrawings.Component(2)];
    var settings = new ChamferOptions(ChamferMode.Symmetric, 0.5);
    int corners = 0;
    for (int i = 0; i < size; i++)
    {
        token.ThrowIfCancellationRequested();
        ChamferResult result = CornerRelief.Chamfer(parts[i % parts.Length], settings, cancellationToken: token);
        if (result.Applied.IsEmpty || result.CutGeometry.InnerContours.Length != 2)
            throw new InvalidOperationException("The chamfer workload must modify the corners and retain both holes.");
        corners += result.Applied.Length;
    }
    return corners;
}

void Measure(string scenario, int size, Func<int> action)
{
    var timings = new List<Sample>(samples);
    for (int i = 0; i < samples; i++)
    {
        token.ThrowIfCancellationRequested();
        long allocated = GC.GetTotalAllocatedBytes(precise: true);
        TimeSpan cpu = process.TotalProcessorTime;
        long elapsed = Stopwatch.GetTimestamp();
        int produced = action();
        timings.Add(new(Stopwatch.GetElapsedTime(elapsed).TotalMilliseconds,
            (process.TotalProcessorTime - cpu).TotalMilliseconds, GC.GetTotalAllocatedBytes(precise: true) - allocated, produced));
    }
    Sample median = timings.OrderBy(timing => timing.ElapsedMs).ElementAt(timings.Count / 2);
    rows.Add(new(scenario, size, median, timings));
    Console.WriteLine(FormattableString.Invariant(
        $"{scenario,-22} {size,5}: {median.ElapsedMs,10:F2} ms, {median.CpuMs,10:F2} CPU ms, {median.AllocatedBytes / 1048576d,8:F2} MiB, output {median.Produced}"));
}

internal sealed record Sample(double ElapsedMs, double CpuMs, long AllocatedBytes, int Produced);
internal sealed record Run(string Scenario, int Inputs, Sample Median, IReadOnlyList<Sample> Samples);
internal sealed record Report(string OS, string Runtime, string Architecture, int LogicalProcessors,
    long AvailableMemoryBytes, long PeakWorkingSetBytes, int SamplesPerCase, IReadOnlyList<Run> Runs);
