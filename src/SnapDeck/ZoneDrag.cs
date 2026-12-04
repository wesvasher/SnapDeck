using System.Windows;

namespace SnapDeck;

/// <summary>What a drag changes in one direction. Low is the left or top edge, High the right or bottom one.</summary>
internal enum Grip { None, Low, High, Both, New }

/// <summary>
/// Works out a zone's new shape while it is dragged in the editor. Edges normally stick to the grid and to
/// other zones. In precise mode nothing sticks, and one pixel of mouse movement is one pixel on the real screen.
/// </summary>
internal sealed class ZoneDrag
{
    /// <summary>The editor's grid. 48 by 24 gives exact halves, thirds, quarters, sixths and eighths.</summary>
    public const int Columns = 48;
    public const int Rows = 24;

    /// <summary>The smallest zone, in real pixels.</summary>
    public const int MinimumPixels = 50;

    private const double StartDistance = 3; // Less than this is a click.
    private const double ReleaseDistance = 8;

    private readonly Axis _x;
    private readonly Axis _y;
    private readonly Size _surface;
    private readonly double _mousePixelsPerUnit;

    // Movement is measured from here. It is reset whenever precise mode changes, so the edge never jumps.
    private Point _anchor;
    private Vector _anchorOffset;
    private Point _last;
    private bool _precise;
    private bool _started;
    private bool _holding;

    /// <param name="start">The zone before the drag. For a new zone, only its left and top are used.</param>
    /// <param name="screen">The real work area's size in pixels.</param>
    /// <param name="surface">The size of the picture of the screen, in WPF units.</param>
    /// <param name="mousePixelsPerUnit">The display scaling where the picture is, such as 1.5.</param>
    public ZoneDrag(Zone start, Grip x, Grip y, IReadOnlyCollection<Zone> others, Size screen, Size surface,
        double mousePixelsPerUnit, Point mouse)
    {
        _x = new Axis(start.Left, start.Right, x, screen.Width, Columns, surface.Width,
            others.SelectMany(z => new[] { z.Left, z.Right }).ToList());
        _y = new Axis(start.Top, start.Bottom, y, screen.Height, Rows, surface.Height,
            others.SelectMany(z => new[] { z.Top, z.Bottom }).ToList());
        _surface = surface;
        _mousePixelsPerUnit = mousePixelsPerUnit;
        _anchor = _last = mouse;
        Zone = x == Grip.New ? null : start;
    }

    /// <summary>The result so far, or null while a new zone is still too small.</summary>
    public Zone? Zone { get; private set; }

    public void MoveTo(Point mouse, bool precise)
    {
        if (precise != _precise)
        {
            _anchor = _last;
            _anchorOffset = new Vector(_x.Offset, _y.Offset);
            _precise = precise;
            _holding = !precise;
        }
        _last = mouse;

        var moved = mouse - _anchor;
        if (!_started && !precise && moved.Length < StartDistance)
            return;
        _started = true;

        // Letting go of Shift just before the mouse button mustn't throw away the precise position.
        if (_holding && moved.Length < ReleaseDistance)
            return;
        _holding = false;

        _x.MoveBy(_anchorOffset.X + moved.X * (precise ? _mousePixelsPerUnit / _x.Pixels : 1 / _surface.Width), precise);
        _y.MoveBy(_anchorOffset.Y + moved.Y * (precise ? _mousePixelsPerUnit / _y.Pixels : 1 / _surface.Height), precise);
        Zone = _x.IsBigEnough && _y.IsBigEnough ? new Zone(_x.Low, _y.Low, _x.High, _y.High) : null;
    }

    /// <summary>The nearest place an edge would stick to.</summary>
    public static double Stick(double value, int gridLines, double surfaceLength, IEnumerable<double> edges)
    {
        const double edgeReach = 6;
        var nearest = edges.Select(e => (double?)e).MinBy(e => Math.Abs(e!.Value - value));
        return nearest is { } edge && Math.Abs(edge - value) * surfaceLength <= edgeReach
            ? edge
            : Math.Clamp(Math.Round(value * gridLines) / gridLines, 0, 1);
    }

    /// <summary>One direction of the drag, as fractions of the screen.</summary>
    private sealed class Axis(double startLow, double startHigh, Grip grip, double pixels, int gridLines, double surfaceLength,
        List<double> edges)
    {
        private readonly double _low = startLow;
        private readonly double _high = startHigh;
        private readonly double _minimum = MinimumPixels / pixels;

        public double Pixels => pixels;
        public double Low { get; private set; } = startLow;
        public double High { get; private set; } = startHigh;

        /// <summary>How far the dragged edge has really moved, after sticking and limits.</summary>
        public double Offset { get; private set; }

        /// <summary>Only new zones can be too small. Existing ones stop shrinking at the minimum.</summary>
        public bool IsBigEnough => grip != Grip.New || (High - Low) * pixels >= MinimumPixels - 0.001;

        public void MoveBy(double offset, bool precise)
        {
            switch (grip)
            {
                case Grip.Low:
                    Low = Math.Max(0, Math.Min(Place(_low + offset, precise), _high - _minimum));
                    Offset = Low - _low;
                    break;
                case Grip.High:
                    High = Math.Min(1, Math.Max(Place(_high + offset, precise), _low + _minimum));
                    Offset = High - _high;
                    break;
                case Grip.Both:
                    (Low, High) = precise ? SlidePrecisely(offset) : Slide(offset);
                    Offset = Low - _low;
                    break;
                case Grip.New:
                    var end = Math.Clamp(Place(_low + offset, precise), 0, 1);
                    (Low, High) = (Math.Min(_low, end), Math.Max(_low, end));
                    Offset = end - _low;
                    break;
            }
        }

        private double Place(double value, bool precise) =>
            precise ? Math.Round(value * pixels) / pixels : Stick(value, gridLines, surfaceLength, edges);

        private (double, double) Slide(double offset)
        {
            var size = _high - _low;
            var stuckLow = Place(_low + offset, false);
            var stuckHigh = Place(_high + offset, false);
            var result = Math.Abs(stuckLow - (_low + offset)) <= Math.Abs(stuckHigh - (_high + offset))
                ? (Low: stuckLow, High: stuckLow + size)
                : (Low: stuckHigh - size, High: stuckHigh);

            if (result.Low < 0)
                return (0, size);
            return result.High > 1 ? (Math.Max(0, 1 - size), 1) : result;
        }

        private (double, double) SlidePrecisely(double offset)
        {
            // Keep the size in whole pixels, or it would flicker by one as the edges round differently.
            var size = Math.Round(_high * pixels) - Math.Round(_low * pixels);
            var start = Math.Clamp(Math.Round((_low + offset) * pixels), 0, pixels - size);
            return (start / pixels, (start + size) / pixels);
        }
    }
}
