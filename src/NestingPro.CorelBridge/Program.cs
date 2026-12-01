using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using NestingPro.Core;
using NestingPro.CorelBridge;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool fixture = args is ["--fixture"];
        bool smartFixture = args is ["--smart-fixture"];
        bool writeFixture = args is ["--write-fixture"];
        bool acceptance = args is ["--acceptance-fixture", _];
        bool toolbar = args is ["--show-panel"] or ["--show-toolbar"] or ["--show-toolbar", _] or ["--toolbar-fixture", _];
        bool macroFixture = args is ["--build-gms" or "--accept-gms", _, _];
        bool integration = args is ["--integration-probe"] or ["--verify-installed-gms", _];
        bool studio = args.Length > 0 && args[0] == "--studio";
        bool smartDivide = args.Length > 0 && args[0] == "--smart-divide";
        bool activate = args is ["--probe", "--activate"];
        bool write = args.Length > 0 && args[0] == "--write";
        if (!fixture && !smartFixture && !writeFixture && !acceptance && !toolbar && !macroFixture && !integration &&
            !studio && !smartDivide && !write && !activate && args is not ["--probe"])
        {
            Console.WriteLine("NestingPro.CorelBridge --probe [--activate] | --fixture | --smart-fixture");
            Console.WriteLine("NestingPro.CorelBridge --smart-divide [--activate] [--quick | --apply] [--svg new-file.svg]");
            Console.WriteLine("  [--characters --group shape:group:path,path | --repair --pair outer:hole] [--tolerance mm]");
            Console.WriteLine("NestingPro.CorelBridge --write-fixture | --write true|rectangle|multiply|validate|cad [options]");
            Console.WriteLine("NestingPro.CorelBridge --build-gms module.bas output.gms");
            Console.WriteLine("NestingPro.CorelBridge --accept-gms module.bas fixture-output.gms");
            Console.WriteLine("NestingPro.CorelBridge --acceptance-fixture output-directory");
            Console.WriteLine("NestingPro.CorelBridge --show-panel | --show-toolbar [loaded-project.gms] | --toolbar-fixture output-file");
            Console.WriteLine("NestingPro.CorelBridge --integration-probe | --verify-installed-gms file.gms");
            return 2;
        }

        try
        {
            if (toolbar)
            {
                if (args[0] == "--show-panel")
                    ((dynamic)CorelDraw2026.Connect(allowActivation: true)).GMSManager.RunMacro("NestingStudio26", "NestingProCommands.ShowWorkspace");
                else if (args[0] == "--toolbar-fixture")
                    CorelToolbar.RunFixture(args[1]);
                else
                    CorelToolbar.Show(args.Length == 2 ? args[1] : null);
                return 0;
            }
            if (studio)
            {
                StudioLaunch.Run(args);
                return 0;
            }
            if (integration)
            {
                if (args is ["--verify-installed-gms", var file])
                    MacroProjectFixture.VerifyInstalled(file);
                else
                    MacroProjectFixture.ProbeIntegration();
                return 0;
            }
            if (smartDivide)
                return SmartDivideCommand.Run(args[1..]);
            if (write)
                return CorelWriteCommand.Run(args[1..]);
            if (writeFixture)
            {
                WriteFixture.Run();
                return 0;
            }
            if (acceptance)
            {
                CorelAcceptanceFixture.Run(args[1]);
                return 0;
            }
            if (macroFixture)
            {
                MacroProjectFixture.Run(args[1], args[2], verifyExecution: args[0] == "--accept-gms");
                return 0;
            }
            if (smartFixture)
            {
                SmartDivideFixture.Run();
                return 0;
            }
            if (fixture)
            {
                RunFixture();
                return 0;
            }

            SelectionSnapshot snapshot = CorelDraw2026.ReadActiveSelection(activate);
            Console.WriteLine($"CorelDRAW {snapshot.Version}");
            if (snapshot.PageSize is not SheetSize page)
            {
                Console.WriteLine("No active document. / Etkin belge yok.");
                return 3;
            }

            Console.WriteLine(FormattableString.Invariant($"Page: {page.Width:G12} × {page.Height:G12} mm"));
            foreach (ShapeSnapshot shape in snapshot.Shapes)
                Console.WriteLine($"ID {shape.StaticId}, type {shape.ShapeType}, contours {shape.Contours.Length}: {shape.Status}");
            Console.WriteLine($"Selection: {snapshot.Shapes.Length}");
            return 0;
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or ArgumentException
            or RuntimeBinderException or UnauthorizedAccessException or IOException or AggregateException
            or FormatException or OverflowException or System.Reflection.TargetInvocationException)
        {
            if (smartDivide && args.Contains("--letters"))
                MessageBoxW(IntPtr.Zero, error.Message, "Nesting Pro — Smart Divide", 0x30);
            Console.Error.WriteLine($"CorelDRAW: {error.Message} (0x{error.HResult:X8})");
            if (fixture || smartFixture || writeFixture || acceptance || toolbar)
                Console.Error.WriteLine(error);
            return 1;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint flags);

    private static void RunFixture()
    {
        dynamic app = CorelDraw2026.Connect(allowActivation: true);
        object? previousDocument = (int)app.Documents.Count == 0 ? null : (object)app.ActiveDocument;

        dynamic document = app.CreateDocument();
        try
        {
            const int centimetre = 4;
            const int inch = 1;
            document.Unit = centimetre;
            dynamic layer = document.ActiveLayer;
            dynamic rectangle = layer.CreateRectangle2(2.0, 3.0, 4.0, 5.0, 0.0, 0.0, 0.0, 0.0);
            rectangle.CreateSelection();

            SelectionSnapshot selection = CorelDraw2026.ReadSelection((object)app);
            if (selection.Shapes is not [{ Status: ShapeReadStatus.Read, Contours: [{ IsClosed: true } contour] }] ||
                contour.Segments is not [LineSegment, LineSegment, LineSegment, LineSegment] ||
                selection.Shapes[0].StaticId != unchecked((uint)(int)rectangle.StaticID))
                throw new InvalidOperationException("The rectangle selection was not read as four closed line segments.");

            PointMm[] vertices = contour.Segments.Select(segment => segment.Start).ToArray();
            if (!MillimetresMatch(vertices.Max(point => point.X) - vertices.Min(point => point.X), 40) ||
                !MillimetresMatch(vertices.Max(point => point.Y) - vertices.Min(point => point.Y), 50))
                throw new InvalidOperationException("The rectangle dimensions did not convert from centimetres to millimetres.");

            dynamic ellipse = layer.CreateEllipse2(2.0, 3.0, 1.0, 1.0, 0.0, 360.0, false);
            ellipse.CreateSelection();
            selection = CorelDraw2026.ReadSelection((object)app);
            if (selection.Shapes is not [{ Status: ShapeReadStatus.Read, Contours: [{ IsClosed: true } ellipseContour] }] ||
                ellipseContour.Segments.Length != 4 || !ellipseContour.Segments.All(segment => segment is CubicBezier))
                throw new InvalidOperationException("The ellipse selection was not read as four closed cubic Bézier segments.");

            dynamic innerEllipse = layer.CreateEllipse2(2.0, 3.0, 0.5, 0.5, 0.0, 360.0, false);
            dynamic ring = app.CreateShapeRange();
            ring.Add(ellipse);
            ring.Add(innerEllipse);
            dynamic compound = ring.Combine();
            compound.CreateSelection();
            selection = CorelDraw2026.ReadSelection((object)app);
            if (selection.Shapes is not [{ Status: ShapeReadStatus.Read, Contours: [{ IsClosed: true }, { IsClosed: true }] }])
                throw new InvalidOperationException("The compound curve did not retain both closed subpaths.");

            dynamic line = layer.CreateLineSegment(1.0, 1.0, 3.54, 1.0);
            line.CreateSelection();
            SheetSize? pageCentimetres = CorelDraw2026.ReadSelection((object)app).PageSize;
            if ((int)document.Unit != centimetre)
                throw new InvalidOperationException("The reader changed the centimetre unit.");

            document.Unit = inch;
            selection = CorelDraw2026.ReadSelection((object)app);
            if (selection.Shapes is not [{ Status: ShapeReadStatus.Read, Contours: [{ IsClosed: false } openPath] }] ||
                openPath.Segments is not [LineSegment lineSegment] ||
                !MillimetresMatch(lineSegment.End.X - lineSegment.Start.X, 25.4) ||
                selection.PageSize is not SheetSize pageInches || pageCentimetres is not SheetSize page ||
                !MillimetresMatch(pageInches.Width, page.Width) || !MillimetresMatch(pageInches.Height, page.Height) ||
                (int)document.Unit != inch)
                throw new InvalidOperationException("The open curve or page dimensions were not read correctly in inches.");

            Console.WriteLine($"CorelDRAW {selection.Version}: selection, rectangle, cubic ellipse, compound curve, " +
                "open line and cm/inch-to-mm fixture passed.");
        }
        finally
        {
            // Only the in-memory test document is discarded.
            document.Dirty = false;
            document.Close();
            if (previousDocument is not null && !(bool)((dynamic)previousDocument).Active)
                ((dynamic)previousDocument).Activate();
        }
    }

    private static bool MillimetresMatch(double actual, double expected) => Math.Abs(actual - expected) <= 0.001;
}
