namespace NestingPro.Core;

public readonly record struct SheetMargins
{
    public SheetMargins(double left, double right, double top, double bottom)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(left);
        ArgumentOutOfRangeException.ThrowIfNegative(right);
        ArgumentOutOfRangeException.ThrowIfNegative(top);
        ArgumentOutOfRangeException.ThrowIfNegative(bottom);
        if (!double.IsFinite(left) || !double.IsFinite(right) || !double.IsFinite(top) || !double.IsFinite(bottom))
            throw new ArgumentException("Sheet margins must be finite.");

        Left = left;
        Right = right;
        Top = top;
        Bottom = bottom;
    }

    public double Left { get; }
    public double Right { get; }
    public double Top { get; }
    public double Bottom { get; }

    public static SheetMargins Uniform(double value) => new(value, value, value, value);
}

public readonly record struct SheetSize
{
    public SheetSize(double width, double height)
    {
        if (!double.IsFinite(width) || width <= 0 || width > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (!double.IsFinite(height) || height <= 0 || height > PointMm.CoordinateLimit)
            throw new ArgumentOutOfRangeException(nameof(height));

        Width = width;
        Height = height;
    }

    public double Width { get; }
    public double Height { get; }

    public BoundsMm UsableBounds(SheetMargins reduction, SheetMargins edgePadding)
    {
        double left = reduction.Left + edgePadding.Left;
        double bottom = reduction.Bottom + edgePadding.Bottom;
        double right = Width - reduction.Right - edgePadding.Right;
        double top = Height - reduction.Top - edgePadding.Top;
        if (right <= left || top <= bottom)
            throw new ArgumentException("Sheet reduction and edge padding leave no usable area.");

        return new BoundsMm(new PointMm(left, bottom), new PointMm(right, top));
    }
}
