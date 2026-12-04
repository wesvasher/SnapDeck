using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SnapDeck;

/// <summary>Lets the user draw zones on a small picture of the screen.</summary>
public partial class ZoneEditorWindow : Window
{
    // Drawing sticks to this grid. 24 by 12 gives exact halves, thirds, quarters and sixths.
    private const int Columns = 24;
    private const int Rows = 12;
    private const int MinimumCells = 2;

    private static readonly (string Name, Zone[] Zones)[] Presets =
    [
        ("Halves", [Zone.LeftHalf, Zone.RightHalf]),
        ("Thirds", [Zone.LeftThird, Zone.CenterThird, Zone.RightThird]),
        ("Quarters", [Zone.TopLeft, Zone.TopRight, Zone.BottomLeft, Zone.BottomRight]),
        ("Wide center", [new(0, 0, 0.25, 1), new(0.25, 0, 0.75, 1), new(0.75, 0, 1, 1)]),
        ("Clear", []),
    ];

    private readonly List<Zone> _zones;
    private (int Column, int Row)? _drawStart;
    private Zone? _drawing;

    /// <param name="aspectRatio">Width divided by height of the screen to picture.</param>
    public ZoneEditorWindow(IEnumerable<Zone> zones, double aspectRatio)
    {
        InitializeComponent();
        _zones = zones.ToList();

        Surface.Width = Math.Min(640, 400 * aspectRatio);
        Surface.Height = Surface.Width / aspectRatio;

        foreach (var (name, presetZones) in Presets)
        {
            var button = new Button { Content = name, Style = (Style)FindResource("ActionButton") };
            button.Click += (_, _) =>
            {
                _zones.Clear();
                _zones.AddRange(presetZones);
                Redraw();
            };
            PresetPanel.Children.Add(button);
        }
        Redraw();
    }

    public static IReadOnlyList<Zone> DefaultZones { get; } = [Zone.LeftThird, Zone.CenterThird, Zone.RightThird];

    public IReadOnlyList<Zone> Zones => _zones;

    private void Redraw()
    {
        Surface.Children.Clear();

        for (var column = 1; column < Columns; column++)
            AddGridLine(column * Surface.Width / Columns, 0, column * Surface.Width / Columns, Surface.Height);
        for (var row = 1; row < Rows; row++)
            AddGridLine(0, row * Surface.Height / Rows, Surface.Width, row * Surface.Height / Rows);

        // Largest first, so a small zone's remove button is never buried.
        foreach (var zone in _zones.OrderByDescending(z => (z.Right - z.Left) * (z.Bottom - z.Top)))
            AddShape(zone, 0x50, CreateRemoveButton(zone));
        if (_drawing is not null)
            AddShape(_drawing, 0xA0, null);
    }

    private void AddGridLine(double x1, double y1, double x2, double y2) => Surface.Children.Add(new Line
    {
        X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
        Stroke = Brushes.Gainsboro, StrokeThickness = 1, SnapsToDevicePixels = true, IsHitTestVisible = false,
    });

    private void AddShape(Zone zone, byte opacity, Button? button)
    {
        var shape = new Border
        {
            Width = (zone.Right - zone.Left) * Surface.Width,
            Height = (zone.Bottom - zone.Top) * Surface.Height,
            Background = new SolidColorBrush(Color.FromArgb(opacity, 0x00, 0x78, 0xD7)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x5A, 0x9E)),
            BorderThickness = new Thickness(1.5),
            Child = button,
        };
        Canvas.SetLeft(shape, zone.Left * Surface.Width);
        Canvas.SetTop(shape, zone.Top * Surface.Height);
        Surface.Children.Add(shape);
    }

    private Button CreateRemoveButton(Zone zone)
    {
        var button = new Button
        {
            Content = "×",
            Width = 20,
            Height = 20,
            Padding = new Thickness(0, -2, 0, 0),
            Margin = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = Cursors.Arrow,
            ToolTip = "Remove this zone",
        };
        AutomationProperties.SetName(button, $"Remove zone {_zones.IndexOf(zone) + 1}");
        button.Click += (_, _) =>
        {
            _zones.Remove(zone);
            Redraw();
        };
        return button;
    }

    private (int Column, int Row) CellAt(Point point) => (
        Math.Clamp((int)(point.X / Surface.Width * Columns), 0, Columns - 1),
        Math.Clamp((int)(point.Y / Surface.Height * Rows), 0, Rows - 1));

    private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        _drawStart = CellAt(e.GetPosition(Surface));
        Surface.CaptureMouse();
    }

    private void OnSurfaceMouseMove(object sender, MouseEventArgs e)
    {
        if (_drawStart is not { } start)
            return;

        var end = CellAt(e.GetPosition(Surface));
        var left = Math.Min(start.Column, end.Column);
        var top = Math.Min(start.Row, end.Row);
        var right = Math.Max(start.Column, end.Column) + 1;
        var bottom = Math.Max(start.Row, end.Row) + 1;

        // Ignore stray clicks and slivers.
        _drawing = right - left >= MinimumCells && bottom - top >= MinimumCells
            ? new Zone(left / (double)Columns, top / (double)Rows, right / (double)Columns, bottom / (double)Rows)
            : null;
        Redraw();
    }

    private void OnSurfaceMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_drawing is not null && !_zones.Contains(_drawing))
            _zones.Add(_drawing);
        Surface.ReleaseMouseCapture();
    }

    private void OnSurfaceLostCapture(object sender, MouseEventArgs e)
    {
        _drawStart = null;
        _drawing = null;
        Redraw();
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
