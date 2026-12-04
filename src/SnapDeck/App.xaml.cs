using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Interop;

namespace SnapDeck;

/// <summary>Keeps one copy of SnapDeck running in the tray, whether or not its window is open.</summary>
public partial class App : Application
{
    /// <summary>Starts SnapDeck without opening its window.</summary>
    public const string BackgroundArgument = "--background";

    private readonly AutoStart _autoStart = new(AutoStart.SettingsKey, AutoStart.WindowsRunKey, Environment.ProcessPath!);
    private Mutex? _runningMarker;
    private EventWaitHandle? _openSignal;
    private RegisteredWaitHandle? _openSignalWait;
    private EventWaitHandle? _exitSignal;
    private RegisteredWaitHandle? _exitSignalWait;
    private TrayIcon? _tray;
    private MainWindow? _window;
    private WorkspaceHud? _hud;
    private bool _explainedTray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var inBackground = e.Args.Contains(BackgroundArgument);

        _openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SnapDeck.Open");
        _runningMarker = new Mutex(false, @"Local\SnapDeck.Running", out var isFirstCopy);
        if (!isFirstCopy)
        {
            if (!inBackground)
            {
                // Only the app the user just started may take focus, so pass that on.
                NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
                _openSignal.Set();
            }
            Shutdown();
            return;
        }

        _window = new MainWindow();
        _window.HiddenToTray += ExplainTray;
        _window.HudRequested += ToggleHud;
        _window.AutoStartChangeRequested += SetAutoStart;
        _window.ShowAutoStart(_autoStart.IsOn);

        _tray = new TrayIcon(() => _window.Workspaces, () => _window.CanChangeLayouts ? _window.Layouts : [], () => _autoStart.IsOn);
        _tray.OpenRequested += OpenWindow;
        _tray.RestoreRequested += workspace => Restore(workspace);
        _tray.LayoutRequested += _window.SelectLayout;
        _tray.AutoStartChangeRequested += SetAutoStart;
        _tray.ExitRequested += Quit;

        // On the first run this turns it on, and after that it keeps the startup list up to date.
        if (AutoStart.IsSupported)
            ChangeAutoStart(_autoStart.Apply);

        // The install script uses this. Being stopped by force would leave a dead icon in the tray.
        _exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SnapDeck.Exit");
        _exitSignalWait = ThreadPool.RegisterWaitForSingleObject(
            _exitSignal, (_, _) => Dispatcher.BeginInvoke(Quit), null, Timeout.Infinite, executeOnlyOnce: true);

        // The shortcut and drag zones start with the window's handle, which doesn't need it to be visible.
        new WindowInteropHelper(_window).EnsureHandle();
        if (!inBackground)
            OpenWindow();

        _openSignalWait = ThreadPool.RegisterWaitForSingleObject(
            _openSignal, (_, _) => Dispatcher.BeginInvoke(OpenWindow), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Windows is signing out or shutting down, and WPF is about to close everything.</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (_window is not null)
            _window.IsExiting = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _openSignalWait?.Unregister(null);
        _exitSignalWait?.Unregister(null);
        _tray?.Dispose();
        _openSignal?.Dispose();
        _exitSignal?.Dispose();
        _runningMarker?.Dispose();
        base.OnExit(e);
    }

    private void Quit()
    {
        if (_window is not null)
            _window.IsExiting = true;
        Shutdown();
    }

    private void OpenWindow()
    {
        if (_window is null)
            return;
        if (!_window.IsVisible)
            _window.ShowLayoutsTab();
        _window.Show();
        WindowService.Focus(new WindowInteropHelper(_window).Handle);
    }

    private void ExplainTray()
    {
        if (_explainedTray)
            return;
        _explainedTray = true;
        _tray?.Notify($"SnapDeck is still running, so drag zones and {WorkspaceHotkey.Label} keep working. To quit, right-click its icon here.");
    }

    /// <summary>Shows the workspaces on the monitor the mouse is on, or puts them away if they are already showing.</summary>
    private void ToggleHud()
    {
        if (_window is null)
            return;
        if (_hud is not null)
        {
            _hud.Finish();
            return;
        }

        _hud = new WorkspaceHud(_window.Workspaces);
        _hud.Closed += (_, _) => _hud = null;
        _hud.Chosen += workspace =>
        {
            var front = Restore(workspace);
            if (front != 0)
                WindowService.Focus(front);
        };
        _hud.OpenRequested += () =>
        {
            OpenWindow();
            _window.ShowWorkspacesTab();
        };

        NativeMethods.GetCursorPos(out var cursor);
        _hud.ShowOnMonitor(NativeMethods.MonitorFromPoint(cursor, NativeMethods.MONITOR_DEFAULTTONEAREST));
    }

    /// <summary>Restores a workspace, reports any problem, and returns the window left in front.</summary>
    private nint Restore(Workspace workspace)
    {
        if (_window is null)
            return 0;
        var result = _window.RestoreWorkspace(workspace, out var status);
        if (!result.IsComplete && !_window.IsActive)
            _tray?.Notify(status);
        return result.Front;
    }

    private void SetAutoStart(bool on)
    {
        ChangeAutoStart(() => _autoStart.Set(on));
        _window?.ShowAutoStart(_autoStart.IsOn);
    }

    private void ChangeAutoStart(Action change)
    {
        try
        {
            change();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            _tray?.Notify($"Couldn't change whether SnapDeck starts with Windows: {e.Message}");
        }
    }
}
