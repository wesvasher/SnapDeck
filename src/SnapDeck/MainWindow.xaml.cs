using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace SnapDeck;

public partial class MainWindow : Window
{
    private HotkeyService? _hotkeys;
    private List<WindowInfo> _shown = [];

    public MainWindow()
    {
        InitializeComponent();
        HotkeyList.ItemsSource = HotkeyService.Hotkeys;
        Activated += (_, _) => RefreshWindows();
        RefreshWindows();
        UpdateButtons();
    }

    private WindowInfo? Selected => WindowList.SelectedItem as WindowInfo;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _hotkeys = new HotkeyService((HwndSource)PresentationSource.FromVisual(this));
        _hotkeys.ActionFailed += hotkey =>
            StatusText.Text = $"{hotkey.Description} didn't work on that window. It may be running as administrator, " +
                              "not responding, or there may be no other monitor.";

        StatusText.Text = _hotkeys.Unavailable.Count == 0
            ? "Shortcuts work in any app while SnapDeck is open."
            : "Already used by another app: " + string.Join(", ", _hotkeys.Unavailable.Select(h => h.Shortcut));
    }

    protected override void OnClosed(EventArgs e)
    {
        _hotkeys?.Dispose();
        base.OnClosed(e);
    }

    private void RefreshWindows()
    {
        var search = SearchBox.Text.Trim();
        var windows = WindowService.GetOpenWindows()
            .Where(w => w.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                     || w.ProcessName.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .ToList();

        // Leave the list alone when nothing changed, so a refresh never interrupts a click.
        if (windows.SequenceEqual(_shown))
            return;

        var selectedHandle = Selected?.Handle;
        _shown = windows;
        WindowList.ItemsSource = windows;
        WindowList.SelectedItem = windows.FirstOrDefault(w => w.Handle == selectedHandle);
    }

    private void FocusSelected()
    {
        if (Selected is { } window && !WindowService.Focus(window.Handle))
            StatusText.Text = $"Couldn't switch to {window.Title}.";
    }

    private void UpdateButtons() =>
        FocusButton.IsEnabled = MinimizeButton.IsEnabled = CloseButton.IsEnabled = Selected is not null;

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => RefreshWindows();

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _shown.Count > 0)
        {
            WindowList.SelectedItem ??= _shown[0];
            FocusSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            SearchBox.Clear();
            e.Handled = true;
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            FocusSelected();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e) => FocusSelected();

    private void OnFocusClick(object sender, RoutedEventArgs e) => FocusSelected();

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        if (Selected is { } window)
            WindowService.Minimize(window.Handle);
    }

    private async void OnCloseClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } window)
            return;

        if (!WindowService.RequestClose(window.Handle))
        {
            StatusText.Text = $"Couldn't close {window.Title}. It may be running as administrator.";
            return;
        }

        await Task.Delay(500); // Give the app a moment to close before updating the list.
        RefreshWindows();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => RefreshWindows();
}
