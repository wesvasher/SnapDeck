using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SnapDeck;

/// <summary>A small picture of where a workspace's windows go, with one screen for each monitor it uses.</summary>
internal static class WorkspacePreview
{
    private const double ScreenShape = 16 / 9.0;
    private const double Gap = 4;

    private static readonly Zone FullScreen = new(0, 0, 1, 1);
    private static readonly Brush Screen = Frozen(0x15, 0x15, 0x15);
    private static readonly Brush Fill = Frozen(0x2B, 0x4A, 0x66);
    private static readonly Brush FrontFill = Frozen(0x00, 0x6C, 0xBE);
    private static readonly Brush Outline = Frozen(0x8A, 0xB4, 0xD8);

    public static FrameworkElement Create(Workspace workspace, double width)
    {
        var shown = workspace.Windows.Where(w => w.Position.State != PlacementState.Minimized).ToList();
        var monitors = shown.GroupBy(w => w.Position.Monitor).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        var count = Math.Max(1, monitors.Count);
        var screenWidth = (width - Gap * (count - 1)) / count;

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < count; i++)
        {
            var screen = new Canvas
            {
                Width = screenWidth,
                Height = screenWidth / ScreenShape,
                Background = Screen,
                ClipToBounds = true,
                Margin = new Thickness(i == 0 ? 0 : Gap, 0, 0, 0),
            };
            if (i < monitors.Count)
            {
                // Windows are saved front first, so draw them in reverse.
                foreach (var window in monitors[i].Reverse())
                    screen.Children.Add(CreateWindow(window, ReferenceEquals(window, shown[0]), screen));
            }
            row.Children.Add(screen);
        }

        // The same height for every card, however many monitors it shows.
        return new Grid { Width = width, Height = width / ScreenShape, Children = { row } };
    }

    private static Border CreateWindow(SavedWindow window, bool isFront, Canvas screen)
    {
        var zone = window.Position.Zone ?? FullScreen;
        var shape = new Border
        {
            Width = Math.Max(2, (zone.Right - zone.Left) * screen.Width),
            Height = Math.Max(2, (zone.Bottom - zone.Top) * screen.Height),
            Background = isFront ? FrontFill : Fill,
            BorderBrush = Outline,
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = new TextBlock
            {
                Text = window.ProcessName,
                FontSize = 10,
                Foreground = Brushes.White,
                Margin = new Thickness(4, 2, 2, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            },
        };
        Canvas.SetLeft(shape, zone.Left * screen.Width);
        Canvas.SetTop(shape, zone.Top * screen.Height);
        return shape;
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
