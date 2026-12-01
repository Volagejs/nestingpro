using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Kerf;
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
            CheckPreparedLayout((object)app, doc, layer);
            CheckCharacters((object)app, doc, layer);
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

    private static void CheckCharacters(object app, dynamic doc, dynamic layer)
    {
        dynamic text = layer.CreateArtisticText(2d, 4d, "ÖA");
        text.CreateSelection();
        var session = new CorelWriteSession(app);
        var grouping = new SmartDivideOptions(SmartDivideOperation.Characters, new Dictionary<(uint, int), int>(),
            new HashSet<(uint, uint)>(), ConvertText: true);
        var options = new WriteLayoutOptions(Width: 120, Height: 70, Gap: 2, Padding: 2,
            Preparation: new(Divide: grouping, ConvertText: true));
        doc.Dirty = false;
        var draft = CorelWritePlanner.PreviewLayout(session, session.Sources, session.CurrentSize, options);
        Check(draft.Positions.Length == 2 && !(bool)doc.Dirty, "The two native characters must remain separate and intact in preview.");
        int pages = doc.Pages.Count;
        Check(session.Apply(draft.ToWritePlan()) == 2 && (string)text.Text.Story.Text == "ÖA",
            "Character groups must be written as two curves while keeping the editable text source.");
        doc.Undo(1);
        Check((int)doc.Pages.Count == pages && (string)text.Text.Story.Text == "ÖA", "Undo must preserve the original editable text.");
        Console.WriteLine("Stage 12 CorelDRAW artistic text passed: native character association, vector write and one Undo.");
    }

    private static void CheckPreparedLayout(object app, dynamic doc, dynamic layer)
    {
        dynamic compound = layer.CreateRectangle2(1d, 8d, 3d, 3d);
        dynamic extra = layer.CreateRectangle2(5d, 8d, 2d, 2d);
        dynamic inner = layer.CreateRectangle2(2d, 9d, 1d, 1d);
        compound.ConvertToCurves();
        extra.ConvertToCurves();
        inner.ConvertToCurves();
        compound.Curve.AppendCurve(extra.Curve.GetCopy());
        extra.Delete();
        compound.FillMode = 0;
        compound.CreateSelection();
        inner.AddToSelection();
        uint outerId = unchecked((uint)(int)compound.StaticID), holeId = unchecked((uint)(int)inner.StaticID);
        // Repair operates on isolated curves. The compound fixture covers separation in a second pass.
        dynamic outline = layer.CreateRectangle2(1d, 8d, 3d, 3d);
        outline.ConvertToCurves();
        outline.CreateSelection();
        inner.AddToSelection();
        var fixture = new CorelWriteSession(app);
        uint repairId = unchecked((uint)(int)outline.StaticID);
        var repairs = new SmartDivideOptions(SmartDivideOperation.Repair, new Dictionary<(uint, int), int>(),
            new HashSet<(uint, uint)> { (repairId, holeId) }, AcceptAppearanceChanges: true);
        var repair = CorelWritePlanner.PreviewLayout(fixture, fixture.Sources, fixture.CurrentSize,
            new(Width: 150, Height: 110, Padding: 2, Preparation: new(Repair: repairs)));
        Check(repair.Positions.Length == 1 && repair.ToWritePlan().Pages[0].Objects[0].Curves[0].Contours.Length == 2,
            "A confirmed repair must make one part with the original hole path.");

        compound.Curve.AppendCurve(inner.Curve.GetCopy());
        compound.CreateSelection();
        var session = new CorelWriteSession(app);
        var divide = repairs with { Operation = SmartDivideOperation.Physical, Repairs = new HashSet<(uint, uint)>() };
        var options = new WriteLayoutOptions(Width: 150, Height: 110, Gap: 2, Padding: 2, Rotate: true,
            Preparation: new(Divide: divide, Chamfer: new(ChamferMode.Symmetric, 1),
                LeadOutMm: 1, Kerf: new(new KerfTool.Laser(0.4))));
        doc.Dirty = false;
        int pages = doc.Pages.Count, shapes = layer.Shapes.Count;
        CorelLayoutDraft draft = Task.Run(() => CorelWritePlanner.PreviewLayout(session, session.Sources,
            session.CurrentSize, options)).GetAwaiter().GetResult();
        Check(draft.Unplaced == 0 && draft.Positions.Length == 2 && draft.Statistics(default).Single().PartsAreaMm2 > 1100,
            "Physical parts, their hole and compensated paths must fit and contribute to measured stock.");
        var move = draft.Positions.First();
        draft.Move(move.PartId, move.SheetId, new(110, 65), 90);
        Check(draft.CanUndo && draft.PositionAt(move.PartId, draft.Positions.Single(item => item.PartId == move.PartId).Transform)
            == new PointMm(110, 65), "Manual coordinates and rotation must reach the final native plan.");
        var plan = draft.ToWritePlan();
        Check(plan.Pages.Single().Objects.All(item => item.Curves.Length == 2 &&
            item.Curves.All(vector => vector.SourceId == outerId && vector.Toolpath)) &&
            plan.Pages.Single().Objects.Any(item => item.Curves.Any(vector => vector.Contours.Count(path => path.IsClosed) == 2)),
            "Only compensated cut contours and separate leads may reach native output, including the hole.");
        Check((int)doc.Pages.Count == pages && (int)layer.Shapes.Count == shapes && !(bool)doc.Dirty,
            "Preparation and manual editing must leave the CorelDRAW source untouched.");
        try
        {
            session.Apply(plan, fault: count => { if (count == 2) throw new FixtureFailure(); });
            throw new InvalidOperationException("The prepared write failure was not injected.");
        }
        catch (FixtureFailure) { }
        Check((int)doc.Pages.Count == pages && (int)layer.Shapes.Count == shapes && !(bool)doc.Dirty,
            "Failure while writing prepared curves must restore the whole document.");
        Check(session.Apply(plan) == 4, "Two real closed cut vectors and two open leads must be written and verified.");
        doc.Undo(1);
        Check((int)doc.Pages.Count == pages && (int)layer.Shapes.Count == shapes && (int)compound.Curve.SubPaths.Count == 3,
            "One Undo must remove the prepared output and retain all three source subpaths.");
        dynamic invalid = layer.CreateLineSegment(1d, 14d, 3d, 14d);
        compound.CreateSelection();
        invalid.AddToSelection();
        var partialSession = new CorelWriteSession(app);
        var partialDraft = CorelWritePlanner.PreviewLayout(partialSession, partialSession.Sources, partialSession.CurrentSize,
            options with { Preparation = new(Divide: divide, SkipInvalid: true) });
        Check(partialDraft.Unplaced == 1 && partialDraft.Positions.Length == 2 && partialDraft.ToWritePlan().Partial,
            "The requested skip must keep the valid geometry and flag a partial preview.");
        try
        {
            partialSession.Apply(partialDraft.ToWritePlan());
            throw new InvalidOperationException("A partial write was accepted without approval.");
        }
        catch (InvalidOperationException error) when (error.Message.Contains("explicit consent", StringComparison.Ordinal)) { }
        Check((int)doc.Pages.Count == pages, "A declined partial plan must leave the drawing untouched.");
        Console.WriteLine("Stage 12 CorelDRAW native write passed: explicit hole repair, physical separation, chamfer, compensated contours, open leads, manual 90-degree placement, measured stock, source preservation, rollback and one Undo.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class FixtureFailure : Exception;
}
