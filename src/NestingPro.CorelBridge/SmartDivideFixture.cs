using System.Collections.Immutable;
using System.Xml.Linq;
using NestingPro.Core;

namespace NestingPro.CorelBridge;

internal static class SmartDivideFixture
{
    public static void Run()
    {
        object application = CorelDraw2026.Connect(allowActivation: true);
        InDocument(application, TestDivide);
        Console.WriteLine("Physical divide, stale preview, rollback, and Undo passed.");
        InDocument(application, TestRepair);
        Console.WriteLine("Approved compound repair and Undo passed.");
        InDocument(application, TestGroup);
        Console.WriteLine("Native group preservation passed.");
        InDocument(application, TestText);
        InDocument(application, TestMultipleCharacters);
        InDocument(application, TestIntersectingContours);
        InDocument(application, TestIndependentSelection);
        InDocument(application, TestParagraph);
        Console.WriteLine("CorelDRAW Smart Divide passed: preview, stale rejection, rollback, Bézier division, Undo, repair, group and text.");
    }

    private static void TestDivide(object application, object drawing)
    {
        dynamic app = application;
        dynamic document = drawing;
        dynamic layer = document.ActiveLayer;
        dynamic outline = Circle(layer, 25, 25, 10);
        dynamic hole = Circle(layer, 25, 25, 4);
        dynamic other = Circle(layer, 60, 25, 7);
        dynamic selection = app.CreateShapeRange();
        selection.Add(outline);
        selection.Add(hole);
        selection.Add(other);
        dynamic original = selection.Combine();
        original.FillMode = 0;
        original.Fill.ApplyUniformFill(app.CreateRGBColor(23, 71, 139));
        original.CreateSelection();

        var session = new SmartDivideSession(application);
        var plan = session.Preview(Options(SmartDivideOperation.Physical));
        Check(plan.Errors.IsEmpty && plan.Edits.Length == 1 && plan.HoleCount == 1 && plan.OuterCount == 2,
            "Physical preview should contain two parts and one hole. " + string.Join(" | ", plan.Errors));
        Check((int)layer.Shapes.Count == 1 && (int)original.Curve.SubPaths.Count == 3,
            "Preview and cancel leave the original compound unchanged.");
        XDocument svg = XDocument.Parse(SmartDivideCommand.RenderPreview(plan));
        XNamespace ns = "http://www.w3.org/2000/svg";
        Check(svg.Descendants(ns + "path").Count() == 3 && svg.Descendants(ns + "text").Count() == 3 &&
            svg.Descendants(ns + "path").All(path => path.Attribute("d")!.Value.Contains("C ")),
            "SVG preview must show original and both proposed parts using native cubic coordinates.");

        original.Move(0.25d, 0d);
        ExpectInvalid(() => session.Apply(plan), "Stale preview should be rejected.");
        Check((int)layer.Shapes.Count == 1, "Stale preview should not leave duplicates.");
        original.Move(-0.25d, 0d);

        session = new SmartDivideSession(application);
        plan = session.Preview(Options(SmartDivideOperation.Physical));
        ShapeEdit edit = plan.Edits[0];
        ImmutableArray<Contour> firstOutput = edit.Outputs[0];
        Contour existing = firstOutput[0];
        var altered = new Contour(existing.Id, true, existing.Segments.Select(segment => segment switch
        {
            LineSegment line => (CurveSegment)new LineSegment(Shift(line.Start), Shift(line.End)),
            CubicBezier b => new CubicBezier(Shift(b.Start), Shift(b.Control1), Shift(b.Control2), Shift(b.End)),
            _ => throw new InvalidOperationException("Unexpected segment in fixture.")
        }));
        var bad = plan with { Edits = [edit with { Outputs = edit.Outputs.SetItem(0, firstOutput.SetItem(0, altered)) }] };
        ExpectInvalid(() => session.Apply(bad), "Altered output must be rolled back.");
        Check((int)layer.Shapes.Count == 1, "Rollback should remove the duplicate.");

        original = layer.Shapes[1];
        original.CreateSelection();
        session = new SmartDivideSession(application);
        plan = session.Preview(Options(SmartDivideOperation.Physical));
        Check(session.Apply(plan) == 2, "Physical apply should create two shapes.");
        SelectionSnapshot result = CorelDraw2026.ReadSelection(application);
        Check(result.Shapes.Length == 2 && result.Shapes.Sum(shape => shape.Contours.Length) == 3 &&
            result.Shapes.All(shape => shape.Contours.All(path => path.Segments.All(segment => segment is CubicBezier))),
            "Native result should contain all three original cubic contours.");
        document.Undo(1);
        Check((int)layer.Shapes.Count == 1 && (int)layer.Shapes[1].Curve.SubPaths.Count == 3,
            "One Undo should restore the original compound.");
    }

    private static void TestRepair(object application, object drawing)
    {
        dynamic app = application;
        dynamic layer = ((dynamic)drawing).ActiveLayer;
        dynamic outer = Circle(layer, 25, 25, 10);
        dynamic inner = Circle(layer, 25, 25, 4);
        outer.ConvertToCurves();
        inner.ConvertToCurves();
        outer.Fill.ApplyUniformFill(app.CreateRGBColor(23, 71, 139));
        inner.Fill.ApplyUniformFill(app.CreateRGBColor(196, 30, 45));
        dynamic range = app.CreateShapeRange();
        range.Add(outer);
        range.Add(inner);
        range.CreateSelection();

        var session = new SmartDivideSession(application);
        var options = Options(SmartDivideOperation.Repair);
        var preview = session.Preview(options);
        Check(preview.Edits.IsEmpty && preview.Warnings.Any(warning => warning.Contains("Repair candidate")),
            "Repair should expose a candidate and require approval. " + string.Join(" | ", preview.Errors));
        (uint Outer, uint Hole) pair = (unchecked((uint)(int)outer.StaticID), unchecked((uint)(int)inner.StaticID));
        options = options with { Repairs = new HashSet<(uint, uint)> { pair } };
        Check(!session.Preview(options).Errors.IsEmpty, "Color change must have its own approval.");
        preview = session.Preview(options with { AcceptAppearanceChanges = true });
        Check(preview.Errors.IsEmpty && session.Apply(preview) == 1, "Approved repair should combine the two paths.");
        dynamic repaired = layer.Shapes[1];
        Check((int)layer.Shapes.Count == 1 && (int)repaired.Curve.SubPaths.Count == 2 &&
            (int)repaired.FillMode == 0, "Repair output should be one native compound with alternate fill.");
        ((dynamic)drawing).Undo(1);
        Check((int)layer.Shapes.Count == 2, "One Undo should restore separate shapes.");
    }

    private static void TestGroup(object application, object drawing)
    {
        dynamic app = application;
        dynamic layer = ((dynamic)drawing).ActiveLayer;
        dynamic range = app.CreateShapeRange();
        range.Add(Circle(layer, 20, 20, 7));
        range.Add(Circle(layer, 50, 20, 7));
        dynamic compound = range.Combine();
        dynamic groupItems = app.CreateShapeRange();
        groupItems.Add(compound);
        groupItems.Add(layer.CreateLineSegment(2d, 2d, 4d, 2d));
        dynamic group = groupItems.Group();
        group.CreateSelection();
        var session = new SmartDivideSession(application);
        var preview = session.Preview(Options(SmartDivideOperation.Physical));
        Check(preview.Errors.IsEmpty, "Group preview should permit an untouched open line. " + string.Join(" | ", preview.Errors));
        Check(session.Apply(preview) == 2 && (int)layer.Shapes.Count == 1 && (int)group.Shapes.Count == 3,
            "Smart Divide must retain the native group and open sibling.");
    }

    private static void TestText(object application, object drawing)
    {
        dynamic layer = ((dynamic)drawing).ActiveLayer;
        dynamic text = layer.CreateArtisticText(20d, 20d, "Ö");
        text.Text.Story.Font = "Arial";
        text.CreateSelection();
        var session = new SmartDivideSession(application);
        var physical = session.Preview(Options(SmartDivideOperation.Physical));
        var preserve = session.Preview(Options(SmartDivideOperation.Characters));
        Check(physical.OuterCount == 3 && physical.HoleCount == 1 && !physical.Errors.IsEmpty,
            "Editable Ö should expose three physical pieces and require confirmation. " + string.Join(" | ", physical.Errors));
        Check(preserve.Errors.IsEmpty && preserve.Edits.IsEmpty, "The known single editable character should stay together.");
        physical = session.Preview(Options(SmartDivideOperation.Physical) with { ConvertText = true });
        Check(physical.Errors.IsEmpty && session.Apply(physical) == 3, "Confirmed artistic text conversion should create three curves.");
        ((dynamic)drawing).Undo(1);
        dynamic currentLayer = ((dynamic)drawing).ActiveLayer;
        int count = currentLayer.Shapes.Count;
        string types = string.Join(",", Enumerable.Range(1, count).Select(i => (int)currentLayer.Shapes[i].Type));
        Check(count == 1 && types == "6", $"One Undo should restore editable text. Found {count} shape(s) of type {types}.");
    }

    private static void TestMultipleCharacters(object application, object drawing)
    {
        dynamic layer = ((dynamic)drawing).ActiveLayer;
        dynamic text = layer.CreateArtisticText(20d, 20d, "ÖA");
        text.Text.Story.Font = "Arial";
        text.CreateSelection();
        var session = new SmartDivideSession(application);
        SmartDividePlan plan = session.Preview(Options(SmartDivideOperation.Characters) with { ConvertText = true });
        Check(plan.Errors.IsEmpty && plan.Edits.Length == 1 && plan.Edits[0].Outputs.Length == 2,
            "Native character associations must retain Ö and A as two outputs. " + string.Join(" | ", plan.Errors));
        Check(session.Apply(plan) == 2, "Applying approved character grouping should create two curves.");
        SelectionSnapshot snapshot = CorelDraw2026.ReadSelection(application);
        Check(snapshot.Shapes.Select(shape => shape.Contours.Length).Order().SequenceEqual([2, 4]),
            "Character outputs should retain both holes and the two dots.");
    }

    private static void TestIntersectingContours(object application, object drawing)
    {
        dynamic app = application;
        dynamic layer = ((dynamic)drawing).ActiveLayer;
        dynamic range = app.CreateShapeRange();
        range.Add(Circle(layer, 20, 20, 8));
        range.Add(Circle(layer, 27, 20, 8));
        range.Add(Circle(layer, 55, 20, 8));
        range.Add(Circle(layer, 55, 20, 3));
        dynamic combined = range.Combine();
        combined.FillMode = 0;
        combined.CreateSelection();
        var session = new SmartDivideSession(application);
        SmartDividePlan plan = session.Preview(Options(SmartDivideOperation.Letters));
        Check(plan.Errors.IsEmpty && plan.Warnings.Length == 1 && session.Apply(plan) == 2,
            "Quick Smart Divide should keep the overlapping paths together and separate the disjoint part.");
        Check(CorelDraw2026.ReadSelection(application).Shapes.Select(shape => shape.Contours.Length).SequenceEqual([2, 2]),
            "Both the overlapping component and the hole should keep their original two paths.");
        ((dynamic)drawing).Undo(1);
        Check((int)layer.Shapes.Count == 1 && (int)layer.Shapes[1].Curve.SubPaths.Count == 4,
            "One Undo should restore the original four-path compound.");
    }

    private static void TestIndependentSelection(object application, object drawing)
    {
        dynamic app = application;
        dynamic layer = ((dynamic)drawing).ActiveLayer;
        dynamic overlapping = app.CreateShapeRange();
        overlapping.Add(Circle(layer, 20, 20, 8));
        overlapping.Add(Circle(layer, 27, 20, 8));
        dynamic retained = overlapping.Combine();
        uint retainedId = unchecked((uint)(int)retained.StaticID);
        dynamic disjoint = app.CreateShapeRange();
        disjoint.Add(Circle(layer, 55, 20, 8));
        disjoint.Add(Circle(layer, 80, 20, 8));
        dynamic selection = app.CreateShapeRange();
        selection.Add(retained);
        selection.Add(disjoint.Combine());
        selection.CreateSelection();

        var session = new SmartDivideSession(application);
        var plan = session.Preview(Options(SmartDivideOperation.Letters));
        Check(plan.Errors.IsEmpty && plan.Warnings.Length == 1 && session.Apply(plan, immediate: true) == 2,
            "An unseparable compound must not block an independent selected compound.");
        SelectionSnapshot result = CorelDraw2026.ReadSelection(application);
        Check(result.Shapes.Length == 3 && result.Shapes.Single(shape => shape.StaticId == retainedId).Contours.Length == 2,
            "Quick Smart Divide must retain the original unseparable object and select all results.");
    }

    private static void TestParagraph(object application, object drawing)
    {
        dynamic layer = ((dynamic)drawing).ActiveLayer;
        dynamic text = layer.CreateParagraphText(20d, 100d, 150d, 20d, "ÖÇ\rİA");
        text.Text.Story.Font = "Arial";
        text.CreateSelection();
        var session = new SmartDivideSession(application);
        var plan = session.Preview(Options(SmartDivideOperation.Letters) with { ConvertText = true });
        Check(plan.Errors.IsEmpty && session.Apply(plan, immediate: true) == 4,
            "Quick Smart Divide should split text that fits in a paragraph frame. " + string.Join(" | ", plan.Errors));
        Check(CorelDraw2026.ReadSelection(application).Shapes.Select(shape => shape.Contours.Length).Order()
            .SequenceEqual([2, 2, 2, 4]), "Paragraph characters should retain their accents and holes.");
        ((dynamic)drawing).Undo(1);
        Check((int)layer.Shapes.Count == 1 && (int)layer.Shapes[1].Type == 6,
            "One Undo should restore the editable paragraph.");
    }

    private static void InDocument(object application, Action<object, object> test)
    {
        dynamic app = application;
        object? previous = (int)app.Documents.Count == 0 ? null : (object)app.ActiveDocument;
        dynamic document = app.CreateDocument();
        try
        {
            document.Unit = 3;
            test(application, (object)document);
        }
        finally
        {
            document.Dirty = false;
            document.Close();
            if (previous is not null && !(bool)((dynamic)previous).Active)
                ((dynamic)previous).Activate();
        }
    }

    private static object Circle(object layer, double x, double y, double radius) =>
        (object)((dynamic)layer).CreateEllipse2(x, y, radius, radius, 0d, 360d, false);

    private static SmartDivideOptions Options(SmartDivideOperation operation) =>
        new(operation, new Dictionary<(uint, int), int>(), new HashSet<(uint, uint)>());

    private static PointMm Shift(PointMm p) => new(p.X + 0.5, p.Y);

    private static void ExpectInvalid(Action action, string description)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        throw new InvalidOperationException(description);
    }

    private static void Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException(description);
    }
}
