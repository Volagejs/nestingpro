using System.Collections.Immutable;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Kerf;
using NestingPro.Geometry.Nesting;
using NestingPro.Geometry.NodeExtension;
using NestingPro.Geometry.Validation;

namespace NestingPro.CorelBridge;

internal sealed record LayoutPreparationOptions(SmartDivideOptions? Divide = null, SmartDivideOptions? Repair = null,
    CornerReliefOptions? Relief = null, ChamferOptions? Chamfer = null, double LeadInMm = 0, double LeadOutMm = 0,
    KerfSettings? Kerf = null, bool SkipInvalid = false, double ToolToleranceMm = 0.01, bool ConvertText = false);

internal sealed record PreparedLayoutPart(MultiSheetPart Input, WriteSource Source, ImmutableArray<WriteVector> Vectors,
    bool Compensated = false);
internal sealed record PreparedLayout(ImmutableArray<PreparedLayoutPart> Parts, ImmutableArray<string> Notices, int Skipped);

internal static class LayoutPreparation
{
    public static PreparedLayout Prepare(ImmutableArray<WriteSource> selection, WriteLayoutOptions layout, CancellationToken token)
    {
        var options = layout.Preparation ?? new();
        var notices = ImmutableArray.CreateBuilder<string>();
        var parts = ImmutableArray.CreateBuilder<PreparedLayoutPart>();
        var cutters = selection.Where(source => layout.Containers?.Contains(source.Id) != true).ToArray();
        var consumed = new HashSet<uint>();
        var repaired = new Dictionary<uint, WriteSource>();
        var rejected = new HashSet<uint>();
        int skipped = 0;
        if (options.Repair is { } repair)
        {
            SmartDividePlan changes = Divide(cutters, repair);
            foreach (ShapeEdit edit in changes.Edits)
            {
                repaired.Add(edit.Source.Id, cutters.Single(source => source.Id == edit.Source.Id) with
                {
                    Curves = edit.Outputs.Single(), FillRule = ContourFillRule.EvenOdd
                });
                foreach (ShapeInput hole in edit.ConsumedHoles)
                    consumed.Add(hole.Id);
            }
        }

        var separated = new Dictionary<uint, ImmutableArray<ImmutableArray<Contour>>>();
        if (options.Divide is { } divide)
        {
            // Groups are traversed for separation; each leaf retains its native style template.
            WriteSource[] leaves = cutters.Where(source => !consumed.Contains(source.Id))
                .SelectMany(source => repaired.GetValueOrDefault(source.Id, source).Leaves).ToArray();
            if (divide.CharacterGroups.Keys.Any(key => leaves.All(leaf => leaf.Id != key.Shape)))
                throw new ArgumentException("Character assignments must refer to a selected cutting shape.");
            foreach (WriteSource leaf in leaves)
            {
                try
                {
                    var settings = divide with
                    {
                        CharacterGroups = divide.CharacterGroups.Where(pair => pair.Key.Shape == leaf.Id).ToDictionary()
                    };
                    SmartDividePlan changes = Divide([leaf], settings);
                    foreach (ShapeEdit edit in changes.Edits)
                        separated.Add(edit.Source.Id, edit.Outputs);
                }
                catch (InvalidOperationException error) when (options.SkipInvalid)
                {
                    rejected.Add(leaf.Id);
                    Skip(leaf, error);
                }
            }
        }

        foreach (WriteSource original in selection)
        {
            token.ThrowIfCancellationRequested();
            if (consumed.Contains(original.Id)) continue;
            bool container = layout.Containers?.Contains(original.Id) == true;
            WriteSource source = repaired.GetValueOrDefault(original.Id, original);
            IEnumerable<WriteSource> candidates = !container && options.Divide is not null ? source.Leaves : [source];
            foreach (WriteSource leaf in candidates)
            {
                if (rejected.Contains(leaf.Id)) continue;
                var outputs = separated.GetValueOrDefault(leaf.Id);
                bool split = !container && !outputs.IsDefault;
                if (!split) outputs = [leaf.Curves];
                for (int i = 0; i < outputs.Length; i++)
                {
                    Guid id = split ? Guid.NewGuid() : leaf.PartId;
                    WriteSource candidate = split ? leaf with { Curves = outputs[i] } : leaf;
                    try
                    {
                        parts.Add(Build(candidate, id, container));
                    }
                    catch (Exception error) when (!container && options.SkipInvalid &&
                        error is InvalidOperationException or ArgumentException)
                    {
                        Skip(leaf, error);
                    }
                }
            }
        }

        return new(parts.ToImmutable(), notices.ToImmutable(), skipped);

        void Skip(WriteSource source, Exception error)
        {
            skipped++;
            notices.Add($"Shape {source.Id}: {error.Message}");
        }

        SmartDividePlan Divide(IEnumerable<WriteSource> sources, SmartDivideOptions settings)
        {
            ShapeInput[] inputs = sources.Where(source => source.Children.IsEmpty).Select(source => new ShapeInput(source.Id,
                0, source.Layer, source.LayerIndex, source.Type, 0, source.FillRule,
                source.Style ?? new StyleKey(0, null, 0, null, 0, false, false),
                SourceRestrictions.None, source.Text, source.Curves, source.Characters.IsDefault ? [] : source.Characters)).ToArray();
            SmartDividePlan result = SmartDividePlanner.Build(inputs, settings, token);
            if (!result.Errors.IsEmpty)
                throw new InvalidOperationException(string.Join(Environment.NewLine, result.Errors));
            notices.AddRange(result.Warnings);
            return result;
        }

        PreparedLayoutPart Build(WriteSource source, Guid id, bool container)
        {
            if (source.Leaves.Any(leaf => leaf.Type == 6) && !options.ConvertText)
                throw new InvalidOperationException("Approve creating cutting curves from artistic text.");
            PartGeometry nominal = CorelWriteSession.Geometry(source, layout.Tolerance, token);
            var angles = layout.Rotate ? ImmutableArray.Create(0d, 90d, 180d, 270d) : [0d];
            bool cad = !container && (options.Relief is not null || options.Chamfer is not null || options.Kerf is not null ||
                options.LeadInMm > 0 || options.LeadOutMm > 0);
            var vectors = source.Leaves.Select(leaf => new WriteVector(leaf.Id, leaf.Curves, leaf.FillRule)).ToImmutableArray();
            if (cad && !source.Children.IsEmpty)
                throw new InvalidOperationException("Separate the group before applying manufacturing geometry operations.");
            bool compensated = false;
            ImmutableArray<Contour> toolpaths = [];
            double radius = 0;
            if (cad)
            {
                bool cornersChanged = false;
                if (options.Relief is { } relief)
                {
                    var result = CornerRelief.Apply(nominal, relief, cancellationToken: token);
                    nominal = result.CutGeometry;
                    cornersChanged = !result.Applied.IsEmpty;
                    AddSkips(result.Skipped);
                }
                if (options.Chamfer is { } chamfer)
                {
                    var result = CornerRelief.Chamfer(nominal, chamfer, cancellationToken: token);
                    nominal = result.CutGeometry;
                    cornersChanged |= !result.Applied.IsEmpty;
                    AddSkips(result.Skipped);
                }
                var valid = GeometryValidator.Validate(id, nominal, layout.Tolerance, cancellationToken: token);
                if (!valid.IsValid)
                    throw new InvalidOperationException(string.Join(", ", valid.Findings.Select(f => f.Code)));

                KerfResult? kerf = options.Kerf is { } kerfSettings ? KerfCompensation.Apply(nominal, kerfSettings, token) : null;
                if (kerf is not null)
                {
                    if (!kerf.IsValid)
                        throw new InvalidOperationException(string.Join(", ", kerf.Findings.Select(f => f.Code)));
                    toolpaths = kerf.ToolCenterPaths;
                    radius = kerf.ToolRadiusMm;
                    vectors = [new(source.Id, toolpaths, kerf.CompensatedGeometry!.FillRule, Toolpath: true)];
                    compensated = true;
                }
                else if (cornersChanged)
                    vectors = [new(source.Id, nominal.OuterContours.AddRange(nominal.InnerContours), nominal.FillRule)];

                if (options.LeadInMm > 0 || options.LeadOutMm > 0)
                {
                    // Anchor each requested lead to a node on the actual cutting contour, including any kerf.
                    IEnumerable<Contour> outers = kerf?.CompensatedGeometry?.OuterContours ?? nominal.OuterContours;
                    var leads = ImmutableArray.CreateBuilder<Contour>();
                    foreach (Contour outer in outers)
                    {
                        NodeExtensionResult? accepted = null;
                        for (int node = 0; node < outer.Segments.Length; node++)
                        {
                            token.ThrowIfCancellationRequested();
                            var extension = new NodeExtensionOptions(Lead(options.LeadInMm, node),
                                Lead(options.LeadOutMm, node));
                            var clearance = new ExtensionClearance(ToleranceMm: options.ToolToleranceMm);
                            var result = kerf is null ? NodeExtension.Create(nominal, extension, clearance, token)
                                : NodeExtension.CreateForKerf(kerf, extension, clearance, token);
                            if (result.IsValid)
                            {
                                accepted = result;
                                break;
                            }
                            if (node >= 63) break;
                        }
                        if (accepted is null)
                            throw new InvalidOperationException("No safe start/end lead could be generated.");
                        leads.AddRange(accepted.Toolpaths);

                        ExtensionLead? Lead(double length, int index) => length > 0
                            ? new(new(outer.Id, index), length, ExtensionStyle.Straight) : null;
                    }
                    toolpaths = toolpaths.AddRange(leads);
                    vectors = vectors.Add(new(source.Id, leads.ToImmutable(), nominal.FillRule, Toolpath: true));
                }
            }

            var spec = new CutPartSpec(id, nominal, angles, Toolpaths: toolpaths, ToolRadiusMm: radius);
            return new(new(new(spec), Role: container ? NestingObjectRole.Container : NestingObjectRole.Part),
                source, vectors, compensated);

            void AddSkips(ImmutableArray<SkippedRelief> omissions)
            {
                foreach (var group in omissions.GroupBy(item => item.Reason))
                    notices.Add($"#{source.Id} · {group.Key}: {group.Count()}");
            }
        }
    }
}
