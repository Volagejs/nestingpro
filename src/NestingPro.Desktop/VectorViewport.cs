using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Presentation;

namespace NestingPro.Desktop;

internal sealed class VectorViewport : FrameworkElement
{
    public static readonly DependencyProperty SceneProperty = DependencyProperty.Register(nameof(Scene),
        typeof(ImmutableArray<PreviewSheet>), typeof(VectorViewport), new FrameworkPropertyMetadata(
            ImmutableArray<PreviewSheet>.Empty, FrameworkPropertyMetadataOptions.AffectsRender,
            (element, _) => ((VectorViewport)element).Build()));
    public static readonly DependencyProperty SelectionProperty = DependencyProperty.Register(nameof(Selection),
        typeof(string), typeof(VectorViewport), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PreviewLanguageProperty = DependencyProperty.Register(nameof(PreviewLanguage),
        typeof(StudioLanguage), typeof(VectorViewport), new FrameworkPropertyMetadata(StudioLanguage.Turkish, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty EditEnabledProperty = DependencyProperty.Register(nameof(EditEnabled),
        typeof(bool), typeof(VectorViewport), new FrameworkPropertyMetadata(false));
    private readonly List<RenderedShape> drawing = [];
    private readonly List<(string Label, Rect Bounds)> labels = [];
    private Rect bounds = Rect.Empty;
    private Vector pan;
    private double zoom = 1;
    private Point mouseStart;
    private Vector panStart;
    private Guid? selectedPart;
    private Guid? draggingPart;
    private Vector dragOffset;

    public VectorViewport()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    public ImmutableArray<PreviewSheet> Scene { get => (ImmutableArray<PreviewSheet>)GetValue(SceneProperty); set => SetValue(SceneProperty, value); }
    public string? Selection { get => (string?)GetValue(SelectionProperty); set => SetValue(SelectionProperty, value); }
    public StudioLanguage PreviewLanguage { get => (StudioLanguage)GetValue(PreviewLanguageProperty); set => SetValue(PreviewLanguageProperty, value); }
    public bool EditEnabled { get => (bool)GetValue(EditEnabledProperty); set => SetValue(EditEnabledProperty, value); }
    public event Action<string>? Selected;
    public event Action<Guid>? PartSelected;
    public event Action<Guid, double, double>? PartMoved;
    public void Fit()
    {
        zoom = 1;
        pan = default;
        InvalidateVisual();
    }

    public void Zoom(double factor, Point? anchor = null)
    {
        double old = zoom;
        zoom = Math.Clamp(zoom * factor, 0.35, 24);
        double ratio = zoom / old;
        Point target = anchor ?? new Point(ActualWidth / 2, ActualHeight / 2);
        pan = pan * ratio + (target - new Point(ActualWidth / 2, ActualHeight / 2)) * (1 - ratio);
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ViewportPeer(this);
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Zoom(e.Delta > 0 ? 1.2 : 1 / 1.2, e.GetPosition(this));
        e.Handled = true;
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        mouseStart = e.GetPosition(this);
        panStart = pan;
        draggingPart = EditEnabled && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) ? Hit(mouseStart)?.PartId : null;
        if (draggingPart is Guid id)
        {
            selectedPart = id;
            PartSelected?.Invoke(id);
        }
        CaptureMouse();
        e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured)
        {
            Vector delta = e.GetPosition(this) - mouseStart;
            if (draggingPart.HasValue)
                dragOffset = new(delta.X / ViewMatrix().M11, -delta.Y / ViewMatrix().M11);
            else
                pan = panStart + delta;
            InvalidateVisual();
        }
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured)
            return;
        Point target = e.GetPosition(this);
        Vector delta = target - mouseStart;
        Guid? part = draggingPart;
        ReleaseMouseCapture();
        if (part is Guid id && delta.Length >= 4)
            PartMoved?.Invoke(id, delta.X / ViewMatrix().M11, -delta.Y / ViewMatrix().M11);
        else if (delta.Length < 4 && Hit(target) is { } hit)
        {
            if (hit.PartId is Guid selected)
            {
                selectedPart = selected;
                PartSelected?.Invoke(selected);
            }
            else
                Selected?.Invoke(hit.Label);
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        draggingPart = null;
        dragOffset = default;
        InvalidateVisual();
        base.OnLostMouseCapture(e);
    }

    private RenderedShape? Hit(Point point)
    {
        Matrix transform = ViewMatrix();
        if (!transform.HasInverse) return null;
        transform.Invert();
        Point world = transform.Transform(point);
        return drawing.LastOrDefault(shape => shape.Role is PreviewRole.Part or PreviewRole.Original &&
            (shape.Geometry.FillContains(world) || shape.Geometry.StrokeContains(new Pen(Brushes.Black, 6 / ViewMatrix().M11), world)));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        Vector? move = e.Key switch { Key.Left => new(28, 0), Key.Right => new(-28, 0),
            Key.Up => new(0, 28), Key.Down => new(0, -28), _ => null };
        if (move.HasValue)
        {
            if (EditEnabled && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) &&
                (drawing.FirstOrDefault(shape => shape.Label == Selection)?.PartId ?? selectedPart) is Guid part)
                PartMoved?.Invoke(part, -move.Value.X / 28, move.Value.Y / 28);
            else
                pan += move.Value;
            InvalidateVisual();
        }
        else if (e.Key is Key.Add or Key.OemPlus)
            Zoom(1.2);
        else if (e.Key is Key.Subtract or Key.OemMinus)
            Zoom(1 / 1.2);
        else if (e.Key == Key.Home)
            Fit();
        else
            return;
        e.Handled = true;
    }

    protected override void OnRender(DrawingContext target)
    {
        var size = new Rect(RenderSize);
        target.DrawRectangle(Brush("CanvasBrush"), null, size);
        if (size.Width <= 40 || size.Height <= 40)
            return;
        Matrix matrix = ViewMatrix();
        double step = GridStep(matrix.M11);
        Brush grid = Brush("GridBrush"), muted = Brush("MutedBrush");
        var gridPen = new Pen(grid, 0.7);
        double increment = step * matrix.M11;
        double originX = matrix.OffsetX, originY = matrix.OffsetY;
        for (double x = 24 + Mod(originX - 24, increment); x < size.Width; x += increment)
        {
            target.DrawLine(gridPen, new(x, 25), new(x, size.Height));
            DrawText(target, Format((x - originX) / matrix.M11), new(x + 3, 5), muted, 10);
        }
        for (double y = 25 + Mod(originY - 25, increment); y < size.Height; y += increment)
        {
            target.DrawLine(gridPen, new(23, y), new(size.Width, y));
            DrawText(target, Format((originY - y) / matrix.M11), new(2, y + 2), muted, 9);
        }

        target.PushClip(new RectangleGeometry(new Rect(24, 25, size.Width - 24, size.Height - 25)));
        target.PushTransform(new MatrixTransform(matrix));
        foreach (RenderedShape item in drawing)
        {
            bool selected = Selection == item.Label && item.Role is PreviewRole.Part or PreviewRole.Original;
            string color = selected ? "SelectedBrush" : item.Role switch
            {
                PreviewRole.Sheet => "SheetBrush", PreviewRole.Container => "ContainerBrush",
                PreviewRole.Guide => "AccentBrush", PreviewRole.Warning => "SheetBrush",
                PreviewRole.Original => "MutedBrush", _ => $"PartLine{item.ColorIndex % 6}"
            };
            Brush? fill = item.Role switch
            {
                PreviewRole.Sheet or PreviewRole.Container => Brush("MaterialBrush"),
                PreviewRole.Part => Brush(selected ? "SelectionFill" : $"PartFill{item.ColorIndex % 6}"),
                PreviewRole.Warning => Brush("WarningFill"),
                _ => null
            };
            var pen = new Pen(Brush(color), (selected || item.Role == PreviewRole.Container ? 2 : 1.25) / matrix.M11);
            bool moving = draggingPart.HasValue && item.PartId == draggingPart;
            if (moving) target.PushTransform(new TranslateTransform(dragOffset.X, dragOffset.Y));
            target.DrawGeometry(fill, pen, item.Geometry);
            if (moving) target.Pop();
        }
        target.Pop();
        foreach (var (label, box) in labels)
        {
            Point topLeft = matrix.Transform(new Point(box.Left, box.Bottom));
            DrawText(target, string.Format(StudioStrings.Text(PreviewLanguage, "SheetLabel"), label),
                new(topLeft.X + 6, topLeft.Y - 21), muted, 12);
        }
        target.Pop();

        if (drawing.Count == 0)
        {
            string message = StudioStrings.Text(PreviewLanguage, "Nothing");
            DrawText(target, message, new(size.Width / 2 - 100, size.Height / 2), muted, 13);
        }
        if (IsKeyboardFocused)
            target.DrawRectangle(null, new Pen(Brush("SelectedBrush"), 2), new Rect(1, 1, size.Width - 2, size.Height - 2));
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    private void Build()
    {
        drawing.Clear();
        labels.Clear();
        bounds = Rect.Empty;
        double nextX = 0;
        foreach (PreviewSheet page in Scene.IsDefault ? [] : Scene)
        {
            var all = page.Shapes.SelectMany(shape => shape.Contours).ToImmutableArray();
            if (all.IsEmpty)
                continue;
            BoundsMm extents = page.Bounds ?? CurveBounds.Of(new PartGeometry(all, [], ContourFillRule.EvenOdd), default);
            double dx = nextX - extents.Minimum.X, dy = -extents.Minimum.Y;
            var box = new Rect(nextX, 0, Math.Max(1, extents.Maximum.X - extents.Minimum.X),
                Math.Max(1, extents.Maximum.Y - extents.Minimum.Y));
            if (page.Bounds.HasValue)
                labels.Add((page.Label, box));
            foreach (VectorShape shape in page.Shapes)
            {
                if (shape.Contours.IsEmpty)
                    continue;
                var geometry = new StreamGeometry { FillRule = shape.FillRule == ContourFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.Nonzero };
                using (StreamGeometryContext path = geometry.Open())
                    foreach (Contour contour in shape.Contours)
                    {
                        path.BeginFigure(Map(contour.Segments[0].Start), contour.IsClosed, contour.IsClosed);
                        foreach (CurveSegment segment in contour.Segments)
                            if (segment is CubicBezier bezier)
                                path.BezierTo(Map(bezier.Control1), Map(bezier.Control2), Map(bezier.End), true, false);
                            else
                                path.LineTo(Map(segment.End), true, false);
                    }
                geometry.Freeze();
                drawing.Add(new(shape.Label, shape.Role, shape.ColorIndex, geometry, shape.PartId));
            }
            bounds.Union(box);
            nextX += box.Width + Math.Max(18, box.Width * 0.05);

            Point Map(PointMm point) => new(point.X + dx, point.Y + dy);
        }
    }

    private Matrix ViewMatrix()
    {
        if (bounds.IsEmpty)
            return new Matrix(1, 0, 0, -1, 26, ActualHeight - 26);
        double scale = Math.Max(0.00001, Math.Min((ActualWidth - 94) / bounds.Width, (ActualHeight - 112) / bounds.Height)) * zoom;
        return new Matrix(scale, 0, 0, -scale, (ActualWidth - bounds.Width * scale) / 2 + 10 + pan.X,
            (ActualHeight + bounds.Height * scale) / 2 + 10 + pan.Y);
    }

    private Brush Brush(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
    private static double Mod(double x, double step) => (x % step + step) % step;
    private static double GridStep(double scale)
    {
        double raw = 52 / scale;
        double power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        return power * (raw / power > 5 ? 10 : raw / power > 2 ? 5 : 2);
    }
    private string Format(double value) => value.ToString("0.##",
        CultureInfo.GetCultureInfo(PreviewLanguage == StudioLanguage.Turkish ? "tr-TR" : "en-US"));
    private void DrawText(DrawingContext target, string text, Point position, Brush brush, double size) =>
        target.DrawText(new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip), position);
    private sealed record RenderedShape(string Label, PreviewRole Role, int ColorIndex, StreamGeometry Geometry, Guid? PartId);
    private sealed class ViewportPeer(VectorViewport owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => "VectorViewport";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;
    }
}
