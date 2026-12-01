namespace NestingPro.CorelBridge;

internal static class MacroProjectFixture
{
    public static void ProbeIntegration()
    {
        dynamic app = CorelDraw2026.Connect(allowActivation: true);
        if ((int)app.VersionMajor != 27 || !(bool)app.InitializeVBA() || app.VBE is null || app.GMSManager is null)
            throw new InvalidOperationException("CorelDRAW 2026 and its VBA component are required.");
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
        {
            Version = (string)app.Version, UserGmsPath = (string)app.GMSManager.UserGMSPath
        }));
    }

    public static void VerifyInstalled(string file)
    {
        string path = Path.GetFullPath(file);
        if (!File.Exists(path))
            throw new FileNotFoundException("The installed GMS file was not found.", path);
        dynamic app = CorelDraw2026.Connect(allowActivation: true);
        dynamic projects = app.GMSManager.Projects;
        for (int index = 1; index <= (int)projects.Count; index++)
        {
            dynamic present = projects[index];
            if (string.Equals((string)present.FullFileName, path, StringComparison.OrdinalIgnoreCase))
            {
                CheckCommands(present, "NestingProCommands");
                Console.WriteLine("CorelDRAW verified the 21 commands in the loaded installed GMS.");
                return;
            }
        }
        dynamic project = projects.Load(path, false, false);
        if (project is null)
            throw new InvalidOperationException("CorelDRAW did not load the installed GMS.");
        try
        {
            CheckCommands(project, "NestingProCommands");
            Console.WriteLine("CorelDRAW loaded and verified the 21 installed GMS commands.");
        }
        finally { project.Unload(); }
    }

    public static void Run(string module, string output, bool verifyExecution = false)
    {
        string path = Path.GetFullPath(output);
        if (File.Exists(path) || !path.EndsWith(".gms", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a new .gms output path.");
        string proof = Path.ChangeExtension(path, ".acceptance.txt");
        if (verifyExecution && File.Exists(proof))
            throw new ArgumentException("Choose a new fixture output path without an existing acceptance report.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        dynamic app = CorelDraw2026.Connect(allowActivation: true);
        if (!(bool)app.InitializeVBA())
            throw new InvalidOperationException("CorelDRAW could not initialize VBA.");
        dynamic vbe = app.VBE;
        if (vbe is null)
            throw new InvalidOperationException("CorelDRAW VBA is unavailable.");
        // Inspect existing programmatic VBA access without changing trust settings.
        dynamic vbProjects = vbe.VBProjects;
        _ = (int)vbProjects.Count;
        dynamic manager = app.GMSManager;
        string name = Path.GetFileNameWithoutExtension(path);
        // Use a stable VBA project identity independently of the installed filename.
        if (name.Equals("NestingProCorel2026", StringComparison.OrdinalIgnoreCase))
            name = "NestingStudio26";
        if (name.Length == 0 || !char.IsAsciiLetter(name[0]) || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new ArgumentException("Use a VBA project name such as NestingPro.gms.");
        for (int index = 1; index <= (int)vbProjects.Count; index++)
            if (string.Equals((string)vbProjects.Item(index).Name, name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"The VBA project {name} is already loaded. Unload it or choose another output name.");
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
                        Print #handle, BridgeExecutable()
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
            Console.WriteLine("CorelDRAW reloaded the native GMS and enumerated its 21 commands.");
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
            string[] values = File.Exists(proof) ? File.ReadAllLines(proof) : [];
            if (values is not ["NestingPro/10", var context, var bridge] || context != expected ||
                (bool)doc.Dirty || (int)doc.ActiveLayer.Shapes.Count != 1)
                throw new InvalidOperationException("VBA did not return the same selected document identity as the managed bridge.");
            if (Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\NestingPro\Installer", "BridgePath", null)
                is string installed && !string.Equals(installed, bridge, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("VBA did not resolve the bridge registered by Windows Installer.");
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
            "InvertedFillet", "Chamfer", "KerfCompensation", "StartEndNodeExtension", "ShowWorkspace" })
            if (!names.Any(name => name.EndsWith($"{component}.{command}", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"The native GMS did not enumerate {command}. Available: {string.Join(", ", names)}.");
    }
}
