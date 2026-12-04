using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace SnapDeck;

public partial class MainWindow : Window
{
    private WorkspaceHotkey? _hotkey;
    private List<WindowInfo> _shown = [];
    private readonly WorkspaceStore _workspaceStore = new(WorkspaceStore.DefaultPath);
    private List<Workspace> _workspaces = [];
    private readonly ZoneLayouts _layouts = new(new(ZoneLayoutStore.DefaultPath), new(ZoneStore.DefaultPath));
    private DragZoneService? _dragZones;
    private bool _isShowingAutoStart;
    private bool _isShowingLayouts;

    public MainWindow()
    {
        InitializeComponent();
        UpdateWorkspaceButtons();
        HotkeyText.Text = $"Press {WorkspaceHotkey.Label} in any app to see your workspaces and switch between them.";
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

    /// <summary>Raised when the workspace shortcut is pressed in any app.</summary>
    public event Action? HudRequested;

    public IReadOnlyList<Workspace> Workspaces => _workspaces;

    public IReadOnlyList<ZoneLayout> Layouts => _layouts.All;

    /// <summary>False if the saved layouts can't be changed safely.</summary>
    public bool CanChangeLayouts => LayoutsPanel.IsEnabled;

    private WindowInfo? Selected => WindowList.SelectedItem as WindowInfo;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _hotkey = new WorkspaceHotkey(HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!);
        _hotkey.Pressed += () => HudRequested?.Invoke();

        StatusText.Text = _hotkey.IsAvailable
            ? $"Drag zones and {WorkspaceHotkey.Label} keep working when you close this window. To quit, use the icon by the clock."
            : $"{WorkspaceHotkey.Label} is already used by another app, so it won't show your workspaces.";

        LoadWorkspaces();
        StartDragZones();
        ShowLayouts();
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

    private Workspace? SelectedWorkspace => WorkspaceList.SelectedItem as Workspace;

    private void LoadWorkspaces()
    {
        try
        {
            ShowWorkspaces(_workspaceStore.Load(out var setAsidePath) ?? [], null);
            if (setAsidePath is not null)
                StatusText.Text = $"Your saved workspaces couldn't be read. The file was kept as {setAsidePath}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Saving now could overwrite workspaces we weren't able to read.
            WorkspacePanel.IsEnabled = false;
            StatusText.Text = $"Workspaces are off because the saved file couldn't be opened: {e.Message}";
        }
    }

    private void StartDragZones()
    {
        _dragZones = new DragZoneService { Zones = _layouts.Current.Zones };
        _dragZones.SnapFailed += () =>
            StatusText.Text = "Couldn't move that window to the zone. It may be running as administrator or not responding.";

        // Add to the status instead of replacing it, so a problem with workspaces stays visible.
        if (!_dragZones.IsAvailable)
        {
            LayoutsPanel.IsEnabled = false;
            StatusText.Text += " Drag zones are off because Windows didn't allow them to start.";
            return;
        }

        try
        {
            _layouts.Load(out var setAsidePath);
            if (setAsidePath is not null)
                StatusText.Text += $" Your zones couldn't be read, so the defaults are in use. The file was kept as {setAsidePath}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Saving now could overwrite zones we weren't able to read.
            LayoutsPanel.IsEnabled = false;
            StatusText.Text += $" The default zones are in use because the saved file couldn't be opened: {e.Message}";
        }
    }

    /// <summary>Goes back to the layout editor, which is what SnapDeck opens with.</summary>
    public void ShowLayoutsTab() => LayoutsTab.IsSelected = true;

    public void ShowWorkspacesTab() => WorkspacesTab.IsSelected = true;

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
        if (!TryChangeLayouts(() => _layouts.SetZones(zones)))
            return;
        StatusText.Text = $"Saved \"{_layouts.Current.Name}\" with " + zones.Count switch
        {
            0 => "no zones, so dragging with Shift does nothing.",
            1 => "1 zone.",
            var count => $"{count} zones.",
        };
    }

    /// <summary>Shows the saved layouts and puts the current one to use.</summary>
    private void ShowLayouts()
    {
        _isShowingLayouts = true;
        LayoutBox.ItemsSource = _layouts.All.Select(l => l.Name).ToList();
        LayoutBox.SelectedItem = _layouts.Current.Name;
        _isShowingLayouts = false;

        DeleteLayoutButton.IsEnabled = _layouts.All.Count > 1;
        ZonesEditor.Load(_layouts.Current.Zones);
        if (_dragZones is not null)
            _dragZones.Zones = _layouts.Current.Zones;
    }

    private bool TryChangeLayouts(Action change)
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

    public void SelectLayout(string name)
    {
        var saved = TryChangeLayouts(() => _layouts.Select(name));
        ShowLayouts();
        if (saved)
            StatusText.Text = $"Now using \"{_layouts.Current.Name}\".";
    }

    private void OnLayoutSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_isShowingLayouts && LayoutBox.SelectedItem is string name)
            SelectLayout(name);
    }

    private void OnNewLayoutClick(object sender, RoutedEventArgs e)
    {
        if (NamePrompt.Ask(this, "New layout", "", _layouts.Contains) is not { } name)
            return;
        var saved = TryChangeLayouts(() => _layouts.AddCopy(name));
        ShowLayouts();
        if (saved)
            StatusText.Text = $"Created \"{name}\" as a copy. Changes you make now are saved to it.";
    }

    private void OnRenameLayoutClick(object sender, RoutedEventArgs e)
    {
        var current = _layouts.Current.Name;

        // Its own name isn't taken, so that changing only the capitals works.
        bool IsTaken(string name) => _layouts.Contains(name) && !name.Equals(current, StringComparison.CurrentCultureIgnoreCase);
        if (NamePrompt.Ask(this, "Rename layout", current, IsTaken) is not { } name)
            return;
        var saved = TryChangeLayouts(() => _layouts.Rename(name));
        ShowLayouts();
        if (saved)
            StatusText.Text = $"Renamed to \"{name}\".";
    }

    private void OnDeleteLayoutClick(object sender, RoutedEventArgs e)
    {
        var name = _layouts.Current.Name;
        if (!Confirm($"Delete the layout \"{name}\"?"))
            return;
        var saved = TryChangeLayouts(_layouts.DeleteCurrent);
        ShowLayouts();
        if (saved)
            StatusText.Text = $"Deleted \"{name}\". Now using \"{_layouts.Current.Name}\".";
    }

    private void ShowWorkspaces(IEnumerable<Workspace> workspaces, string? selectName)
    {
        _workspaces = workspaces.OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        WorkspaceList.ItemsSource = _workspaces;
        WorkspaceList.SelectedItem = _workspaces.FirstOrDefault(w => w.Name == selectName);
    }

    private bool TryStoreWorkspaces(List<Workspace> workspaces, string? selectName)
    {
        try
        {
            _workspaceStore.Save(workspaces);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Couldn't save the change to your workspaces: {e.Message}";
            return false;
        }
        ShowWorkspaces(workspaces, selectName);
        return true;
    }

    private void SaveWorkspace()
    {
        var name = WorkspaceNameBox.Text.Trim();
        if (name.Length == 0)
            return;

        var others = _workspaces.Where(w => !w.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (others.Count < _workspaces.Count && !Confirm($"Replace the saved workspace \"{name}\"?"))
            return;

        var workspace = WorkspaceService.Capture(name);
        if (TryStoreWorkspaces([.. others, workspace], name))
        {
            WorkspaceNameBox.Clear();
            StatusText.Text = $"Saved \"{name}\" with {CountWindows(workspace.Windows.Count)}.";
        }
    }

    private void RestoreSelectedWorkspace()
    {
        if (SelectedWorkspace is not { } workspace)
            return;
        RestoreWorkspace(workspace, out _);
        Activate(); // Restored windows come to the front; keep the result visible.
    }

    /// <summary>Restores a workspace and describes how it went.</summary>
    public RestoreResult RestoreWorkspace(Workspace workspace, out string status)
    {
        var result = WorkspaceService.Restore(workspace);

        status = $"Restored {CountWindows(result.Restored)} from \"{workspace.Name}\".";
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

    private void UpdateWorkspaceButtons()
    {
        RestoreWorkspaceButton.IsEnabled = DeleteWorkspaceButton.IsEnabled = SelectedWorkspace is not null;
        SaveWorkspaceButton.IsEnabled = !string.IsNullOrWhiteSpace(WorkspaceNameBox.Text);
    }

    private void OnWorkspaceSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateWorkspaceButtons();

    private void OnWorkspaceNameChanged(object sender, TextChangedEventArgs e) => UpdateWorkspaceButtons();

    private void OnWorkspaceNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            SaveWorkspace();
    }

    private void OnSaveWorkspaceClick(object sender, RoutedEventArgs e) => SaveWorkspace();

    private void OnRestoreWorkspaceClick(object sender, RoutedEventArgs e) => RestoreSelectedWorkspace();

    private void OnWorkspaceDoubleClick(object sender, MouseButtonEventArgs e) => RestoreSelectedWorkspace();

    private void OnDeleteWorkspaceClick(object sender, RoutedEventArgs e)
    {
        if (SelectedWorkspace is not { } workspace || !Confirm($"Delete the saved workspace \"{workspace.Name}\"?"))
            return;
        if (TryStoreWorkspaces(_workspaces.Where(w => w != workspace).ToList(), null))
            StatusText.Text = $"Deleted \"{workspace.Name}\".";
    }
}
