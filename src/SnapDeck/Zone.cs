namespace SnapDeck;

/// <summary>
/// Part of a monitor's work area, as fractions from 0 to 1. Because it holds no pixels,
/// the same zone works on any monitor size.
/// </summary>
public sealed record Zone(double Left, double Top, double Right, double Bottom)
{
    public static readonly Zone LeftHalf = new(0, 0, 0.5, 1);
    public static readonly Zone RightHalf = new(0.5, 0, 1, 1);
    public static readonly Zone TopHalf = new(0, 0, 1, 0.5);
    public static readonly Zone BottomHalf = new(0, 0.5, 1, 1);

    public static readonly Zone TopLeft = new(0, 0, 0.5, 0.5);
    public static readonly Zone TopRight = new(0.5, 0, 1, 0.5);
    public static readonly Zone BottomLeft = new(0, 0.5, 0.5, 1);
    public static readonly Zone BottomRight = new(0.5, 0.5, 1, 1);

    public static readonly Zone LeftThird = new(0, 0, 1 / 3.0, 1);
    public static readonly Zone CenterThird = new(1 / 3.0, 0, 2 / 3.0, 1);
    public static readonly Zone RightThird = new(2 / 3.0, 0, 1, 1);

    /// <summary>Converts to pixels. Neighbouring zones share an edge, so no gaps appear from rounding.</summary>
    internal NativeMethods.RECT ToPixels(NativeMethods.RECT area) => new()
    {
        Left = area.Left + (int)Math.Round(area.Width * Left),
        Top = area.Top + (int)Math.Round(area.Height * Top),
        Right = area.Left + (int)Math.Round(area.Width * Right),
        Bottom = area.Top + (int)Math.Round(area.Height * Bottom),
    };

    internal static Zone FromPixels(NativeMethods.RECT rect, NativeMethods.RECT area) => new(
        (rect.Left - area.Left) / (double)area.Width,
        (rect.Top - area.Top) / (double)area.Height,
        (rect.Right - area.Left) / (double)area.Width,
        (rect.Bottom - area.Top) / (double)area.Height);
}
