namespace NestingPro.CorelBridge;

internal static class MacroProjectFixture
{
    public static void Run(string module, string output)
    {
        string path = Path.GetFullPath(output);
        if (File.Exists(path) || !path.EndsWith(".gms", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a new .gms output path.");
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
            Console.WriteLine("CorelDRAW reloaded the native GMS and enumerated its commands.");
        }
        finally { reloaded.Unload(); }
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
