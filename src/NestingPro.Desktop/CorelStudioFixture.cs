using System.IO;
using NestingPro.Core;
using NestingPro.CorelBridge;
using NestingPro.Presentation;

namespace NestingPro.Desktop;

internal static class CorelStudioFixture
{
    public static async Task Run(string report)
    {
        string output = Path.GetFullPath(report);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        dynamic app = CorelDraw2021.Connect(allowActivation: true);
        object? previous = (int)app.Documents.Count > 0 ? (object)app.ActiveDocument : null;
        dynamic document = app.CreateDocument();
        try
        {
            document.Unit = 3;
            dynamic layer = document.ActivePage.CreateLayer("Studio Fixture");
            dynamic outer = layer.CreateRectangle2(5d, 40d, 24d, 18d);
            dynamic hole = layer.CreateRectangle2(12d, 43d, 6d, 5d);
            outer.ConvertToCurves();
            hole.ConvertToCurves();
            outer.Curve.AppendCurve(hole.Curve.GetCopy());
            outer.FillMode = 0;
            hole.Delete();
            outer.CreateSelection();
            document.Dirty = false;
            int originalPages = document.Pages.Count;
            var settings = new WorkspaceSettings(StudioLanguage.English, LastPreset: StudioPreset.Default with
            {
                Width = 100, Height = 75, EdgePadding = 3, PrepareCorners = true, CadMethod = CadMethod.Chamfer,
                Size = 1, KerfWidthMm = 0.4, LeadOutMm = 1, Search = SearchMode.Off
            });
            string context = new CorelWriteSession((object)app).Context;
            using var model = new StudioViewModel(new StudioBackend(StudioTool.TrueShape, context),
                new PresetStore(Path.Combine(Path.GetDirectoryName(output)!, "corel-smoke-presets")), settings, StudioTool.TrueShape);
            await model.Refresh(true);
            if (model.Frame is not { Placed: 1, Editing: CorelLayoutDraft editor } || !model.CanApply)
                throw new InvalidOperationException($"Studio did not produce an approvable CorelDRAW preview. {model.Status}");
            var position = editor.Positions.Single();
            if (!await model.EditLayout(draft => draft.Move(position.PartId, position.SheetId, new(48, 25), 90)))
                throw new InvalidOperationException($"CorelDRAW manual preview failed. {model.Status}");
            if ((int)document.Pages.Count != originalPages || (bool)document.Dirty || (int)layer.Shapes.Count != 1)
                throw new InvalidOperationException("Preview and manual editing must leave the source document unchanged.");
            if (((CorelLayoutDraft)model.Frame!.Editing!).Positions.Single().Transform.RotationDegrees != 90 ||
                model.Frame.Stock.Single().PartsAreaMm2 <= 0 || !model.Apply(false))
                throw new InvalidOperationException($"Studio did not write the approved document preview. {model.Status}");

            dynamic newLayer = document.Pages[originalPages + 1].Layers["Studio Fixture"];
            dynamic group = newLayer.Shapes[1];
            if ((int)document.Pages.Count != originalPages + 1 || (int)group.Type != 7 || (int)group.Shapes.Count != 2)
                throw new InvalidOperationException("The output page must contain one closed cut vector and one open lead.");
            var paths = Enumerable.Range(1, 2).SelectMany(index =>
                CorelDraw2021.ReadContours((object)group.Shapes[index].Curve, 1, (uint)index)).ToArray();
            if (paths.Count(path => path.IsClosed) != 2 || paths.Count(path => !path.IsClosed) != 1)
                throw new InvalidOperationException("CorelDRAW did not retain the closed outer path, hole and open lead.");
            document.Undo(1);
            if ((int)document.Pages.Count != originalPages || (int)layer.Shapes.Count != 1 ||
                (int)outer.Curve.SubPaths.Count != 2)
                throw new InvalidOperationException("One Undo must remove all output while keeping the original.");
            File.WriteAllText(output, "WPF/MVVM CorelDRAW document preview, manual 90-degree placement, stock, approval, real cut and lead vectors, source preservation and one Undo passed.");
        }
        finally
        {
            document.Dirty = false;
            document.Close();
            if (previous is not null && !(bool)((dynamic)previous).Active)
                ((dynamic)previous).Activate();
        }
    }
}
