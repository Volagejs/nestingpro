using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using NestingPro.Core;
using NestingPro.Geometry.Validation;

namespace NestingPro.CorelBridge;

internal enum SmartDivideOperation { Physical, Characters, Repair, Letters }

internal sealed record SmartDivideOptions(SmartDivideOperation Operation,
    IReadOnlyDictionary<(uint Shape, int Subpath), int> CharacterGroups,
    IReadOnlySet<(uint Outer, uint Hole)> Repairs, bool AcceptAppearanceChanges = false,
    bool ConvertText = false, double GeometryToleranceMm = 0.01);

internal sealed record SmartDividePlan(ImmutableArray<ShapeEdit> Edits, ImmutableArray<string> Warnings,
    ImmutableArray<string> Errors, ImmutableArray<ShapeInput> Inputs, int OuterCount, int HoleCount, TimeSpan Elapsed)
{
    internal SmartDivideSession? Owner { get; init; }
    public int OriginalCount => Inputs.Length;
    public int ProposedCount => OriginalCount + Edits.Sum(edit => edit.Outputs.Length - 1 - edit.ConsumedHoles.Length);
}

internal sealed record ShapeEdit(ShapeInput Source, ImmutableArray<ImmutableArray<Contour>> Outputs,
    ImmutableArray<ShapeInput> ConsumedHoles);

internal sealed record ShapeInput(uint Id, uint ParentId, string Layer, int LayerIndex, int Type,
    int ZOrder, ContourFillRule FillRule, StyleKey Style, SourceRestrictions Restrictions,
    string? Text, ImmutableArray<Contour> Contours, ImmutableArray<int> CharactersByPath, string? TextError = null);

internal sealed record StyleKey(int FillType, string? FillColor, int OutlineType, string? OutlineColor,
    double OutlineWidth, bool FillOverprint, bool OutlineOverprint, string OutlinePen = "");

internal sealed class SmartDivideSession
{
    private readonly object app;
    private readonly object document;
    private readonly DocumentKey key;
    private readonly double scale;
    private readonly Dictionary<uint, object> nativeShapes = [];
    private readonly List<uint> roots = [];
    private readonly List<ShapeInput> inputs = [];
    private readonly IReadOnlySet<uint>? deferTextContours;

    public SmartDivideSession(object application) : this(application, null) { }

    private SmartDivideSession(object application, IReadOnlySet<uint>? deferTextContours)
    {
        CorelDraw2026.EnsureSta();
        app = application;
        this.deferTextContours = deferTextContours;
        dynamic nativeApp = app;
        if ((int)nativeApp.VersionMajor != 27 || (int)nativeApp.Documents.Count == 0)
            throw new InvalidOperationException("An active CorelDRAW 2026 document is required.");

        document = (object)nativeApp.ActiveDocument;
        key = ReadDocumentKey();
        scale = (double)nativeApp.ConvertUnits(1d, key.Unit, 3);
        if (!double.IsFinite(scale) || scale <= 0)
            throw new InvalidOperationException("CorelDRAW returned an invalid unit conversion.");
        if (((dynamic)document).ActivePowerClip is not null)
            throw new InvalidOperationException("Finish editing the active PowerClip before Smart Divide.");

        dynamic selection = ((dynamic)document).SelectionRange;
        for (int i = 1; i <= (int)selection.Count; i++)
        {
            object shape = (object)selection[i];
            uint id = Id(shape);
            roots.Add(id);
            Capture(shape, ParentId(shape), SourceRestrictions.None);
        }
        if (ReadDocumentKey() != key)
            throw new InvalidOperationException("The source document or drawing coordinates changed while taking the preview snapshot.");
    }

    public SmartDividePlan Preview(SmartDivideOptions options, CancellationToken token = default)
    {
        SmartDividePlan plan = SmartDividePlanner.Build(inputs, options, token);
        return plan with { Owner = this };
    }

    public int Apply(SmartDividePlan plan, bool immediate = false)
    {
        CorelDraw2026.EnsureSta();
        if (!ReferenceEquals(plan.Owner, this))
            throw new InvalidOperationException("Preview belongs to another Smart Divide session.");
        if (!plan.Errors.IsEmpty)
            throw new InvalidOperationException("Resolve the Smart Divide preview errors before applying.");
        if (plan.Edits.IsEmpty)
            return 0;

        EnsureUnchanged(immediate ? plan.Edits.Where(edit => edit.Source.Type == 6)
            .Select(edit => edit.Source.Id).ToHashSet() : null);
        dynamic nativeDoc = document;
        dynamic corel = app;
        bool priorOptimization = corel.Optimization;
        var outputBySource = new Dictionary<uint, List<object>>();
        var removed = new HashSet<uint>();
        bool changed = false;
        bool groupOpen = false;
        try
        {
            corel.Optimization = true;
            nativeDoc.BeginCommandGroup("Nesting Pro – Smart Divide");
            groupOpen = true;
            foreach (ShapeEdit edit in plan.Edits)
            {
                dynamic source = nativeShapes[edit.Source.Id];
                dynamic template = source;
                bool convertedText = edit.Source.Type == 6;
                if (convertedText)
                {
                    template = source.Duplicate(0d, 0d);
                    changed = true;
                    template.CreateSelection();
                    template.ConvertToCurves();
                    if ((int)template.Type != 3)
                    {
                        // Some CorelDRAW builds replace the selected Automation wrapper when converting text.
                        dynamic converted = nativeDoc.SelectionRange;
                        if ((int)converted.Count == 1 && (int)converted[1].Type == 3)
                            template = converted[1];
                    }
                    if ((int)template.Type != 3 || ParentId((object)template) != edit.Source.ParentId)
                        throw new InvalidOperationException("CorelDRAW dönüştürülen metni önizlemeyle eşleştiremedi.");
                }

                int[]? order = MatchPathOrder(edit.Source.Contours, ReadNativeCurve((object)template, edit.Source.Id), convertedText);
                if (order is null)
                    throw new InvalidOperationException("CorelDRAW eğrileri önizlemeyle eşleştiremedi.");
                dynamic paths = template.Curve.SubPaths;
                var pathIndexes = order.Select((sourceIndex, nativeIndex) => (sourceIndex, nativeIndex))
                    .ToDictionary(pair => edit.Source.Contours[pair.sourceIndex].Id, pair => pair.nativeIndex + 1);
                var output = new List<object>();
                foreach (ImmutableArray<Contour> contours in edit.Outputs)
                {
                    dynamic result = template.Duplicate(0d, 0d);
                    changed = true;
                    int outputType = result.Type;
                    uint outputParent = ParentId((object)result);
                    if (outputType != 3 || outputParent != edit.Source.ParentId)
                        throw new InvalidOperationException($"CorelDRAW returned shape type {outputType} in group {outputParent}, expected curve in group {edit.Source.ParentId}.");

                    if (edit.ConsumedHoles.IsEmpty)
                    {
                        dynamic piece = corel.CreateCurve(nativeDoc);
                        foreach (Contour contour in contours)
                            piece.AppendCurve(paths[pathIndexes[contour.Id]].GetCopy());
                        result.Curve.CopyAssign(piece);
                    }
                    else
                    {
                        foreach (ShapeInput hole in edit.ConsumedHoles)
                        {
                            dynamic nativeHole = nativeShapes[hole.Id];
                            result.Curve.AppendCurve(nativeHole.Curve.GetCopy());
                            removed.Add(hole.Id);
                        }
                        result.FillMode = 0; // cdrFillAlternate for the explicitly approved hole repair.
                    }

                    result.OrderFrontOf(source);
                    ContourFillRule expectedRule = edit.ConsumedHoles.IsEmpty ? edit.Source.FillRule : ContourFillRule.EvenOdd;
                    if (MatchPathOrder(contours, ReadNativeCurve((object)result, edit.Source.Id), convertedText) is null ||
                        DecodeFillRule((int)result.FillMode, edit.Source.Id) != expectedRule ||
                        ReadStyle((object)result) != edit.Source.Style ||
                        (int)result.Layer.Index != edit.Source.LayerIndex)
                        throw new InvalidOperationException("CorelDRAW output did not preserve the original geometry and appearance.");
                    output.Add((object)result);
                }
                if (convertedText)
                    template.Delete();
                removed.Add(edit.Source.Id);
                outputBySource.Add(edit.Source.Id, output);
            }

            foreach (uint id in removed)
                ((dynamic)nativeShapes[id]).Delete();

            dynamic selection = corel.CreateShapeRange();
            foreach (uint root in roots)
            {
                if (outputBySource.TryGetValue(root, out List<object>? replacements))
                {
                    foreach (object shape in replacements)
                        selection.Add((dynamic)shape);
                }
                else if (!removed.Contains(root))
                    selection.Add((dynamic)nativeShapes[root]);
            }
            selection.CreateSelection();
            nativeDoc.EndCommandGroup();
            groupOpen = false;
        }
        catch (Exception operationError)
        {
            try
            {
                if (groupOpen)
                    nativeDoc.EndCommandGroup();
                if (changed)
                    nativeDoc.Undo(1);
            }
            catch (Exception rollbackError)
            {
                throw new AggregateException("Smart Divide failed and CorelDRAW could not confirm rollback.",
                    operationError, rollbackError);
            }
            throw;
        }
        finally
        {
            corel.Optimization = priorOptimization;
            if (!priorOptimization)
                corel.Refresh();
        }
        return outputBySource.Values.Sum(shapes => shapes.Count);
    }

    private void Capture(object shape, uint parent, SourceRestrictions inherited)
    {
        dynamic native = shape;
        uint id = Id(shape);
        if (!nativeShapes.TryAdd(id, shape))
            throw new InvalidOperationException("CorelDRAW selection contains a duplicate shape identifier.");

        SourceRestrictions restrictions = ReadRestrictions(shape) | inherited;
        if ((int)native.Type == 7 && restrictions == SourceRestrictions.None && (int)native.Shapes.Count > 0)
        {
            dynamic children = native.Shapes;
            for (int i = 1; i <= (int)children.Count; i++)
                Capture((object)children[i], id, restrictions);
            return;
        }

        inputs.Add(ReadInput(shape, parent, restrictions));
    }

    private ShapeInput ReadInput(object shape, uint parent, SourceRestrictions restrictions)
    {
        dynamic native = shape;
        int type = native.Type;
        uint id = Id(shape);
        if (type == 7)
            restrictions |= SourceRestrictions.InvalidGroup;

        string layer = native.Layer.Name;
        int layerIndex = native.Layer.Index;
        int order = native.ZOrder;
        if (restrictions != SourceRestrictions.None || type is not (3 or 6))
            return new ShapeInput(id, parent, layer, layerIndex, type, order, ContourFillRule.EvenOdd,
                new StyleKey(0, null, 0, null, 0, false, false), restrictions, null, [], []);

        ContourFillRule fillRule = DecodeFillRule((int)native.FillMode, id);
        var style = ReadStyle(shape);
        if (style.FillType is not (0 or 1))
            restrictions |= SourceRestrictions.Effect;

        ImmutableArray<Contour> contours = [];
        ImmutableArray<int> characters = [];
        string? value = null;
        string? textError = null;
        if (restrictions == SourceRestrictions.None && type == 3)
            contours = ReadNativeCurve(shape, id);
        if (restrictions == SourceRestrictions.None && type == 6)
        {
            value = native.Text.Story.Text;
            if ((int)native.Text.Type != 0 && ((bool)native.Text.Overflow || (int)native.Text.FramesInLink > 1))
                textError = "Metin çerçeveye sığmıyor veya başka bir çerçeveye bağlı.";
            else if (deferTextContours?.Contains(id) != true)
            {
                try
                {
                    (contours, fillRule, characters) = ReadArtisticText(app, document, shape, id, value, key.Unit, key.OriginX, key.OriginY, scale);
                }
                catch (Exception error) when (error is COMException or RuntimeBinderException or InvalidOperationException)
                {
                    textError = error is InvalidOperationException ? error.Message : "CorelDRAW bu metnin eğrilerini okuyamadı.";
                }
            }
        }

        return new ShapeInput(id, parent, layer, layerIndex, type, order, fillRule, style, restrictions,
            value, contours, characters, textError);
    }

    internal static (ImmutableArray<Contour> Contours, ContourFillRule FillRule, ImmutableArray<int> Characters)
        ReadArtisticText(object app, object document, object shape, uint id, string value, int unit, double originX,
            double originY, double scale)
    {
        dynamic source = shape;
        dynamic sourceDocument = document;
        dynamic sourceWindow = sourceDocument.ActiveWindow;
        dynamic scratch = source.CreateDocumentFrom(true);
        try
        {
            scratch.Unit = unit;
            scratch.DrawingOriginX = originX;
            scratch.DrawingOriginY = originY;
            dynamic shapes = scratch.ActivePage.Shapes;
            if ((int)shapes.Count != 1 || (int)shapes[1].Type != 6)
                throw new InvalidOperationException("CorelDRAW deneme belgesinde bu metni tek başına açamadı.");
            dynamic copy = shapes[1];
            object? forCharacters = StringInfo.ParseCombiningCharacters(value).Length > 1
                ? (object)copy.Duplicate(0d, 0d) : null;
            copy.CreateSelection();
            copy.ConvertToCurves();
            if ((int)copy.Type != 3)
                throw new InvalidOperationException("Bu metin birden fazla stile dönüşüyor. Önce CorelDRAW’da eğriye dönüştürüp Smart Divide’ı yeniden çalıştırın.");
            ImmutableArray<Contour> outlines = CorelDraw2026.ReadContours((object)copy.Curve, scale, id);
            return (outlines, DecodeFillRule((int)copy.FillMode, id),
                forCharacters is null ? [] : MatchNativeCharacters(app, forCharacters, outlines, id, scale));
        }
        finally
        {
            scratch.Dirty = false;
            scratch.Close();
            // Closing the scratch window can leave the previous tab selected
            // before the original window is active again in CorelDRAW 2021.
            for (int attempt = 0; (!(bool)sourceDocument.Active || !(bool)sourceWindow.Active) && attempt < 4; attempt++)
            {
                sourceDocument.Activate();
                sourceWindow.Activate();
                if (!(bool)sourceDocument.Active || !(bool)sourceWindow.Active)
                    Thread.Sleep(10);
            }
        }
    }

    private static ImmutableArray<int> MatchNativeCharacters(object app, object text, ImmutableArray<Contour> outlines,
        uint shapeId, double scale)
    {
        // Assign temporary per-grapheme colors to the scratch copy. Native conversion
        // separates formatting runs without re-laying out neighboring glyphs.
        dynamic tagged = text;
        dynamic story = tagged.Text.Story;
        string content = story.Text;
        int[] starts = StringInfo.ParseCombiningCharacters(content);
        if ((int)story.Characters.Count != content.Length || starts.Length > 4096)
            return [];

        var membership = new int[outlines.Length];
        try
        {
            dynamic nativeApp = app;
            dynamic characters = story.Characters;
            for (int i = 0; i < starts.Length; i++)
            {
                int end = i + 1 < starts.Length ? starts[i + 1] : content.Length;
                int length = end - starts[i];
                dynamic range = characters[starts[i] + 1, length];
                int color = i + 1;
                range.Fill.ApplyUniformFill(nativeApp.CreateRGBColor(32, color / 256, color % 256));
            }

            tagged.ConvertToCurves();
            var pending = new Stack<object>();
            pending.Push(text);
            while (pending.TryPop(out object? item))
            {
                dynamic shape = item;
                if ((int)shape.Type == 7)
                {
                    dynamic children = shape.Shapes;
                    for (int i = 1; i <= (int)children.Count; i++)
                        pending.Push((object)children[i]);
                    continue;
                }
                if ((int)shape.Type != 3 || (int)shape.Fill.Type != 1)
                    return [];
                dynamic ink = shape.Fill.UniformColor;
                int character = (int)ink.RGBGreen * 256 + (int)ink.RGBBlue;
                if ((int)ink.RGBRed != 32 || character < 1 || character > starts.Length)
                    return [];

                foreach (Contour path in CorelDraw2026.ReadContours((object)shape.Curve, scale, shapeId))
                {
                    int match = -1;
                    for (int i = 0; i < outlines.Length; i++)
                    {
                        if (!SameClosedPath(path, outlines[i]))
                            continue;
                        if (match >= 0 || membership[i] != 0)
                            return [];
                        match = i;
                    }
                    if (match < 0)
                        return [];
                    membership[match] = character;
                }
            }
        }
        catch (Exception error) when (error is COMException or RuntimeBinderException)
        {
            return [];
        }

        return membership.All(group => group != 0) ? membership.ToImmutableArray() : [];
    }

    private static bool SameClosedPath(Contour a, Contour b)
    {
        int count = a.Segments.Length;
        if (!a.IsClosed || !b.IsClosed || count != b.Segments.Length)
            return false;
        for (int offset = 0; offset < count; offset++)
        {
            if (Matches(offset, false) || Matches(offset, true))
                return true;
        }
        return false;

        bool Matches(int offset, bool reverse)
        {
            for (int i = 0; i < count; i++)
            {
                CurveSegment first = a.Segments[i];
                CurveSegment second = b.Segments[(offset + (reverse ? -i : i) + count) % count];
                if (first.GetType() != second.GetType() ||
                    !Near(first.Start, reverse ? second.End : second.Start) ||
                    !Near(first.End, reverse ? second.Start : second.End))
                    return false;
                if (first is CubicBezier u && second is CubicBezier v &&
                    (!Near(u.Control1, reverse ? v.Control2 : v.Control1) ||
                     !Near(u.Control2, reverse ? v.Control1 : v.Control2)))
                    return false;
            }
            return true;
        }
    }

    private static ContourFillRule DecodeFillRule(int fillMode, uint id) => fillMode switch
    {
        0 => ContourFillRule.EvenOdd,
        1 => ContourFillRule.NonZero,
        _ => throw new InvalidOperationException($"Unsupported fill rule on shape {id}.")
    };

    private ImmutableArray<Contour> ReadNativeCurve(object shape, uint id) =>
        CorelDraw2026.ReadContours((object)((dynamic)shape).Curve, scale, id);

    private void EnsureUnchanged(IReadOnlySet<uint>? deferred)
    {
        if (ReadDocumentKey() != key)
            throw new InvalidOperationException("The document, its active page, window or drawing coordinates changed.");

        var current = new SmartDivideSession(app, deferred);
        if (!roots.SequenceEqual(current.roots) || current.inputs.Count != inputs.Count)
            throw new InvalidOperationException("The selection changed after the Smart Divide preview.");

        for (int i = 0; i < inputs.Count; i++)
        {
            ShapeInput old = inputs[i];
            ShapeInput fresh = current.inputs[i];
            // An immediate write checks the source metadata here and verifies the
            // live conversion before creating output, without a second scratch document.
            if (deferred?.Contains(old.Id) == true)
                fresh = fresh with { FillRule = old.FillRule, Contours = old.Contours, CharactersByPath = old.CharactersByPath };
            int[]? order = MatchPathOrder(old.Contours, fresh.Contours, old.Type == 6);
            bool sameCharacters = old.CharactersByPath.Length == fresh.CharactersByPath.Length &&
                (old.CharactersByPath.IsEmpty || order is not null && order.Select(index => old.CharactersByPath[index])
                    .SequenceEqual(fresh.CharactersByPath));
            if (old with { Contours = default, CharactersByPath = default } !=
                fresh with { Contours = default, CharactersByPath = default } ||
                order is null || !sameCharacters)
                throw new InvalidOperationException($"Shape {old.Id} changed after the Smart Divide preview.");
        }
    }

    private DocumentKey ReadDocumentKey()
    {
        dynamic native = document;
        if (!(bool)native.Active)
            throw new InvalidOperationException("The source document is no longer active.");
        return new DocumentKey((int)native.Index, (int)native.ActivePage.Index, (int)native.ActiveWindow.Handle,
            (int)native.Unit, (int)native.ReferencePoint, (double)native.DrawingOriginX, (double)native.DrawingOriginY);
    }

    internal static SourceRestrictions ReadRestrictions(object shape)
    {
        dynamic native = shape;
        SourceRestrictions flags = SourceRestrictions.None;
        if ((bool)native.Locked || !(bool)native.Layer.Editable)
            flags |= SourceRestrictions.Locked;
        if ((int)native.Type == 5)
            flags |= SourceRestrictions.Bitmap;
        if ((int)native.Effects.Count != 0)
            flags |= SourceRestrictions.Effect;
        if (native.PowerClip is not null || native.PowerClipParent is not null)
            flags |= SourceRestrictions.PowerClip;
        return flags;
    }

    internal static StyleKey ReadStyle(object shape)
    {
        dynamic native = shape;
        dynamic fill = native.Fill;
        dynamic outline = native.Outline;
        int fillType = fill.Type;
        int outlineType = outline.Type;
        string pen = "";
        if (outlineType != 0)
        {
            dynamic style = outline.Style;
            string geometry = FormattableString.Invariant(
                $"{style.Index}:{outline.LineCaps}:{outline.LineJoin}:{outline.MiterLimit:R}:{outline.NibStretch}:{outline.NibAngle:R}");
            string display = FormattableString.Invariant(
                $"{outline.BehindFill}:{outline.ScaleWithShape}:{outline.Justification}:{outline.AdjustDashes}");
            pen = $"{geometry}:{display}:{outline.StartArrow?.Index}:{outline.EndArrow?.Index}";
        }
        return new StyleKey(fillType, fillType == 1 ? SerializeColor((object)fill.UniformColor) : null,
            outlineType, outlineType == 0 ? null : SerializeColor((object)outline.Color),
            outlineType == 0 ? 0 : (double)outline.Width, (bool)native.OverprintFill, (bool)native.OverprintOutline, pen);
    }

    private static string SerializeColor(object nativeColor)
    {
        object? description = nativeColor.GetType().InvokeMember("ToString",
            System.Reflection.BindingFlags.InvokeMethod, null, nativeColor, null, CultureInfo.InvariantCulture);
        return description as string ?? throw new InvalidOperationException("CorelDRAW did not describe the source color.");
    }

    private static uint Id(object shape) => unchecked((uint)(int)((dynamic)shape).StaticID);

    private static uint ParentId(object shape)
    {
        object? parent = ((dynamic)shape).ParentGroup;
        return parent is null ? 0 : Id(parent);
    }

    internal static bool SameContours(ImmutableArray<Contour> first, ImmutableArray<Contour> second)
    {
        if (first.Length != second.Length)
            return false;
        for (int i = 0; i < first.Length; i++)
        {
            if (!SameContour(first[i], second[i]))
                return false;
        }
        return true;
    }

    private static int[]? MatchPathOrder(ImmutableArray<Contour> expected, ImmutableArray<Contour> actual,
        bool allowReordering)
    {
        if (SameContours(expected, actual))
            return Enumerable.Range(0, actual.Length).ToArray();
        if (!allowReordering || expected.Length != actual.Length)
            return null;

        // CorelDRAW can reorder paragraph lines every time it converts the same text.
        // Find a unique correspondence without changing path coordinates or winding.
        var order = new int[actual.Length];
        var used = new bool[expected.Length];
        for (int i = 0; i < actual.Length; i++)
        {
            int match = -1;
            for (int j = 0; j < expected.Length; j++)
            {
                if (!SameContour(expected[j], actual[i]))
                    continue;
                if (match >= 0 || used[j])
                    return null;
                match = j;
            }
            if (match < 0)
                return null;
            used[match] = true;
            order[i] = match;
        }
        return order;
    }

    private static bool SameContour(Contour a, Contour b)
    {
        if (a.IsClosed != b.IsClosed || a.Segments.Length != b.Segments.Length)
            return false;
        for (int i = 0; i < a.Segments.Length; i++)
        {
            CurveSegment left = a.Segments[i];
            CurveSegment right = b.Segments[i];
            if (left.GetType() != right.GetType() || !Near(left.Start, right.Start) || !Near(left.End, right.End))
                return false;
            if (left is CubicBezier u && right is CubicBezier v &&
                (!Near(u.Control1, v.Control1) || !Near(u.Control2, v.Control2)))
                return false;
        }
        return true;
    }

    private static bool Near(PointMm a, PointMm b) =>
        Math.Abs(a.X - b.X) <= 1e-7 && Math.Abs(a.Y - b.Y) <= 1e-7;

    private sealed record DocumentKey(int Index, int PageIndex, int Window, int Unit,
        int ReferencePoint, double OriginX, double OriginY);
}
