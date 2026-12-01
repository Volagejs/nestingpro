using System.Diagnostics;
using System.Runtime.InteropServices;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Nesting;

namespace NestingPro.CorelBridge;

internal static class CorelAcceptanceFixture
{
    public static void Run(string outputDirectory)
    {
        string directory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(directory);
        dynamic app = CorelDraw2026.Connect(allowActivation: true);
        object? previous = (int)app.Documents.Count > 0 ? (object)app.ActiveDocument : null;
        dynamic doc = app.CreateDocument();
        try
        {
            doc.Unit = 3;
            CheckApproval((object)app, doc, directory);
            CheckClosedSource((object)app, doc);
            Console.WriteLine("CorelDRAW acceptance passed: Turkish decimals, preview, Cancel, Apply, non-origin rotation, one Undo and closed-source rejection.");
            CheckBulkRead((object)app, doc);
            Console.WriteLine($"CorelDRAW {app.Version} acceptance passed: 1,000 native curves in the fixture drawing.");
        }
        finally
        {
            doc.Dirty = false;
            doc.Close();
            if (previous is not null && !(bool)((dynamic)previous).Active)
                ((dynamic)previous).Activate();
        }
    }

    private static void CheckBulkRead(object application, dynamic doc)
    {
        const int count = 1000;
        dynamic app = application;
        dynamic layer = doc.ActivePage.CreateLayer("Stage 13 bulk");
        var shapes = new List<object>(count);
        bool optimization = app.Optimization, events = app.EventsEnabled;
        try
        {
            app.Optimization = true;
            app.EventsEnabled = false;
            for (int i = 0; i < count; i++)
            {
                double x = 5 + i % 40 * 4, y = 5 + i / 40 * 5;
                dynamic shape = layer.CreateRectangle2(x, y, 2d, 3d);
                shape.ConvertToCurves();
                shapes.Add((object)shape);
            }
        }
        finally
        {
            app.Optimization = optimization;
            app.EventsEnabled = events;
        }
        doc.Dirty = false;
        double scale = app.ConvertUnits(1d, (int)doc.Unit, 3);
        long start = Stopwatch.GetTimestamp();
        // The scale test owns each native shape in one disposable document.
        // The interactive selection and its staleness guards are tested separately.
        ShapeSnapshot[] observed = shapes.Select(shape => CorelDraw2026.ReadShape(shape, scale)).ToArray();
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Check(observed.Select(shape => shape.StaticId).Distinct().Count() == count,
            "Native capture must preserve every object identity.");
        foreach (ShapeSnapshot shape in observed)
        {
            Check(shape.Status == ShapeReadStatus.Read && shape.Contours is [{ IsClosed: true } contour] &&
                contour.Segments.Length == 4 && contour.Segments.All(segment => segment is LineSegment),
                "Every 2 x 3 mm curve must be read as four native line segments.");
            PointMm[] corners = shape.Contours[0].Segments.Select(segment => segment.Start).ToArray();
            Check(Math.Abs(corners.Max(p => p.X) - corners.Min(p => p.X) - 2) < 0.0002 &&
                Math.Abs(corners.Max(p => p.Y) - corners.Min(p => p.Y) - 3) < 0.0002,
                "CorelDRAW returned an incorrect native dimension.");
        }
        Check(!(bool)doc.Dirty && (int)layer.Shapes.Count == count, "The read must be nonmutating.");
        Console.WriteLine(FormattableString.Invariant($"CorelDRAW native read, {count} curves: {elapsed:F2} ms."));
    }

    private static void CheckApproval(object application, dynamic doc, string directory)
    {
        dynamic layer = doc.ActivePage.CreateLayer("Stage 13 approval");
        dynamic rectangle = layer.CreateRectangle2(10d, 10d, 25d, 15d);
        rectangle.ConvertToCurves();
        rectangle.CreateSelection();
        doc.Dirty = false;
        var capture = new CorelWriteSession(application);
        int pages = doc.Pages.Count;
        string cancelled = Path.Combine(directory, $"cancel-{Guid.NewGuid():N}.svg");
        string approved = Path.Combine(directory, $"apply-{Guid.NewGuid():N}.svg");
        string[] options = ["rectangle", "--activate", "--width", "80,5", "--height", "60,25", "--padding", "2,75",
            "--gap", "2,0", "--context", capture.Context, "--apply"];
        TextReader priorInput = Console.In;
        try
        {
            using var cancel = new StringReader(Environment.NewLine);
            Console.SetIn(cancel);
            Check(CorelWriteCommand.Run([.. options, "--svg", cancelled]) == 0 && File.Exists(cancelled),
                "The cancelled native command must produce the shown preview.");
            Check((int)doc.Pages.Count == pages && (int)layer.Shapes.Count == 1 && !(bool)doc.Dirty,
                "A Cancel must preserve native drawing, shape count and dirty state.");

            using var apply = new StringReader("APPLY" + Environment.NewLine);
            Console.SetIn(apply);
            Check(CorelWriteCommand.Run([.. options, "--svg", approved]) == 0 && (int)doc.Pages.Count == pages + 1,
                "APPLY must write the displayed native preview.");
            dynamic output = doc.Pages[pages + 1];
            Check(Math.Abs((double)output.SizeWidth - 80.5) < 0.0002 &&
                Math.Abs((double)output.SizeHeight - 60.25) < 0.0002, "Turkish decimal sheet sizes were not retained.");
            dynamic result = output.Layers["Stage 13 approval"].Shapes[1];
            Check(Math.Abs((double)result.SizeWidth - 25) < 0.0002 && Math.Abs((double)result.SizeHeight - 15) < 0.0002,
                "Native vector size changed during Apply.");
            doc.Undo(1);
            Check((int)doc.Pages.Count == pages && (int)layer.Shapes.Count == 1,
                "One Undo must remove only the accepted layout.");
        }
        finally { Console.SetIn(priorInput); }

        var pivot = new PointMm(17.5, 14.5);
        var transform = new RigidTransform(new(12, 9), 90, pivot);
        // CorelDRAW can clear the selection when Undo removes a generated page.
        rectangle.CreateSelection();
        var part = new CorelWriteSession(application);
        WriteSource source = part.Sources.Single();
        var rotated = NativeCurveWriter.Transform(source.Curves, transform, default);
        PointMm start = source.Curves[0].Segments[0].Start;
        Check(rotated[0].Segments[0].Start == new PointMm(pivot.X - (start.Y - pivot.Y) + 12,
            pivot.Y + (start.X - pivot.X) + 9), "The non-origin pivot must be applied before translation.");
        var plan = new CorelWritePlan(part, [new("Pivot fixture", null,
            [new("Rotated acceptance vector", [new(source.Id, rotated, source.FillRule)])])], []);
        Check(part.Apply(plan) == 1, "The full native writer must read back a non-origin rotation.");
        doc.Undo(1);
        Check((int)layer.Shapes.Count == 1, "Native rotation output must support one Undo.");
    }

    private static void CheckClosedSource(object application, dynamic sentinel)
    {
        dynamic app = application;
        dynamic closed = app.CreateDocument();
        CorelWriteSession session;
        CorelWritePlan plan;
        try
        {
            closed.Unit = 3;
            dynamic rectangle = closed.ActiveLayer.CreateRectangle2(5d, 5d, 10d, 10d);
            rectangle.CreateSelection();
            session = new CorelWriteSession(application);
            plan = CorelWritePlanner.Layout(session, new(Mode: NestingMode.Rectangle));
        }
        finally
        {
            closed.Dirty = false;
            closed.Close();
        }
        sentinel.Activate();
        int pages = sentinel.Pages.Count, count = sentinel.ActivePage.Shapes.Count;
        sentinel.Dirty = false;
        try
        {
            session.Apply(plan);
            throw new InvalidOperationException("The closed source was incorrectly applied.");
        }
        catch (COMException) { }
        catch (InvalidOperationException error) when (error.Message.Contains("source document", StringComparison.OrdinalIgnoreCase)) { }
        Check((int)sentinel.Pages.Count == pages && (int)sentinel.ActivePage.Shapes.Count == count && !(bool)sentinel.Dirty,
            "The stale result must never affect another active document.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
