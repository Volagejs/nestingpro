namespace NestingPro.CorelBridge;

internal static class MacroProjectFixture
{
    public static void Run(string module, string output, bool verifyExecution = false)
    {
        string path = Path.GetFullPath(output);
        if (File.Exists(path) || !path.EndsWith(".gms", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a new .gms output path.");
        string proof = Path.ChangeExtension(path, ".acceptance.txt");
        if (verifyExecution && File.Exists(proof))
            throw new ArgumentException("Choose a new fixture output path without an existing acceptance report.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        dynamic app = CorelDraw2021.Connect(allowActivation: true);
        dynamic vbe = app.VBE;
        if (vbe is null)
            throw new InvalidOperationException("CorelDRAW VBA is unavailable.");
        // Inspect existing programmatic VBA access without changing trust settings.
        dynamic vbProjects = vbe.VBProjects;
        _ = (int)vbProjects.Count;
        dynamic manager = app.GMSManager;
        string name = Path.GetFileNameWithoutExtension(path);
        if (name.Length == 0 || !char.IsAsciiLetter(name[0]) || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new ArgumentException("Use a VBA project name such as NestingPro.gms.");
        dynamic project = manager.Projects.Create(name, false, path);
        if (project is null)
            throw new InvalidOperationException("CorelDRAW could not create the GMS project.");
        try
        {
            dynamic vbProject = vbProjects.Item(name);
            dynamic component = vbProject.VBComponents.Import(Path.GetFullPath(module));
            if (verifyExecution)
            {
                // Only the disposable acceptance project contains this probe.
                component.CodeModule.AddFromString($"""
                    Public Sub NestingProAcceptance()
                        Dim handle As Integer
                        handle = FreeFile()
                        Open "{proof}" For Output As #handle
                        Print #handle, BridgeVersion()
                        Print #handle, SelectionContext()
                        Close #handle
                    End Sub
                    """);
            }
            CheckCommands(project, (string)component.Name);
            Console.WriteLine($"CorelDRAW imported the VBA commands into native GMS: {(string)project.FullFileName}");
        }
        finally { project.Unload(); }

        dynamic reloaded = manager.Projects.Load(path, false, false);
        if (reloaded is null)
            throw new InvalidOperationException("CorelDRAW could not reload the saved native GMS.");
        try
        {
            CheckCommands(reloaded, "NestingProCommands");
            Console.WriteLine("CorelDRAW reloaded the native GMS and enumerated its 20 commands.");
            if (verifyExecution)
                VerifyExecution((object)app, (object)reloaded, proof);
        }
        finally { reloaded.Unload(); }
    }

    private static void VerifyExecution(object application, object project, string proof)
    {
        dynamic app = application, macros = ((dynamic)project).Macros;
        object? probe = null;
        for (int i = 1; i <= (int)macros.Count; i++)
        {
            if (((string)macros[i].Name).EndsWith(".NestingProAcceptance", StringComparison.OrdinalIgnoreCase))
            {
                probe = (object)macros[i];
                break;
            }
        }
        if (probe is null)
            throw new InvalidOperationException("The reloaded GMS has no acceptance entry point.");

        object? previous = (int)app.Documents.Count > 0 ? (object)app.ActiveDocument : null;
        dynamic doc = app.CreateDocument();
        try
        {
            doc.Unit = 3;
            dynamic rectangle = doc.ActiveLayer.CreateRectangle2(10d, 10d, 20d, 15d);
            rectangle.CreateSelection();
            string expected = new CorelWriteSession(application).Context;
            doc.Dirty = false;
            ((dynamic)probe).Run();
            if (!File.Exists(proof) || !File.ReadAllLines(proof).SequenceEqual(["NestingPro/10", expected]) ||
                (bool)doc.Dirty || (int)doc.ActiveLayer.Shapes.Count != 1)
                throw new InvalidOperationException("VBA did not return the same selected document identity as the managed bridge.");
            Console.WriteLine("CorelDRAW ran the reloaded GMS acceptance macro and matched the native selection context.");
        }
        finally
        {
            doc.Dirty = false;
            doc.Close();
            if (previous is not null && !(bool)((dynamic)previous).Active)
                ((dynamic)previous).Activate();
        }
    }

    private static void CheckCommands(dynamic project, string component)
    {
        dynamic macros = project.Macros;
        var names = new List<string>();
        for (int index = 1; index <= (int)macros.Count; index++)
            names.Add((string)macros[index].Name);
        foreach (string command in new[] { "TrueShapeNesting", "RectangleNesting", "Multiply", "SmartDivide", "CadTools",
            "QuickExtendNodes", "GeometryValidation", "Settings", "QuickSmartDivide", "AdvancedSmartDivide",
            "RepairBrokenCurves", "AnalyzeSelection", "DogBoneInner", "DogBoneOuter", "TBoneCorners", "Fillet",
            "InvertedFillet", "Chamfer", "KerfCompensation", "StartEndNodeExtension" })
            if (!names.Any(name => name.EndsWith($"{component}.{command}", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"The native GMS did not enumerate {command}. Available: {string.Join(", ", names)}.");
    }
}
