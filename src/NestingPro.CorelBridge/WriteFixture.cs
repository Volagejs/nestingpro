using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.Nesting;

namespace NestingPro.CorelBridge;

internal static class WriteFixture
{
    public static void Run()
    {
        dynamic app = CorelDraw2021.Connect(allowActivation: true);
        object? previous = (int)app.Documents.Count == 0 ? null : (object)app.ActiveDocument;
        dynamic doc = app.CreateDocument();
        try
        {
            doc.Unit = 4; // Centimetres
            doc.ReferencePoint = 8;
            doc.DrawingOriginX = 0.75;
            doc.DrawingOriginY = -0.5;
            dynamic page = doc.ActivePage;
            dynamic layer = page.CreateLayer("Fixture Cut");
            dynamic ellipse = layer.CreateEllipse2(2d, 3d, 0.6, 0.4, 0d, 360d, false);
            dynamic ring = layer.CreateRectangle2(5d, 2d, 2d, 2d);
            dynamic hole = layer.CreateRectangle2(5.3d, 2.3d, 0.8, 0.8);
            ellipse.ConvertToCurves();
            ring.ConvertToCurves();
            hole.ConvertToCurves();
            ring.Curve.AppendCurve(hole.Curve.GetCopy());
            hole.Delete();
            ring.FillMode = 0;
            ring.Fill.ApplyUniformFill(app.CreateRGBColor(42, 114, 187));
            ellipse.Fill.ApplyUniformFill(app.CreateRGBColor(190, 82, 54));
            ellipse.CreateSelection();
            ring.AddToSelection();
            doc.Dirty = false;

            var session = new CorelWriteSession((object)app);
            Check(new CorelWriteSession((object)app, session.Context).Sources.Length == 2, "VBA launch context must resolve the same selection.");
            try
            {
                _ = new CorelWriteSession((object)app, "-1:0:0:0");
                throw new InvalidOperationException("An unrelated launcher context was accepted.");
            }
            catch (InvalidOperationException error) when (error.Message.Contains("launcher", StringComparison.Ordinal)) { }
            var plan = CorelWritePlanner.Layout(session, new(Mode: NestingMode.TrueShape, Width: 70, Height: 50));
            Check(plan.Pages.Length == 1 && plan.Pages[0].Objects.Length == 2, "Expected two verified native placements.");
            int oldShapes = layer.Shapes.Count;
            int priorPageCount = doc.Pages.Count;
            bool optimization = app.Optimization, events = app.EventsEnabled;
            Check((int)doc.Pages.Count == priorPageCount && (int)layer.Shapes.Count == oldShapes && !(bool)doc.Dirty,
                "A preview must not mutate its source.");

            try
            {
                session.Apply(plan, fault: number =>
                {
                    if (number == 1)
                        throw new FixtureFailure();
                });
                throw new InvalidOperationException("The injected write failure did not fire.");
            }
            catch (FixtureFailure) { }
            Check((int)doc.Pages.Count == priorPageCount && (int)layer.Shapes.Count == oldShapes && !(bool)doc.Dirty,
                "Rollback must remove the partially written page and restore the original state.");
            Check((bool)app.Optimization == optimization && (bool)app.EventsEnabled == events, "Application flags must be restored.");
            Check(session.Apply(plan) == 2, "Both curves must be written successfully.");
            Check((int)doc.Unit == 4 && (int)doc.ReferencePoint == 8 && (double)doc.DrawingOriginX == 0.75 &&
                (double)doc.DrawingOriginY == -0.5 && (int)doc.ActivePage.Index == 1 &&
                (int)doc.SelectionRange.Count == 2, "Source unit, origin, page and selection must be preserved.");
            dynamic output = doc.Pages[priorPageCount + 1];
            Check((string)output.Name == "Nesting Pro 1", "Named output page was not written.");
            dynamic outputLayer = output.Layers["Fixture Cut"];
            Check((int)outputLayer.Shapes.Count == 2, "Original layer name and two output vectors must be present.");
            var result = new List<ImmutableArray<Contour>>();
            for (int i = 1; i <= (int)outputLayer.Shapes.Count; i++)
            {
                dynamic shape = outputLayer.Shapes[i];
                Check((int)shape.Type == 3, "Native output must be a curve.");
                result.Add(CorelDraw2021.ReadContours((object)shape.Curve, 10, (uint)i));
            }
            Check(result.Any(paths => paths.Length == 2) &&
                result.Any(paths => paths.Any(path => path.Segments.All(segment => segment is CubicBezier))),
                "Bezier control points and the hole must survive document writing.");
            doc.Undo(1);
            Check((int)doc.Pages.Count == priorPageCount && (int)layer.Shapes.Count == oldShapes,
                "One Undo must remove the complete result and keep the sources.");

            ring.CreateSelection();
            var stale = new CorelWriteSession((object)app);
            var stalePlan = CorelWritePlanner.Layout(stale, new(Mode: NestingMode.Rectangle, Width: 70, Height: 50));
            dynamic unrelated = app.CreateDocument();
            try
            {
                try
                {
                    stale.Apply(stalePlan);
                    throw new InvalidOperationException("The plan was applied to another document.");
                }
                catch (InvalidOperationException error) when (error.Message.Contains("source document", StringComparison.Ordinal)) { }
            }
            finally
            {
                unrelated.Dirty = false;
                unrelated.Close();
                doc.Activate();
            }
            ring.Move(0.1, 0);
            try
            {
                stale.Apply(stalePlan);
                throw new InvalidOperationException("A moved source was applied.");
            }
            catch (InvalidOperationException error) when (error.Message.Contains("changed", StringComparison.Ordinal)) { }
            Check((int)doc.Pages.Count == priorPageCount, "Stale rejection must not create an output page.");

            var group = app.CreateShapeRange();
            group.Add(ellipse);
            group.Add(ring);
            dynamic originalGroup = group.Group();
            originalGroup.CreateSelection();
            var multiply = new CorelWriteSession((object)app);
            var copies = CorelWritePlanner.Layout(multiply, new(Mode: NestingMode.Rectangle, Width: 200, Height: 80, Copies: 2));
            Check(multiply.Apply(copies) == 4, "Two group copies must preserve their two constituent vectors.");
            Check((int)originalGroup.Shapes.Count == 2, "The original group must stay intact.");
            doc.Undo(1);
            Check((int)doc.Pages.Count == priorPageCount, "One Undo must remove both group copies.");

            dynamic corner = layer.CreateRectangle2(8d, 3d, 2d, 2d);
            corner.CreateSelection();
            var cad = new CorelWriteSession((object)app);
            var chamfer = CorelWritePlanner.Cad(cad, "chamfer", 2);
            int beforeCad = layer.Shapes.Count;
            Check(cad.Apply(chamfer) == 1 && (int)layer.Shapes.Count == beforeCad + 1, "CAD must create a native cut vector in the source layer.");
            doc.Undo(1);
            Check((int)layer.Shapes.Count == beforeCad, "One Undo must remove the CAD result and keep the source.");

            dynamic custom = layer.CreateRectangle2(10d, 5d, 7d, 6d);
            custom.CreateSelection();
            corner.AddToSelection();
            var customSession = new CorelWriteSession((object)app);
            var customPlan = CorelWritePlanner.Layout(customSession, new(Containers: new HashSet<uint> { unchecked((uint)(int)custom.StaticID) }));
            Check(customSession.Apply(customPlan) == 1, "The selected container must be omitted from the part list.");
            dynamic customPage = doc.Pages[priorPageCount + 1];
            bool guide = false;
            for (int i = 1; i <= (int)customPage.Layers.Count; i++)
            {
                dynamic candidateLayer = customPage.Layers[i];
                if (((string)candidateLayer.Name).StartsWith("Nesting Pro sheet ", StringComparison.Ordinal))
                    guide = !(bool)candidateLayer.Printable && (int)candidateLayer.Shapes.Count == 1;
            }
            Check(guide, "Custom material must be visible as a nonprinting vector boundary.");
            doc.Undo(1);
            Check((int)doc.Pages.Count == priorPageCount, "Undo must remove the custom result and boundary together.");
            Console.WriteLine("CorelDRAW native write passed: contours/holes, cubic points, style, layer, copies, CAD, custom boundary, units, document/source staleness, rollback and one Undo.");
        }
        finally
        {
            doc.Dirty = false;
            doc.Close();
            if (previous is not null && !(bool)((dynamic)previous).Active)
                ((dynamic)previous).Activate();
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class FixtureFailure : Exception;
}
