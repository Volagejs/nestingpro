using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using NestingPro.Core;
using NestingPro.Geometry;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;

namespace NestingPro.CorelBridge;

internal sealed record WriteSource(uint Id, string Name, string Layer, int LayerIndex, int Type,
    ContourFillRule FillRule, StyleKey? Style, ImmutableArray<Contour> Curves, ImmutableArray<WriteSource> Children,
    string? Text = null, ImmutableArray<int> Characters = default)
{
    public IEnumerable<WriteSource> Leaves => Children.IsEmpty ? [this] : Children.SelectMany(child => child.Leaves);
    public Guid PartId => CorelDraw2021.ContourId(Id, 0);
}

internal sealed record WriteVector(uint SourceId, ImmutableArray<Contour> Contours, ContourFillRule Rule, bool Toolpath = false);
internal sealed record WriteObject(string Name, ImmutableArray<WriteVector> Curves, PartGeometry? CompensatedNominal = null,
    double ToolRadiusMm = 0, Guid PartId = default);
internal sealed record WritePage(string Name, BoundsMm? SheetBounds, ImmutableArray<WriteObject> Objects,
    PartGeometry? Material = null, SheetValidationOptions? Validation = null, bool Custom = false, int? SheetNumber = null);
internal sealed record CorelWritePlan(CorelWriteSession Owner, ImmutableArray<WritePage> Pages,
    ImmutableArray<string> Messages, bool Partial = false);

internal sealed class CorelWriteSession
{
    private readonly object app;
    private readonly object document;
    private readonly object originalPage;
    private readonly DocumentKey key;
    private readonly double scale;
    private readonly Dictionary<uint, object> native = [];
    private bool consumed;

    public CorelWriteSession(object application, string? expectedContext = null)
    {
        CorelDraw2021.EnsureSta();
        app = application;
        dynamic corel = app;
        if ((int)corel.VersionMajor != 23 || (int)corel.Documents.Count == 0)
            throw new InvalidOperationException("An active CorelDRAW 2021 document is required.");
        document = (object)corel.ActiveDocument;
        originalPage = (object)((dynamic)document).ActivePage;
        key = ReadKey();
        scale = corel.ConvertUnits(1d, key.Unit, 3);
        if (!double.IsFinite(scale) || scale <= 0)
            throw new InvalidOperationException("CorelDRAW returned an invalid unit conversion.");
        if (((dynamic)document).ActivePowerClip is not null)
            throw new InvalidOperationException("Finish editing the active PowerClip before running Nesting Pro.");
        if (expectedContext is not null)
            CorelDraw2021.VerifyLaunchContext(application, expectedContext);
        Sources = ReadSelection(native);
        if (expectedContext is not null && !string.Equals(expectedContext, Context, StringComparison.Ordinal))
            throw new InvalidOperationException("The launcher does not match this active window, page and selection.");
        if (ReadKey() != key)
            throw new InvalidOperationException("The active document changed during capture.");
    }

    public ImmutableArray<WriteSource> Sources { get; }
    public string Context => FormattableString.Invariant($"{key.Window}:{key.Index}:{key.Page}:{string.Join(",", Sources.Select(source => source.Id))}");
    public SheetSize CurrentSize => new(key.Width * scale, key.Height * scale);

    public static PartGeometry Geometry(WriteSource source, double tolerance, CancellationToken token = default)
    {
        Contour[] contours = source.Leaves.SelectMany(leaf => leaf.Curves).ToArray();
        if (contours.Length == 0 || contours.Any(contour => !contour.IsClosed))
            throw new InvalidOperationException($"Shape {source.Id} requires nonempty, closed cutting contours.");

        ContourFillRule rule = source.Children.IsEmpty ? source.FillRule : ContourFillRule.NonZero;
        if (!source.Children.IsEmpty)
        {
            // Classify each native leaf independently before combining the group's material.
            contours = source.Leaves.SelectMany(leaf =>
            {
                PartGeometry geometry = Geometry(leaf, tolerance, token);
                return geometry.OuterContours.Select(c => WithWinding(c, true))
                    .Concat(geometry.InnerContours.Select(c => WithWinding(c, false)));
            }).ToArray();
        }

        TopologyResult topology = ContourTopology.Analyze(contours, rule, tolerance, token);
        if (!topology.Issues.IsEmpty)
            throw new InvalidOperationException($"Shape {source.Id}: {string.Join(", ", topology.Issues.Select(issue => issue.Code))}.");
        var geometry = new PartGeometry(
            topology.Boundaries.Where(boundary => boundary.Role == BoundaryRole.Outer).Select(boundary => boundary.Source).ToImmutableArray(),
            topology.Boundaries.Where(boundary => boundary.Role == BoundaryRole.Hole).Select(boundary => boundary.Source).ToImmutableArray(), rule);
        RegionValidation valid = GeometryValidator.Validate(source.PartId, geometry, tolerance, cancellationToken: token);
        if (!valid.IsValid)
            throw new InvalidOperationException($"Shape {source.Id}: {string.Join(", ", valid.Findings.Select(finding => finding.Code))}.");
        return geometry;

        Contour WithWinding(Contour contour, bool positive)
        {
            if ((PolygonOperations.SignedArea(BezierFlattener.Flatten(contour, tolerance, token)) > 0) == positive)
                return contour;
            return new Contour(contour.Id, true, contour.Segments.Reverse().Select(segment => segment switch
            {
                LineSegment line => (CurveSegment)new LineSegment(line.End, line.Start),
                CubicBezier cubic => new CubicBezier(cubic.End, cubic.Control2, cubic.Control1, cubic.Start),
                _ => throw new ArgumentException("Unsupported curve segment.")
            }));
        }
    }

    public int Apply(CorelWritePlan plan, bool acceptPartial = false, Action<int>? fault = null)
    {
        CorelDraw2021.EnsureSta();
        if (plan.Owner != this || consumed || plan.Partial && !acceptPartial)
            throw new InvalidOperationException("Apply requires a current preview and explicit consent for a partial result.");
        if (plan.Pages.IsEmpty || plan.Pages.All(page => page.Objects.IsEmpty))
            return 0;
        EnsureUnchanged();

        dynamic doc = document;
        dynamic corel = app;
        int pageCount = doc.Pages.Count;
        bool priorOptimization = corel.Optimization;
        bool priorEvents = corel.EventsEnabled;
        bool priorDirty = doc.Dirty;
        bool changed = false, begun = false, ended = false;
        int written = 0;
        var cleanupErrors = new List<Exception>();
        try
        {
            corel.EventsEnabled = false;
            corel.Optimization = true;
            doc.BeginCommandGroup("Nesting Pro");
            begun = true;
            foreach (WritePage page in plan.Pages)
            {
                if (page.Objects.IsEmpty)
                    continue;
                var outputLayers = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                var readback = new List<CutPartSpec>();
                object output = originalPage;
                PointMm offset = default;
                if (page.SheetBounds is BoundsMm bounds)
                {
                    double width = (bounds.Maximum.X - bounds.Minimum.X) / scale;
                    double height = (bounds.Maximum.Y - bounds.Minimum.Y) / scale;
                    output = (object)doc.AddPagesEx(1, width, height);
                    changed = true;
                    dynamic target = output;
                    target.Name = page.Name;
                    target.Activate();
                    offset = new PointMm((double)target.LeftX * scale - bounds.Minimum.X,
                        (double)target.BottomY * scale - bounds.Minimum.Y);
                }
                foreach (WriteObject item in page.Objects)
                {
                    var group = new List<object>();
                    var paths = ImmutableArray.CreateBuilder<WriteSource>();
                    var toolpaths = ImmutableArray.CreateBuilder<Contour>();
                    foreach (WriteVector vector in item.Curves)
                    {
                        object template = native[vector.SourceId];
                        dynamic source = template;
                        string layerName = source.Layer.Name;
                        object layer;
                        if (page.SheetBounds is null)
                            layer = (object)source.Layer;
                        else if (!outputLayers.TryGetValue(layerName, out layer!))
                        {
                            dynamic target = output;
                            dynamic layers = target.Layers;
                            object? existing = null;
                            for (int i = 1; i <= (int)layers.Count; i++)
                            {
                                dynamic candidate = layers[i];
                                if (!(bool)candidate.IsSpecialLayer && (string)candidate.Name == layerName)
                                {
                                    existing = (object)candidate;
                                    break;
                                }
                            }
                            layer = existing ?? (object)target.CreateLayer(layerName);
                            outputLayers.Add(layerName, layer);
                        }
                        if (!(bool)((dynamic)layer).Editable)
                            throw new InvalidOperationException($"Output layer '{layerName}' is not editable.");
                        ImmutableArray<Contour> expected = offset == default ? vector.Contours
                            : NativeCurveWriter.Transform(vector.Contours, default, offset);
                        object curve = NativeCurveWriter.Prepare(app, document, expected, scale);
                        dynamic shape = ((dynamic)layer).CreateCurve((dynamic)curve);
                        changed = true;
                        if (!(bool)shape.CopyPropertiesFrom(source, 7))
                            throw new InvalidOperationException("CorelDRAW could not copy the source fill and outline.");
                        int expectedFillMode = vector.Rule == ContourFillRule.EvenOdd ? 0 : 1;
                        shape.FillMode = expectedFillMode;
                        shape.OverprintFill = source.OverprintFill;
                        shape.OverprintOutline = source.OverprintOutline;
                        if (vector.Toolpath)
                            shape.Fill.ApplyNoFill();
                        shape.Name = item.Name;
                        uint id = Id((object)shape);
                        ImmutableArray<Contour> observed = CorelDraw2021.ReadContours((object)shape.Curve, scale, id);
                        if (!NativeCurveWriter.Matches(expected, observed))
                            throw new InvalidOperationException($"CorelDRAW changed vector {vector.SourceId} beyond its coordinate precision.");
                        if ((int)shape.FillMode != expectedFillMode || (string)shape.Layer.Name != layerName)
                            throw new InvalidOperationException($"CorelDRAW changed vector {vector.SourceId} fill rule or layer.");
                        if (!vector.Toolpath && SmartDivideSession.ReadStyle((object)shape) != SmartDivideSession.ReadStyle(template))
                        {
                            var observedStyle = SmartDivideSession.ReadStyle((object)shape);
                            var sourceStyle = SmartDivideSession.ReadStyle(template);
                            throw new InvalidOperationException($"CorelDRAW changed vector {vector.SourceId} style: " +
                                $"fill {sourceStyle.FillType} → {observedStyle.FillType}, outline {sourceStyle.OutlineType} → {observedStyle.OutlineType}.");
                        }
                        group.Add((object)shape);
                        if (page.Material is not null)
                        {
                            var local = NativeCurveWriter.Transform(observed, default, new PointMm(-offset.X, -offset.Y));
                            if (vector.Toolpath)
                                toolpaths.AddRange(local);
                            else
                                paths.Add(new WriteSource(id, item.Name, layerName, (int)shape.Layer.Index, 3, vector.Rule, null, local, []));
                        }
                        written++;
                        fault?.Invoke(written);
                    }
                    // Group only objects on one original layer, preserving distinct layer assignments.
                    foreach (var sameLayer in group.GroupBy(shape => (int)((dynamic)shape).Layer.Index))
                    {
                        object[] members = sameLayer.ToArray();
                        if (members.Length < 2)
                            continue;
                        dynamic range = corel.CreateShapeRange();
                        foreach (object member in members)
                            range.Add((dynamic)member);
                        range.Group().Name = item.Name;
                    }
                    if (page.Material is not null)
                    {
                        Guid partId = Guid.NewGuid();
                        WriteSource source = paths.Count == 1 ? paths[0] : new(0, item.Name, "", 0, 7,
                            ContourFillRule.NonZero, null, [], paths.ToImmutable());
                        PartGeometry nominal = item.CompensatedNominal ?? Geometry(source, page.Validation!.FlatteningToleranceMm);
                        readback.Add(new CutPartSpec(partId, nominal, [0],
                            Toolpaths: toolpaths.ToImmutable(), ToolRadiusMm: item.ToolRadiusMm));
                    }
                }
                if (page.Material is PartGeometry material)
                {
                    RegionValidation verified = PlacementValidation.Validate(material, readback,
                        readback.Select(part => new CutPlacement(part.Id, default)), page.Validation!);
                    if (!verified.IsValid)
                        throw new InvalidOperationException($"Written placement failed validation: {string.Join(", ", verified.Findings.Select(f => f.Code))}.");
                    if (page.Custom)
                    {
                        dynamic boundaryLayer = ((dynamic)output).CreateLayer($"Nesting Pro sheet {Guid.NewGuid():N}");
                        boundaryLayer.Printable = false;
                        var outline = NativeCurveWriter.Transform(material.OuterContours.AddRange(material.InnerContours), default, offset);
                        dynamic boundary = boundaryLayer.CreateCurve((dynamic)NativeCurveWriter.Prepare(app, document, outline, scale));
                        boundary.Name = "Custom sheet boundary";
                        boundary.Fill.ApplyNoFill();
                        boundaryLayer.Editable = false;
                    }
                }
            }
            RestoreSelection();
            doc.EndCommandGroup();
            ended = true;
            consumed = true;
        }
        catch (Exception operationError)
        {
            if (begun && !ended)
                Attempt(() => { doc.EndCommandGroup(); ended = true; });
            if (ended)
            {
                Attempt(() =>
                {
                    if (changed || (int)doc.Pages.Count != pageCount)
                        doc.Undo(1);
                    RestoreSelection();
                    EnsureUnchanged();
                    if ((int)doc.Pages.Count != pageCount)
                        throw new InvalidOperationException("Rollback did not restore the original page count.");
                    doc.Dirty = priorDirty;
                });
            }
            RestoreApplication();
            if (cleanupErrors.Count > 0)
                throw new AggregateException("CorelDRAW could not confirm full rollback or state restoration.", [operationError, .. cleanupErrors]);
            ExceptionDispatchInfo.Capture(operationError).Throw();
        }
        RestoreApplication();
        if (cleanupErrors.Count > 0)
            throw new AggregateException("The output was written, but CorelDRAW could not restore all application settings.", cleanupErrors);
        return written;

        void RestoreSelection()
        {
            ((dynamic)originalPage).Activate();
            if ((int)doc.Unit != key.Unit)
                doc.Unit = key.Unit;
            if ((int)doc.ReferencePoint != key.ReferencePoint)
                doc.ReferencePoint = key.ReferencePoint;
            if ((double)doc.DrawingOriginX != key.OriginX)
                doc.DrawingOriginX = key.OriginX;
            if ((double)doc.DrawingOriginY != key.OriginY)
                doc.DrawingOriginY = key.OriginY;
            doc.ClearSelection();
            foreach (WriteSource item in Sources)
                ((dynamic)native[item.Id]).AddToSelection();
        }

        void RestoreApplication()
        {
            Attempt(() => corel.Optimization = priorOptimization);
            Attempt(() => corel.EventsEnabled = priorEvents);
            if (!priorOptimization)
                Attempt(() => corel.Refresh());
        }

        void Attempt(Action action)
        {
            try { action(); }
            catch (Exception error) { cleanupErrors.Add(error); }
        }
    }

    private void EnsureUnchanged()
    {
        if (ReadKey() != key)
            throw new InvalidOperationException("The source document, page, window, dimensions or drawing coordinates changed.");
        ImmutableArray<WriteSource> current = ReadSelection(new Dictionary<uint, object>());
        if (!Same(Sources.OrderBy(item => item.Id).ToImmutableArray(), current.OrderBy(item => item.Id).ToImmutableArray()))
            throw new InvalidOperationException($"The selected source identity, curves, group, layer or appearance changed. " +
                $"Selected: {string.Join(',', Sources.Select(item => item.Id))} -> {string.Join(',', current.Select(item => item.Id))}.");

        static bool Same(ImmutableArray<WriteSource> a, ImmutableArray<WriteSource> b) =>
            a.Length == b.Length && a.Zip(b).All(pair =>
                pair.First with { Curves = default, Children = default, Characters = default } ==
                pair.Second with { Curves = default, Children = default, Characters = default } &&
                SmartDivideSession.SameContours(pair.First.Curves, pair.Second.Curves) &&
                (pair.First.Characters.IsDefault && pair.Second.Characters.IsDefault ||
                    !pair.First.Characters.IsDefault && !pair.Second.Characters.IsDefault &&
                    pair.First.Characters.SequenceEqual(pair.Second.Characters)) &&
                Same(pair.First.Children, pair.Second.Children));
    }

    private ImmutableArray<WriteSource> ReadSelection(Dictionary<uint, object> shapes)
    {
        dynamic selection = ((dynamic)document).SelectionRange;
        var result = ImmutableArray.CreateBuilder<WriteSource>();
        for (int i = 1; i <= (int)selection.Count; i++)
            result.Add(Read((object)selection[i]));
        return result.ToImmutable();

        WriteSource Read(object shape)
        {
            dynamic source = shape;
            uint id = Id(shape);
            if (!shapes.TryAdd(id, shape) || id == 0)
                throw new InvalidOperationException("CorelDRAW returned a duplicate or missing static shape identity.");
            int type = source.Type;
            SourceRestrictions restrictions = SmartDivideSession.ReadRestrictions(shape);
            if (restrictions != SourceRestrictions.None || type is not (1 or 2 or 3 or 4 or 6 or 7) ||
                type == 6 && (int)source.Text.Type != 0)
                throw new InvalidOperationException($"Shape {id} cannot be transferred ({type}, {restrictions}).");
            string name = source.Name;
            string layer = source.Layer.Name;
            int layerIndex = source.Layer.Index;
            if (type == 7)
            {
                dynamic children = source.Shapes;
                var group = ImmutableArray.CreateBuilder<WriteSource>();
                for (int index = 1; index <= (int)children.Count; index++)
                    group.Add(Read((object)children[index]));
                if (group.Count == 0)
                    throw new InvalidOperationException($"Shape {id} is an empty group.");
                return new(id, name, layer, layerIndex, type, ContourFillRule.NonZero, null, [], group.ToImmutable());
            }

            StyleKey style = SmartDivideSession.ReadStyle(shape);
            if (style.FillType is not (0 or 1) || (int)source.Transparency.Type != 0)
                throw new InvalidOperationException($"Shape {id} uses an unsupported fill or transparency.");
            if (type == 6)
            {
                string text = source.Text.Story.Text;
                var converted = SmartDivideSession.ReadArtisticText(app, document, shape, id, text, key.Unit,
                    key.OriginX, key.OriginY, scale);
                return new(id, name, layer, layerIndex, type, converted.FillRule, style, converted.Contours, [], text, converted.Characters);
            }
            ContourFillRule rule = (int)source.FillMode switch
            {
                0 => ContourFillRule.EvenOdd, 1 => ContourFillRule.NonZero,
                _ => throw new InvalidOperationException($"Shape {id} uses an unsupported fill rule.")
            };
            object curve = type == 3 ? (object)source.Curve : (object)source.DisplayCurve;
            return new(id, name, layer, layerIndex, type, rule, style, CorelDraw2021.ReadContours(curve, scale, id), []);
        }
    }

    private DocumentKey ReadKey()
    {
        dynamic doc = document;
        if (!(bool)doc.Active)
            throw new InvalidOperationException("The source document must be active.");
        dynamic page = doc.ActivePage;
        return new((int)doc.Index, (int)page.Index, (int)doc.ActiveWindow.Handle, (int)doc.Unit, (int)doc.ReferencePoint,
            (double)doc.DrawingOriginX, (double)doc.DrawingOriginY, (double)page.SizeWidth, (double)page.SizeHeight,
            (double)page.LeftX, (double)page.BottomY);
    }

    private static uint Id(object shape) => unchecked((uint)(int)((dynamic)shape).StaticID);
    private sealed record DocumentKey(int Index, int Page, int Window, int Unit, int ReferencePoint,
        double OriginX, double OriginY, double Width, double Height, double Left, double Bottom);
}
