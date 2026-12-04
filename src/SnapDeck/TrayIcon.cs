using System.Drawing;
using System.Windows.Forms;

namespace SnapDeck;

/// <summary>SnapDeck's icon by the clock, and its menu. WPF has no tray icon, so this uses the Windows Forms one.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _layouts = new("Restore &layout");
    private readonly ToolStripMenuItem _autoStart = new("&Start with Windows");
    private readonly Func<IEnumerable<Layout>> _getLayouts;
    private readonly Func<bool> _isAutoStartOn;

    public TrayIcon(Func<IEnumerable<Layout>> getLayouts, Func<bool> isAutoStartOn)
    {
        _getLayouts = getLayouts;
        _isAutoStartOn = isAutoStartOn;

        var open = new ToolStripMenuItem("&Open SnapDeck", null, (_, _) => OpenRequested?.Invoke());
        open.Font = new Font(open.Font, FontStyle.Bold); // Marks what clicking the icon does.
        _autoStart.Enabled = AutoStart.IsSupported;
        _autoStart.Click +=(_, _) => AutoStartChangeRequested?.Invoke(!_autoStart.Checked);

        _menu.Items.AddRange([
            open,
            _layouts,
            new ToolStripSeparator(),
            _autoStart,
            new ToolStripSeparator(),
            new ToolStripMenuItem("E&xit", null, (_, _) => ExitRequested?.Invoke()),
        ]);
        _menu.Opening += (_, _) => UpdateMenu();
        UpdateMenu();

        using var image = System.Windows.Application.GetResourceStream(new Uri("SnapDeck.ico", UriKind.Relative)).Stream;
        _icon = new NotifyIcon
        {
            Icon = new Icon(image, SystemInformation.SmallIconSize),
            Text = "SnapDeck",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                OpenRequested?.Invoke();
        };
        _icon.BalloonTipClicked += (_, _) => OpenRequested?.Invoke();
    }

    public event Action? OpenRequested;
    public event Action<Layout>? RestoreRequested;
    public event Action<bool>? AutoStartChangeRequested;
    public event Action? ExitRequested;

    public void Notify(string message) => _icon.ShowBalloonTip(5000, "SnapDeck", message, ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false; // Otherwise the icon lingers until the mouse passes over it.
        _icon.Icon?.Dispose();
        _icon.Dispose();
        _menu.Dispose();
    }

    private void UpdateMenu()
    {
        _autoStart.Checked = _isAutoStartOn();

        while (_layouts.DropDownItems.Count > 0)
            _layouts.DropDownItems[0].Dispose(); // Disposing an item also removes it.
        foreach (var layout in _getLayouts())
        {
            // A single & would be read as a keyboard shortcut marker.
            _layouts.DropDownItems.Add(layout.Name.Replace("&", "&&"), null, (_, _) => RestoreRequested?.Invoke(layout));
        }
        _layouts.Enabled = _layouts.DropDownItems.Count > 0;
    }
}
