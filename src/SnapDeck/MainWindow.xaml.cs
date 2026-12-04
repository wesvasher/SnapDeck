using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace SnapDeck;

public partial class MainWindow : Window
{
    private LayoutHotkey? _hotkey;
    private List<WindowInfo> _shown = [];
    private readonly LayoutStore _layoutStore = new(LayoutStore.DefaultPath);
    private List<Layout> _layouts = [];
    private readonly ZoneDesigns _designs = new(new(ZoneDesignStore.DefaultPath), new(ZoneStore.DefaultPath));
    private DragZoneService? _dragZones;
    private bool _isShowingAutoStart;
    private bool _isShowingDesigns;

    public MainWindow()
    {
        InitializeComponent();
        UpdateLayoutButtons();
        HotkeyText.Text = $"Press {LayoutHotkey.Label} in any app to see your layouts and switch between them.";
        Activated += (_, _) =>
        {
            RefreshWindows();
            UpdateEditorScreen();
        };
        LocationChanged += (_, _) => UpdateEditorScreen();
        ZonesEditor.ZonesChanged += OnZonesChanged;
        ZonesEditor.Notice += message => StatusText.Text = message;
        RefreshWindows();
        UpdateButtons();
    }

    public event Action? HiddenToTray;

    /// <summary>Raised when the layout shortcut is pressed in any app.</summary>
    public event Action? HudRequested;

    public IReadOnlyList<Layout> Layouts => _layouts;

    public IReadOnlyList<ZoneDesign> Designs => _designs.All;

    /// <summary>False if the saved designs can't be changed safely.</summary>
    public bool CanChangeDesigns => ZonesPanel.IsEnabled;

    private WindowInfo? Selected => WindowList.SelectedItem as WindowInfo;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _hotkey = new LayoutHotkey(HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!);
        _hotkey.Pressed += () => HudRequested?.Invoke();

        StatusText.Text = _hotkey.IsAvailable
            ? $"Drag zones and {LayoutHotkey.Label} keep working when you close this window. To quit, use the icon by the clock."
            : $"{LayoutHotkey.Label} is already used by another app, so it won't show your layouts.";

        LoadLayouts();
        StartDragZones();
        ShowDesigns();
        UpdateEditorScreen();
    }

    /// <summary>Set when SnapDeck is quitting. Until then, closing the window only hides it.</summary>
    public bool IsExiting { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (IsExiting)
            return;
        e.Cancel = true;
        HideToTray();
    }

    /// <summary>Without a taskbar button, Windows would shrink a minimized window to a stub on the desktop.</summary>
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized)
            HideToTray();
    }

    private void HideToTray()
    {
        Hide();
        HiddenToTray?.Invoke();
    }

    public event Action<bool>? AutoStartChangeRequested;

    public void ShowAutoStart(bool isOn)
    {
        _isShowingAutoStart = true;
        AutoStartBox.IsChecked = isOn;
        _isShowingAutoStart = false;
        AutoStartBox.IsEnabled = AutoStart.IsSupported;
        if (!AutoStart.IsSupported)
            AutoStartBox.Content = "Start with Windows (installed copy)";
    }

    // Not a Click handler, because screen readers can change the box without clicking it.
    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        if (!_isShowingAutoStart)
            AutoStartChangeRequested?.Invoke(AutoStartBox.IsChecked == true);
    }

    protected override void OnClosed(EventArgs e)
    {
        _hotkey?.Dispose();
        _dragZones?.Dispose();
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

    private Layout? SelectedLayout => LayoutList.SelectedItem as Layout;

    private void LoadLayouts()
    {
        try
        {
            ShowLayouts(_layoutStore.Load(out var setAsidePath) ?? [], null);
            if (setAsidePath is not null)
                StatusText.Text = $"Your saved layouts couldn't be read. The file was kept as {setAsidePath}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Saving now could overwrite layouts we weren't able to read.
            LayoutPanel.IsEnabled = false;
            StatusText.Text = $"Layouts are off because the saved file couldn't be opened: {e.Message}";
        }
    }

    private void StartDragZones()
    {
        _dragZones = new DragZoneService { Zones = _designs.Current.Zones };
        _dragZones.SnapFailed += () =>
            StatusText.Text = "Couldn't move that window to the zone. It may be running as administrator or not responding.";

        // Add to the status instead of replacing it, so a problem with layouts stays visible.
        if (!_dragZones.IsAvailable)
        {
            ZonesPanel.IsEnabled = false;
            StatusText.Text += " Drag zones are off because Windows didn't allow them to start.";
            return;
        }

        try
        {
            _designs.Load(out var setAsidePath);
            if (setAsidePath is not null)
                StatusText.Text += $" Your zones couldn't be read, so the defaults are in use. The file was kept as {setAsidePath}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Saving now could overwrite zones we weren't able to read.
            ZonesPanel.IsEnabled = false;
            StatusText.Text += $" The default zones are in use because the saved file couldn't be opened: {e.Message}";
        }
    }

    /// <summary>Goes back to the zone editor, which is what SnapDeck opens with.</summary>
    public void ShowZones() => ZonesTab.IsSelected = true;

    public void ShowLayoutsTab() => LayoutsTab.IsSelected = true;

    /// <summary>The editor shows pixel sizes for the monitor this window is on.</summary>
    private void UpdateEditorScreen()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != 0)
            ZonesEditor.SetScreen(WindowService.GetWorkArea(
                NativeMethods.MonitorFromWindow(handle, NativeMethods.MONITOR_DEFAULTTONEAREST)));
    }

    private void OnZonesChanged(IReadOnlyList<Zone> zones)
    {
        if (_dragZones is null)
            return;

        _dragZones.Zones = zones;
        if (!TryChangeDesigns(() => _designs.SetZones(zones)))
            return;
        StatusText.Text = $"Saved \"{_designs.Current.Name}\" with " + zones.Count switch
        {
            0 => "no zones, so dragging with Shift does nothing.",
            1 => "1 zone.",
            var count => $"{count} zones.",
        };
    }

    /// <summary>Shows the saved designs and puts the current one to use.</summary>
    private void ShowDesigns()
    {
        _isShowingDesigns = true;
        DesignBox.ItemsSource = _designs.All.Select(d => d.Name).ToList();
        DesignBox.SelectedItem = _designs.Current.Name;
        _isShowingDesigns = false;

        DeleteDesignButton.IsEnabled = _designs.All.Count > 1;
        ZonesEditor.Load(_designs.Current.Zones);
        if (_dragZones is not null)
            _dragZones.Zones = _designs.Current.Zones;
    }

    private bool TryChangeDesigns(Action change)
    {
        try
        {
            change();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"This change works until SnapDeck closes, but it couldn't be saved: {e.Message}";
            return false;
        }
    }

    public void SelectDesign(string name)
    {
        var saved = TryChangeDesigns(() => _designs.Select(name));
        ShowDesigns();
        if (saved)
            StatusText.Text = $"Now using \"{_designs.Current.Name}\".";
    }

    private void OnDesignSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_isShowingDesigns && DesignBox.SelectedItem is string name)
            SelectDesign(name);
    }

    private void OnNewDesignClick(object sender, RoutedEventArgs e)
    {
        if (NamePrompt.Ask(this, "New zone design", "", _designs.Contains) is not { } name)
            return;
        var saved = TryChangeDesigns(() => _designs.AddCopy(name));
        ShowDesigns();
        if (saved)
            StatusText.Text = $"Created \"{name}\" as a copy. Changes you make now are saved to it.";
    }

    private void OnRenameDesignClick(object sender, RoutedEventArgs e)
    {
        var current = _designs.Current.Name;

        // Its own name isn't taken, so that changing only the capitals works.
        bool IsTaken(string name) => _designs.Contains(name) && !name.Equals(current, StringComparison.CurrentCultureIgnoreCase);
        if (NamePrompt.Ask(this, "Rename zone design", current, IsTaken) is not { } name)
            return;
        var saved = TryChangeDesigns(() => _designs.Rename(name));
        ShowDesigns();
        if (saved)
            StatusText.Text = $"Renamed to \"{name}\".";
    }

    private void OnDeleteDesignClick(object sender, RoutedEventArgs e)
    {
        var name = _designs.Current.Name;
        if (!Confirm($"Delete the zone design \"{name}\"?"))
            return;
        var saved = TryChangeDesigns(_designs.DeleteCurrent);
        ShowDesigns();
        if (saved)
            StatusText.Text = $"Deleted \"{name}\". Now using \"{_designs.Current.Name}\".";
    }

    private void ShowLayouts(IEnumerable<Layout> layouts, string? selectName)
    {
        _layouts = layouts.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        LayoutList.ItemsSource = _layouts;
        LayoutList.SelectedItem = _layouts.FirstOrDefault(l => l.Name == selectName);
    }

    private bool TryStoreLayouts(List<Layout> layouts, string? selectName)
    {
        try
        {
            _layoutStore.Save(layouts);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Couldn't save the change to your layouts: {e.Message}";
            return false;
        }
        ShowLayouts(layouts, selectName);
        return true;
    }

    private void SaveLayout()
    {
        var name = LayoutNameBox.Text.Trim();
        if (name.Length == 0)
            return;

        var others = _layouts.Where(l => !l.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (others.Count < _layouts.Count && !Confirm($"Replace the saved layout \"{name}\"?"))
            return;

        var layout = LayoutService.Capture(name);
        if (TryStoreLayouts([.. others, layout], name))
        {
            LayoutNameBox.Clear();
            StatusText.Text = $"Saved \"{name}\" with {CountWindows(layout.Windows.Count)}.";
        }
    }

    private void RestoreSelectedLayout()
    {
        if (SelectedLayout is not { } layout)
            return;
        RestoreLayout(layout, out _);
        Activate(); // Restored windows come to the front; keep the result visible.
    }

    /// <summary>Restores a layout and describes how it went.</summary>
    public RestoreResult RestoreLayout(Layout layout, out string status)
    {
        var result = LayoutService.Restore(layout);

        status = $"Restored {CountWindows(result.Restored)} from \"{layout.Name}\".";
        if (result.NotOpen.Count > 0)
            status += $" Not open: {ListApps(result.NotOpen)}.";
        if (result.Failed.Count > 0)
            status += $" Couldn't move: {ListApps(result.Failed)} (running as administrator or not responding).";
        StatusText.Text = status;
        return result;
    }

    private static string CountWindows(int count) => count == 1 ? "1 window" : $"{count} windows";

    private static string ListApps(IEnumerable<SavedWindow> windows) =>
        string.Join(", ", windows.Select(w => w.ProcessName).Distinct().Order());

    private bool Confirm(string question) =>
        MessageBox.Show(this, question, "SnapDeck", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;

    private void UpdateLayoutButtons()
    {
        RestoreLayoutButton.IsEnabled = DeleteLayoutButton.IsEnabled = SelectedLayout is not null;
        SaveLayoutButton.IsEnabled = !string.IsNullOrWhiteSpace(LayoutNameBox.Text);
    }

    private void OnLayoutSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateLayoutButtons();

    private void OnLayoutNameChanged(object sender, TextChangedEventArgs e) => UpdateLayoutButtons();

    private void OnLayoutNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            SaveLayout();
    }

    private void OnSaveLayoutClick(object sender, RoutedEventArgs e) => SaveLayout();

    private void OnRestoreLayoutClick(object sender, RoutedEventArgs e) => RestoreSelectedLayout();

    private void OnLayoutDoubleClick(object sender, MouseButtonEventArgs e) => RestoreSelectedLayout();

    private void OnDeleteLayoutClick(object sender, RoutedEventArgs e)
    {
        if (SelectedLayout is not { } layout || !Confirm($"Delete the saved layout \"{layout.Name}\"?"))
            return;
        if (TryStoreLayouts(_layouts.Where(l => l != layout).ToList(), null))
            StatusText.Text = $"Deleted \"{layout.Name}\".";
    }
}
