using System.Collections.Immutable;
using System.Runtime.InteropServices;
using NestingPro.Core;

namespace NestingPro.CorelBridge;

public enum ShapeReadStatus { Read, UnsupportedShape, NoContours }

public sealed record ShapeSnapshot(uint StaticId, int ShapeType, ShapeReadStatus Status, ImmutableArray<Contour> Contours);
public sealed record SelectionSnapshot(string Version, SheetSize? PageSize, ImmutableArray<ShapeSnapshot> Shapes);

public static class CorelDraw2026
{
    private const string ProgId = "CorelDRAW.Application.27";
    private const int Millimetre = 3;
    private const int Unavailable = unchecked((int)0x800401E3);

    public static SelectionSnapshot ReadActiveSelection(bool allowActivation = false) =>
        ReadSelection(Connect(allowActivation));

    internal static void VerifyLaunchContext(object application, string expected)
    {
        EnsureSta();
        dynamic app = application;
        if ((int)app.VersionMajor != 27 || (int)app.Documents.Count == 0)
            throw new InvalidOperationException("An active CorelDRAW 2026 document is required.");
        dynamic doc = app.ActiveDocument;
        dynamic selection = doc.SelectionRange;
        var ids = new List<uint>();
        for (int i = 1; i <= (int)selection.Count; i++)
            ids.Add(unchecked((uint)(int)selection[i].StaticID));
        string context = FormattableString.Invariant($"{doc.ActiveWindow.Handle}:{doc.Index}:{doc.ActivePage.Index}:{string.Join(",", ids)}");
        if (!string.Equals(expected, context, StringComparison.Ordinal))
            throw new InvalidOperationException("The launcher does not match this active window, page and selection.");
    }

    internal static object Connect(bool allowActivation, string? context = null)
    {
        EnsureSta();
        Type type = Type.GetTypeFromProgID(ProgId)
            ?? throw new InvalidOperationException("CorelDRAW 2026 COM registration was not found.");

        Guid clsid = type.GUID;
        int result = GetActiveObject(in clsid, IntPtr.Zero, out object? application);
        if (result == Unavailable && allowActivation && (context is null || HasCorelWindow(context)))
            return Activator.CreateInstance(type) ?? throw new InvalidOperationException("CorelDRAW COM activation returned no instance.");
        if (result == Unavailable)
            throw new InvalidOperationException("No CorelDRAW 2026 instance is registered in the running object table.");
        Marshal.ThrowExceptionForHR(result);
        return application ?? throw new InvalidOperationException("CorelDRAW COM did not return an application.");
    }

    private static bool HasCorelWindow(string context)
    {
        int separator = context.IndexOf(':');
        if (separator < 1 || !int.TryParse(context.AsSpan(0, separator), out int handle) ||
            GetWindowThreadProcessId(handle, out uint pid) == 0)
            return false;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(checked((int)pid));
            return string.Equals(process.ProcessName, "CorelDRW", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    internal static SelectionSnapshot ReadSelection(object application)
    {
        EnsureSta();
        dynamic app = application;
        string version = app.Version;
        if ((int)app.VersionMajor != 27)
            throw new InvalidOperationException($"Unsupported CorelDRAW version: {version}.");
        if ((int)app.Documents.Count == 0)
            return new SelectionSnapshot(version, null, []);

        dynamic document = app.ActiveDocument;
        dynamic page = document.ActivePage;
        int documentIndex = document.Index;
        int pageIndex = page.Index;
        int windowHandle = document.ActiveWindow.Handle;
        int unit = document.Unit;
        double scale = app.ConvertUnits(1d, unit, Millimetre);
        if (!double.IsFinite(scale) || scale <= 0)
            throw new InvalidOperationException("CorelDRAW returned an invalid unit conversion.");

        var size = new SheetSize((double)page.SizeWidth * scale, (double)page.SizeHeight * scale);
        dynamic selection = document.SelectionRange;
        int count = selection.Count;
        var shapes = ImmutableArray.CreateBuilder<ShapeSnapshot>(count);
        for (int index = 1; index <= count; index++)
            shapes.Add(ReadShape((object)selection[index], scale));

        // Reacquire the active document; the cached Automation wrapper can
        // report a stale Active flag while its identity is still current.
        dynamic current = app.ActiveDocument;
        if (current is null)
            throw new InvalidOperationException("The active document closed during the read.");
        if (documentIndex != (int)current.Index || windowHandle != (int)current.ActiveWindow.Handle)
            throw new InvalidOperationException("The active document or window changed during the read.");
        if (pageIndex != (int)current.ActivePage.Index || unit != (int)current.Unit)
            throw new InvalidOperationException("The active page or unit changed during the read.");

        return new SelectionSnapshot(version, size, shapes.MoveToImmutable());
    }

    internal static ShapeSnapshot ReadShape(object source, double scale)
    {
        dynamic shape = source;
        uint id = unchecked((uint)(int)shape.StaticID);
        int type = shape.Type;
        // cdrRectangleShape, cdrEllipseShape, cdrCurveShape, cdrPolygonShape.
        if (type is not (1 or 2 or 3 or 4))
            return new ShapeSnapshot(id, type, ShapeReadStatus.UnsupportedShape, []);

        object curve = type == 3 ? (object)shape.Curve : (object)shape.DisplayCurve;
        var contours = ReadContours(curve, scale, id);
        int pathCount = (int)((dynamic)curve).SubPaths.Count;
        ShapeReadStatus status = contours.Length == pathCount && pathCount > 0
            ? ShapeReadStatus.Read : ShapeReadStatus.NoContours;
        return new ShapeSnapshot(id, type, status, contours);
    }

    internal static ImmutableArray<Contour> ReadContours(object nativeCurve, double scale, uint sourceId)
    {
        dynamic curve = nativeCurve;
        dynamic paths = curve.SubPaths;
        int pathCount = paths.Count;
        var contours = ImmutableArray.CreateBuilder<Contour>();
        for (int pathIndex = 1; pathIndex <= pathCount; pathIndex++)
        {
            dynamic path = paths[pathIndex];
            dynamic segments = path.Segments;
            int count = segments.Count;
            if (count == 0)
                continue;

            var captured = ImmutableArray.CreateBuilder<CurveSegment>(count);
            for (int segmentIndex = 1; segmentIndex <= count; segmentIndex++)
                captured.Add(ReadSegment((object)segments[segmentIndex], scale));
            contours.Add(new Contour(ContourId(sourceId, pathIndex), (bool)path.Closed, captured.MoveToImmutable()));
        }

        if (contours.Count != pathCount)
            throw new InvalidOperationException($"Shape {sourceId} contains an empty subpath.");
        return contours.ToImmutable();
    }

    internal static Guid ContourId(uint sourceId, int index) => new(unchecked((int)sourceId),
        (short)(index >> 16), unchecked((short)index), [0, 0, 0, 0, 0, 0, 0, 1]);

    private static CurveSegment ReadSegment(object source, double scale)
    {
        dynamic segment = source;
        dynamic startNode = segment.StartNode;
        dynamic endNode = segment.EndNode;
        var start = new PointMm((double)startNode.PositionX * scale, (double)startNode.PositionY * scale);
        var end = new PointMm((double)endNode.PositionX * scale, (double)endNode.PositionY * scale);
        return (int)segment.Type switch
        {
            0 => new LineSegment(start, end),
            1 => new CubicBezier(start,
                new PointMm((double)segment.StartingControlPointX * scale, (double)segment.StartingControlPointY * scale),
                new PointMm((double)segment.EndingControlPointX * scale, (double)segment.EndingControlPointY * scale),
                end),
            int type => throw new InvalidOperationException($"Unsupported CorelDRAW segment type: {type}.")
        };
    }

    internal static void EnsureSta()
    {
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != Architecture.X64 ||
            Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("CorelDRAW Automation requires a Windows x64 STA thread.");
    }

    [DllImport("oleaut32.dll", ExactSpelling = true)]
    private static extern int GetActiveObject(in Guid classId, IntPtr reserved,
        [MarshalAs(UnmanagedType.IUnknown)] out object? application);
}
