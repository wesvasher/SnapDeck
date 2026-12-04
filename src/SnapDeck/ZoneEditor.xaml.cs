using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SnapDeck;

/// <summary>Edits the zones on a small picture of the screen, or by typing their sizes in real pixels.</summary>
public partial class ZoneEditor : UserControl
{
    private static readonly (string Name, Zone[] Zones)[] Presets =
    [
        ("Halves", [Zone.LeftHalf, Zone.RightHalf]),
        ("Thirds", [Zone.LeftThird, Zone.CenterThird, Zone.RightThird]),
        ("Quarters", [Zone.TopLeft, Zone.TopRight, Zone.BottomLeft, Zone.BottomRight]),
        ("Wide center", [new(0, 0, 0.25, 1), new(0.25, 0, 0.75, 1), new(0.75, 0, 1, 1)]),
        ("Clear", []),
    ];

    private readonly ObservableCollection<string> _listItems = [];
    private readonly Stack<List<Zone>> _undo = new();
    private List<Zone> _zones = [];
    private int _selected = -1;
    private NativeMethods.RECT _screen = new() { Right = 1920, Bottom = 1080 };
    private bool _isRefreshing;
    private (TextBox Box, int Zone, long Time)? _lastStep;

    private ZoneDrag? _drag;
    private int _dragIndex; // One past the end of the list while drawing a new zone.

    public ZoneEditor()
    {
        InitializeComponent();
        ZoneList.ItemsSource = _listItems;

        foreach (var (name, presetZones) in Presets)
        {
            var button = new Button { Content = name, Style = (Style)FindResource("ActionButton") };
            button.Click += (_, _) => Change([.. presetZones], 0);
            PresetPanel.Children.Add(button);
        }
        Refresh();
    }

    public static IReadOnlyList<Zone> DefaultZones { get; } = [Zone.LeftThird, Zone.CenterThird, Zone.RightThird];

    /// <summary>Raised after each finished change, but not while the mouse is still dragging.</summary>
    public event Action<IReadOnlyList<Zone>>? ZonesChanged;

    /// <summary>Raised to explain why a typed size wasn't used as it was.</summary>
    public event Action<string>? Notice;

    public void Load(IEnumerable<Zone> zones)
    {
        Surface.ReleaseMouseCapture(); // Cancels any drag.
        _zones = zones.ToList();
        _undo.Clear();
        _lastStep = null;
        _selected = _zones.Count > 0 ? 0 : -1;
        Refresh();
    }

    /// <summary>Sets the monitor area that sizes are shown for.</summary>
    internal void SetScreen(NativeMethods.RECT workArea)
    {
        if (workArea.Width <= 0 || workArea.Height <= 0
            || (workArea.Width == _screen.Width && workArea.Height == _screen.Height))
            return;
        _screen = new NativeMethods.RECT { Right = workArea.Width, Bottom = workArea.Height };
        FitSurface();
    }

    /// <param name="joinLast">Makes undo treat this and the last change as one.</param>
    private void Change(List<Zone> zones, int select, bool joinLast = false)
    {
        _lastStep = null;
        _selected = Math.Min(select, zones.Count - 1);
        var changed = !zones.SequenceEqual(_zones);
        if (changed)
        {
            if (!joinLast || _undo.Count == 0)
                _undo.Push(_zones);
            _zones = zones;
        }
        Refresh();
        if (changed)
            ZonesChanged?.Invoke(_zones);
    }

    private void Undo()
    {
        if (_drag is not null || !_undo.TryPop(out var zones))
            return;
        _lastStep = null;
        _zones = zones;
        _selected = Math.Clamp(_selected, Math.Min(0, zones.Count - 1), zones.Count - 1);
        Refresh();
        ZonesChanged?.Invoke(_zones);
    }

    private void RemoveSelected()
    {
        if (_drag is not null || _selected < 0)
            return;
        var listHadFocus = ZoneList.IsKeyboardFocusWithin;
        Change(_zones.Where((_, i) => i != _selected).ToList(), _selected);
        if (listHadFocus)
            ZoneList.Focus();
    }

    private void FitSurface()
    {
        const double frame = 2;
        var room = new Size(Math.Max(1, SurfaceHost.ActualWidth - frame), Math.Max(1, SurfaceHost.ActualHeight - frame));
        var scale = Math.Min(room.Width / _screen.Width, room.Height / _screen.Height);
        Surface.Width = _screen.Width * scale;
        Surface.Height = _screen.Height * scale;
        Canvas.SetLeft(SurfaceFrame, (room.Width - Surface.Width) / 2);
        Refresh();
    }

    /// <summary>The zones as they look right now, including the one being dragged.</summary>
    private List<Zone> GetShownZones()
    {
        var zones = _zones.ToList();
        if (_drag?.Zone is { } dragged)
        {
            if (_dragIndex < zones.Count)
                zones[_dragIndex] = dragged;
            else
                zones.Add(dragged);
        }
        return zones;
    }

    private void Refresh()
    {
        var zones = GetShownZones();
        _isRefreshing = true;

        // Only touch entries that changed, so refreshing can't interrupt a click on another one.
        for (var i = 0; i < zones.Count; i++)
        {
            var text = $"{i + 1}:  {DescribeSize(zones[i])}";
            if (i == _listItems.Count)
                _listItems.Add(text);
            else if (_listItems[i] != text)
                _listItems[i] = text;
        }
        while (_listItems.Count > zones.Count)
            _listItems.RemoveAt(_listItems.Count - 1);
        ZoneList.SelectedIndex = _selected;

        var selected = _selected >= 0 && _selected < zones.Count ? zones[_selected] : null;
        ShowPixels(selected);
        PixelPanel.IsEnabled = RemoveZoneButton.IsEnabled = selected is not null;
        UndoButton.IsEnabled = _undo.Count > 0;
        ScreenText.Text = $"Your screen has {_screen.Width} × {_screen.Height} px for windows. Other monitors use the same zones, scaled to fit.";
        _isRefreshing = false;

        Draw(zones, selected);
    }

    private string DescribeSize(Zone zone)
    {
        var pixels = zone.ToPixels(_screen);
        return $"{pixels.Width} × {pixels.Height}";
    }

    private void ShowPixels(Zone? zone)
    {
        var pixels = zone?.ToPixels(_screen);
        WidthBox.Text = pixels?.Width.ToString(CultureInfo.CurrentCulture) ?? "";
        HeightBox.Text = pixels?.Height.ToString(CultureInfo.CurrentCulture) ?? "";
        LeftBox.Text = pixels?.Left.ToString(CultureInfo.CurrentCulture) ?? "";
        TopBox.Text = pixels?.Top.ToString(CultureInfo.CurrentCulture) ?? "";
    }

    private void Draw(List<Zone> zones, Zone? selected)
    {
        Surface.Children.Clear();
        if (double.IsNaN(Surface.Width))
            return; // Not laid out yet.

        for (var column = 1; column < ZoneDrag.Columns; column++)
            AddGridLine(column * Surface.Width / ZoneDrag.Columns, true, column % 4 == 0);
        for (var row = 1; row < ZoneDrag.Rows; row++)
            AddGridLine(row * Surface.Height / ZoneDrag.Rows, false, row % 4 == 0);

        // Largest first, so a small zone is never buried.
        foreach (var (zone, index) in zones.Select((z, i) => (z, i)).OrderByDescending(p => Area(p.z)))
            AddShape(zone, index, index == _selected);
        if (selected is not null)
            AddHandles(selected);
    }

    private void AddGridLine(double position, bool vertical, bool strong) => Surface.Children.Add(new Line
    {
        X1 = vertical ? position : 0,
        Y1 = vertical ? 0 : position,
        X2 = vertical ? position : Surface.Width,
        Y2 = vertical ? Surface.Height : position,
        Stroke = strong ? Brushes.LightGray : Brushes.WhiteSmoke,
        StrokeThickness = 1,
        SnapsToDevicePixels = true,
        IsHitTestVisible = false,
    });

    private void AddShape(Zone zone, int index, bool isSelected)
    {
        var shape = new Border
        {
            Width = (zone.Right - zone.Left) * Surface.Width,
            Height = (zone.Bottom - zone.Top) * Surface.Height,
            Background = new SolidColorBrush(Color.FromArgb(isSelected ? (byte)0x80 : (byte)0x38, 0x00, 0x78, 0xD7)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x5A, 0x9E)),
            BorderThickness = new Thickness(isSelected ? 2 : 1),
            IsHitTestVisible = false,
            ClipToBounds = true,
            Child = new TextBlock
            {
                Text = $"{index + 1}\n{DescribeSize(zone)}",
                Foreground = Brushes.Black,
                Margin = new Thickness(8, 6, 4, 4),
            },
        };
        Canvas.SetLeft(shape, zone.Left * Surface.Width);
        Canvas.SetTop(shape, zone.Top * Surface.Height);
        Surface.Children.Add(shape);
    }

    private void AddHandles(Zone zone)
    {
        const double size = 8;
        foreach (var x in new[] { zone.Left, (zone.Left + zone.Right) / 2, zone.Right })
        {
            foreach (var y in new[] { zone.Top, (zone.Top + zone.Bottom) / 2, zone.Bottom })
            {
                if (x > zone.Left && x < zone.Right && y > zone.Top && y < zone.Bottom)
                    continue; // The middle.

                var handle = new Rectangle
                {
                    Width = size, Height = size, Fill = Brushes.White, IsHitTestVisible = false,
                    Stroke = new SolidColorBrush(Color.FromRgb(0x00, 0x5A, 0x9E)), StrokeThickness = 1.5,
                };
                Canvas.SetLeft(handle, Math.Clamp(x * Surface.Width - size / 2, 0, Math.Max(0, Surface.Width - size)));
                Canvas.SetTop(handle, Math.Clamp(y * Surface.Height - size / 2, 0, Math.Max(0, Surface.Height - size)));
                Surface.Children.Add(handle);
            }
        }
    }

    private static double Area(Zone zone) => (zone.Right - zone.Left) * (zone.Bottom - zone.Top);

    /// <summary>What a drag from this point would do. The selected zone's edges win where zones touch.</summary>
    private (int Index, Grip X, Grip Y) HitTest(Point point)
    {
        if (_selected >= 0)
        {
            var (x, y) = GetGrips(_zones[_selected], point);
            if (x is Grip.Low or Grip.High || y is Grip.Low or Grip.High)
                return (_selected, x, y);
        }

        var (px, py) = (point.X / Surface.Width, point.Y / Surface.Height);
        var index = Enumerable.Range(0, _zones.Count)
            .Where(i => _zones[i] is var z && px >= z.Left && px <= z.Right && py >= z.Top && py <= z.Bottom)
            .OrderBy(i => Area(_zones[i]))
            .FirstOrDefault(-1);
        if (index < 0)
            return (-1, Grip.New, Grip.New);

        var grips = GetGrips(_zones[index], point);
        return (index, grips.X, grips.Y);
    }

    private (Grip X, Grip Y) GetGrips(Zone zone, Point point)
    {
        var x = GetGrip(point.X, zone.Left * Surface.Width, zone.Right * Surface.Width);
        var y = GetGrip(point.Y, zone.Top * Surface.Height, zone.Bottom * Surface.Height);
        if (x == Grip.None || y == Grip.None)
            return (Grip.None, Grip.None); // Outside the zone.

        // Both means between the edges. Away from every edge, that moves the zone; otherwise only the edge moves.
        return (x, y) switch
        {
            (Grip.Both, Grip.Both) => (x, y),
            (Grip.Both, _) => (Grip.None, y),
            (_, Grip.Both) => (x, Grip.None),
            _ => (x, y),
        };
    }

    private static Grip GetGrip(double position, double low, double high)
    {
        var reach = Math.Min(7, (high - low) / 4); // Leaves room to grab the middle of a small zone.
        if (position < low - reach || position > high + reach)
            return Grip.None;
        if (position <= low + reach)
            return Grip.Low;
        return position >= high - reach ? Grip.High : Grip.Both;
    }

    private static Cursor GetCursor(Grip x, Grip y) => (x, y) switch
    {
        (Grip.New, _) => Cursors.Cross,
        (Grip.Both, Grip.Both) => Cursors.SizeAll,
        (Grip.None, _) => Cursors.SizeNS,
        (_, Grip.None) => Cursors.SizeWE,
        _ => x == y ? Cursors.SizeNWSE : Cursors.SizeNESW,
    };

    private static bool IsShiftDown => (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

    private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        Surface.Focus(); // Also finishes any typing in a size box, before the zones are used below.

        var mouse = e.GetPosition(Surface);
        var (index, x, y) = HitTest(mouse);
        var others = _zones.Where((_, i) => i != index).ToList();
        Zone start;
        if (index < 0)
        {
            var left = ZoneDrag.Stick(mouse.X / Surface.Width, ZoneDrag.Columns, Surface.Width,
                others.SelectMany(z => new[] { z.Left, z.Right }));
            var top = ZoneDrag.Stick(mouse.Y / Surface.Height, ZoneDrag.Rows, Surface.Height,
                others.SelectMany(z => new[] { z.Top, z.Bottom }));
            start = new Zone(left, top, left, top);
        }
        else
        {
            start = _zones[index];
        }

        _dragIndex = index < 0 ? _zones.Count : index;
        _selected = index;
        _drag = new ZoneDrag(start, x, y, others, new Size(_screen.Width, _screen.Height),
            new Size(Surface.Width, Surface.Height), VisualTreeHelper.GetDpi(this).DpiScaleX, mouse);
        Surface.Cursor = GetCursor(x, y);
        Surface.CaptureMouse();
        Refresh();
    }

    private void OnSurfaceMouseMove(object sender, MouseEventArgs e)
    {
        var mouse = e.GetPosition(Surface);
        if (_drag is null)
        {
            var (_, x, y) = HitTest(mouse);
            Surface.Cursor = GetCursor(x, y);
            return;
        }

        var before = _drag.Zone;
        _drag.MoveTo(mouse, IsShiftDown);
        if (_drag.Zone == before)
            return;
        if (_dragIndex == _zones.Count)
            _selected = _drag.Zone is null ? -1 : _dragIndex;
        Refresh();
    }

    private void OnSurfaceMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag is null)
            return;
        var zones = GetShownZones();
        _drag = null;
        Surface.ReleaseMouseCapture();
        Change(zones, _selected);
    }

    /// <summary>Anything that takes the mouse away before it is released, such as Esc, cancels the drag.</summary>
    private void OnSurfaceLostCapture(object sender, MouseEventArgs e)
    {
        if (_drag is null)
            return;
        _drag = null;
        _selected = Math.Min(_selected, _zones.Count - 1);
        Refresh();
    }

    private void OnHostSizeChanged(object sender, SizeChangedEventArgs e) => FitSurface();

    private void OnListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isRefreshing || _drag is not null)
            return;
        _selected = ZoneList.SelectedIndex;
        Refresh();
    }

    private void OnAddClick(object sender, RoutedEventArgs e) =>
        Change([.. _zones, new Zone(0.25, 0.25, 0.75, 0.75)], _zones.Count);

    private void OnRemoveClick(object sender, RoutedEventArgs e) => RemoveSelected();

    private void OnUndoClick(object sender, RoutedEventArgs e) => Undo();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _drag is not null)
            Surface.ReleaseMouseCapture();
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            Undo();
        else if (e.Key == Key.Delete && e.OriginalSource is not TextBox)
            RemoveSelected();
        else
            return;
        e.Handled = true;
    }

    private void OnPixelBoxLostFocus(object sender, RoutedEventArgs e) => ApplyPixels((TextBox)sender, 0);

    private static int StepSize => IsShiftDown ? 10 : 1;

    private void OnMinusClick(object sender, RoutedEventArgs e) => StepPixels(sender, -StepSize);

    private void OnPlusClick(object sender, RoutedEventArgs e) => StepPixels(sender, StepSize);

    private void StepPixels(object button, int step)
    {
        var box = (TextBox)((FrameworkElement)button).Tag;
        box.Focus(); // Also applies anything typed in another box.
        ApplyPixels(box, step);
        box.SelectAll();
    }

    private void OnPixelBoxKeyDown(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;
        switch (e.Key)
        {
            case Key.Enter:
                ApplyPixels(box, 0);
                break;
            case Key.Up:
                ApplyPixels(box, StepSize);
                break;
            case Key.Down:
                ApplyPixels(box, -StepSize);
                break;
            case Key.Escape:
                Refresh();
                break;
            default:
                return;
        }
        box.SelectAll();
        e.Handled = true;
    }

    /// <summary>Uses the number typed in a box, plus a step, limited to what fits on the screen.</summary>
    private void ApplyPixels(TextBox box, int step)
    {
        if (_drag is not null || _selected < 0 || _selected >= _zones.Count)
            return;

        var zone = _zones[_selected];
        var pixels = zone.ToPixels(_screen);
        var (current, minimum, maximum) =
            box == WidthBox ? (pixels.Width, ZoneDrag.MinimumPixels, _screen.Width - pixels.Left)
            : box == HeightBox ? (pixels.Height, ZoneDrag.MinimumPixels, _screen.Height - pixels.Top)
            : box == LeftBox ? (pixels.Left, 0, _screen.Width - pixels.Width)
            : (pixels.Top, 0, _screen.Height - pixels.Height);

        if (!int.TryParse(box.Text, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out var typed))
        {
            Notice?.Invoke("Type a whole number of pixels.");
            Refresh();
            return;
        }

        var wanted = typed + step;
        var value = Math.Max(Math.Min(wanted, maximum), Math.Min(minimum, maximum));
        if (value != current)
        {
            // Only replace the edges that move, so the others stay exact, such as a third of the screen.
            double width = _screen.Width, height = _screen.Height;
            var changed =
                box == WidthBox ? zone with { Right = (pixels.Left + value) / width }
                : box == HeightBox ? zone with { Bottom = (pixels.Top + value) / height }
                : box == LeftBox ? zone with { Left = value / width, Right = (value + pixels.Width) / width }
                : zone with { Top = value / height, Bottom = (value + pixels.Height) / height };
            var zones = _zones.ToList();
            zones[_selected] = changed;

            // Holding a button or key makes many small changes, which should undo together.
            const long pause = 1000;
            var now = Environment.TickCount64;
            var joinLast = step != 0 && _lastStep is { } last
                && last.Box == box && last.Zone == _selected && now - last.Time < pause;
            Change(zones, _selected, joinLast);
            if (step != 0)
                _lastStep = (box, _selected, now);
        }
        else
        {
            Refresh();
        }

        if (value != wanted)
            Notice?.Invoke($"Used {value} px, the {(wanted > value ? "most that fits there" : "smallest allowed")}.");
    }
}
