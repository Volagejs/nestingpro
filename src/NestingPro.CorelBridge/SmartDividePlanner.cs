using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Topology;
using NestingPro.Geometry.Validation;
using NestingPro.SmartDivide;

namespace NestingPro.CorelBridge;

internal static class SmartDividePlanner
{
    public static SmartDividePlan Build(IReadOnlyList<ShapeInput> selection, SmartDivideOptions options,
        CancellationToken token)
    {
        var clock = Stopwatch.StartNew();
        var warnings = ImmutableArray.CreateBuilder<string>();
        var errors = ImmutableArray.CreateBuilder<string>();
        var edits = ImmutableArray.CreateBuilder<ShapeEdit>();
        int outerCount = 0;
        int holeCount = 0;
        double confirmationTolerance = Math.Min(options.GeometryToleranceMm, 0.001);

        if (selection.Count == 0)
            errors.Add("No shapes are selected.");

        if (options.Operation == SmartDivideOperation.Repair)
        {
            PlanRepair();
        }
        else
        {
            foreach (ShapeInput shape in selection)
            {
                token.ThrowIfCancellationRequested();
                int initialErrors = errors.Count;
                if (!Supports(shape))
                    continue;

                PhysicalPartDivision physical = PhysicalPartDivider.Divide(shape.Contours, shape.FillRule,
                    options.GeometryToleranceMm, token);
                if (!physical.CanDivide && options.Operation == SmartDivideOperation.Letters)
                {
                    PlanIndependentContours(shape, physical);
                    continue;
                }
                foreach (GeometryIssue issue in physical.Issues)
                {
                    string message = $"Shape {shape.Id}, path {PathIndex(shape, issue.ContourId)}: {issue.Code}.";
                    if (issue.Code == GeometryIssueCode.OpenContour)
                        warnings.Add(message);
                    else
                        errors.Add(message);
                }
                if (!physical.CanDivide)
                    continue;

                outerCount += physical.Parts.Length;
                holeCount += physical.Parts.Sum(part => part.InnerContours.Length);
                var groups = new List<ImmutableArray<Contour>>();
                if (options.Operation == SmartDivideOperation.Characters ||
                    options.Operation == SmartDivideOperation.Letters && shape.Type == 6)
                {
                    GroupCharacters(shape, physical, groups);
                }
                else
                {
                    groups.AddRange(physical.Parts.Select(part => InOriginalOrder(shape,
                        part.OuterContours.Concat(part.InnerContours))));
                }

                if (!physical.UnchangedOpenContours.IsEmpty)
                    groups.Add(InOriginalOrder(shape, physical.UnchangedOpenContours));

                if (groups.Count < 2)
                    continue;

                if (shape.Type == 6)
                {
                    warnings.Add($"Shape {shape.Id}: applying replaces editable text with curves.");
                    if (!options.ConvertText)
                        errors.Add($"Shape {shape.Id}: use --convert-text to approve the loss of editable text.");
                }

                foreach (PartGeometry part in physical.Parts)
                {
                    RegionValidation validation = GeometryValidator.Validate(part.OuterContours[0].Id, part,
                        confirmationTolerance, cancellationToken: token);
                    foreach (ValidationFinding finding in validation.Findings)
                        errors.Add($"Shape {shape.Id}, path {PathIndex(shape, finding.SubjectId)}: {finding.ContourIssue?.ToString() ?? finding.Code.ToString()}.");
                }
                if (errors.Count == initialErrors)
                    edits.Add(new ShapeEdit(shape, groups.ToImmutableArray(), []));
            }

            foreach (var key in options.CharacterGroups.Keys)
            {
                if (!selection.Any(shape => shape.Id == key.Shape))
                    errors.Add($"Character assignment references unselected shape {key.Shape}.");
            }
        }

        if (options.Operation == SmartDivideOperation.Letters && edits.Count > 0)
        {
            // An unrelated uneditable object must not block all eligible objects.
            warnings.AddRange(errors);
            errors.Clear();
        }
        return new SmartDividePlan(edits.ToImmutable(), warnings.ToImmutable(), errors.ToImmutable(),
            selection.ToImmutableArray(), outerCount, holeCount, clock.Elapsed);

        void PlanIndependentContours(ShapeInput shape, PhysicalPartDivision physical)
        {
            // Separate only contours whose bounding regions cannot affect one another's fill.
            // A part with an ambiguous boundary keeps all its native paths and fill rule.
            bool taggedText = shape.Type == 6 && !shape.CharactersByPath.IsEmpty;
            if (shape.Type == 6 && !taggedText)
            {
                errors.Add($"Nesne {shape.Id}: Yazı karakterleri güvenle eşleştirilemedi.");
                return;
            }

            var groups = IndependentContours(shape, options.GeometryToleranceMm, token);
            string paths = string.Join(", ", physical.Issues
                .Where(issue => issue.Code != GeometryIssueCode.OpenContour)
                .SelectMany(issue => issue.OtherContourId is Guid other
                    ? new[] { issue.ContourId, other } : [issue.ContourId])
                .Select(id => PathIndex(shape, id)).Distinct().Order());
            if (groups.Length < 2)
            {
                errors.Add($"Nesne {shape.Id}: Birbirine temas eden veya kesişen konturlar ayrılamadı. Kontur: {paths}.");
                return;
            }
            warnings.Add($"Nesne {shape.Id}: Sorunlu konturlar birlikte bırakıldı. Kontur: {paths}.");
            edits.Add(new ShapeEdit(shape, groups, []));
        }

        bool Supports(ShapeInput shape)
        {
            if (shape.TextError is string textError)
            {
                errors.Add($"Nesne {shape.Id}: {textError}");
                return false;
            }
            if (shape.Restrictions != SourceRestrictions.None)
            {
                errors.Add($"Shape {shape.Id}: {shape.Restrictions}.");
                return false;
            }
            if (shape.Contours.IsEmpty)
            {
                errors.Add($"Shape {shape.Id}: select a curve or supported artistic text.");
                return false;
            }

            return true;
        }

        void GroupCharacters(ShapeInput shape, PhysicalPartDivision physical, List<ImmutableArray<Contour>> groups)
        {
            var association = new Dictionary<Guid, Guid>();
            var outerIds = physical.Parts.Select(part => part.OuterContours[0].Id).ToHashSet();
            foreach (var (path, group) in options.CharacterGroups.Where(pair => pair.Key.Shape == shape.Id))
            {
                Guid id = CorelDraw2026.ContourId(shape.Id, path.Subpath);
                if (!outerIds.Contains(id))
                {
                    errors.Add($"Shape {shape.Id}: path {path.Subpath} is not an outer contour.");
                    continue;
                }
                association.Add(id, CorelDraw2026.ContourId(shape.Id, group));
            }

            if (association.Count == 0 && shape.Text is string value &&
                StringInfo.ParseCombiningCharacters(value).Length == 1)
            {
                Guid character = CorelDraw2026.ContourId(shape.Id, 0);
                foreach (Guid id in outerIds)
                    association.Add(id, character);
            }
            if (association.Count == 0 && !shape.CharactersByPath.IsEmpty)
            {
                foreach (Guid id in outerIds)
                    association.Add(id, CorelDraw2026.ContourId(shape.Id, shape.CharactersByPath[PathIndex(shape, id) - 1]));
            }

            CharacterPreservation result = CharacterPreserver.Preserve(shape.Contours, shape.FillRule, association,
                options.GeometryToleranceMm, token);
            foreach (CharacterParts character in result.Characters)
                groups.Add(InOriginalOrder(shape, character.Parts.SelectMany(part => part.OuterContours.Concat(part.InnerContours))));

            if (result.PartsWithoutCharacter.Length > 0 && physical.Parts.Length > 1)
            {
                string paths = string.Join(", ", result.PartsWithoutCharacter.Select(part => PathIndex(shape, part.OuterContours[0].Id)));
                errors.Add($"Shape {shape.Id}: assign outer paths {paths} to a character or use physical mode.");
            }
        }

        void PlanRepair()
        {
            var eligible = new List<ShapeInput>();
            foreach (ShapeInput shape in selection)
            {
                token.ThrowIfCancellationRequested();
                if (!Supports(shape))
                    continue;
                if (shape.Type == 3 && shape.Contours is [{ IsClosed: true }])
                    eligible.Add(shape);
                else
                    warnings.Add($"Shape {shape.Id}: repair requires a separate closed curve and retains this selection unchanged.");
            }

            var byId = eligible.ToDictionary(shape => shape.Id);
            RepairAnalysis preview = BrokenCurveAnalysis.Analyze(eligible.Select(shape => new SeparatedContour(
                shape.Id, shape.Contours[0], new SourceAppearance(shape.Style.FillColor, shape.Style.OutlineColor, null, shape.Layer))),
                options.GeometryToleranceMm, token);
            foreach (GeometryIssue issue in preview.Issues)
                errors.Add($"Repair topology: {issue.Code} ({issue.ContourId}).");

            var candidates = new Dictionary<(uint Outer, uint Hole), (ShapeInput Outline, ShapeInput Hole)>();
            foreach (RepairCandidate candidate in preview.Candidates)
            {
                ShapeInput outline = byId[candidate.Outline.SourceShapeId];
                ShapeInput hole = byId[candidate.PotentialHole.SourceShapeId];
                bool appearanceDiffers = Differs(outline, hole);
                warnings.Add($"Repair candidate {outline.Id}:{hole.Id}; " +
                    $"appearance/layer differs: {appearanceDiffers}; same group: {outline.ParentId == hole.ParentId}.");
                candidates.Add((outline.Id, hole.Id), (outline, hole));
            }
            outerCount = eligible.Count - candidates.Count;
            holeCount = candidates.Count;

            var approvals = new List<(ShapeInput Outline, ShapeInput Hole)>();
            foreach (var pair in options.Repairs.OrderBy(pair => pair.Outer).ThenBy(pair => pair.Hole))
            {
                if (!candidates.TryGetValue(pair, out var candidate) || candidate.Outline.ParentId != candidate.Hole.ParentId)
                {
                    errors.Add($"Repair {pair.Outer}:{pair.Hole} is invalid or crosses a group boundary.");
                    continue;
                }
                if (Differs(candidate.Outline, candidate.Hole) && !options.AcceptAppearanceChanges)
                {
                    errors.Add($"Repair {pair.Outer}:{pair.Hole} changes appearance/layer; explicitly approve that change.");
                    continue;
                }
                approvals.Add(candidate);
            }

            foreach (var group in approvals.GroupBy(pair => pair.Outline.Id))
            {
                ShapeInput outline = group.First().Outline;
                ImmutableArray<ShapeInput> holes = group.Select(pair => pair.Hole).ToImmutableArray();
                var geometry = new PartGeometry(outline.Contours,
                    holes.Select(hole => hole.Contours[0]).ToImmutableArray(), ContourFillRule.EvenOdd);
                RegionValidation validation = GeometryValidator.Validate(outline.Contours[0].Id, geometry,
                    confirmationTolerance, cancellationToken: token);
                if (!validation.IsValid)
                {
                    errors.Add($"Repair {outline.Id}: {string.Join(", ", validation.Findings.Select(f => f.ContourIssue?.ToString() ?? f.Code.ToString()))}.");
                    continue;
                }
                edits.Add(new ShapeEdit(outline, [geometry.OuterContours.AddRange(geometry.InnerContours)], holes));
            }
        }
    }

    private static ImmutableArray<ImmutableArray<Contour>> IndependentContours(ShapeInput shape, double tolerance,
        CancellationToken token)
    {
        var entries = shape.Contours.Select((contour, index) => (Index: index,
            Bounds: CurveBounds.Of(new PartGeometry([contour], [], shape.FillRule), token)))
            .OrderBy(entry => entry.Bounds.Minimum.X).ToArray();
        int[] parents = Enumerable.Range(0, entries.Length).ToArray();
        double margin = 2 * tolerance;
        for (int i = 0; i < entries.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var (index, a) = entries[i];
            for (int j = i + 1; j < entries.Length; j++)
            {
                token.ThrowIfCancellationRequested();
                var (other, b) = entries[j];
                if (b.Minimum.X > a.Maximum.X + margin)
                    break;
                if (b.Minimum.Y <= a.Maximum.Y + margin && a.Minimum.Y <= b.Maximum.Y + margin)
                    parents[Root(other)] = Root(index);
            }
        }
        if (!shape.CharactersByPath.IsEmpty)
            foreach (var character in Enumerable.Range(0, entries.Length).GroupBy(i => shape.CharactersByPath[i]))
            {
                int first = character.First();
                foreach (int other in character.Skip(1))
                    parents[Root(other)] = Root(first);
            }

        return Enumerable.Range(0, entries.Length).GroupBy(Root)
            .Select(group => group.Select(i => shape.Contours[i]).ToImmutableArray()).ToImmutableArray();

        int Root(int i)
        {
            while (parents[i] != i)
            {
                parents[i] = parents[parents[i]];
                i = parents[i];
            }
            return i;
        }
    }

    private static bool Differs(ShapeInput outline, ShapeInput hole) =>
        outline.Style != hole.Style || outline.LayerIndex != hole.LayerIndex || outline.Layer != hole.Layer;

    private static ImmutableArray<Contour> InOriginalOrder(ShapeInput original, IEnumerable<Contour> contours)
    {
        var ids = contours.Select(contour => contour.Id).ToHashSet();
        return original.Contours.Where(contour => ids.Contains(contour.Id)).ToImmutableArray();
    }

    private static int PathIndex(ShapeInput shape, Guid id) =>
        Enumerable.Range(0, shape.Contours.Length).FirstOrDefault(i => shape.Contours[i].Id == id, -1) + 1;
}
