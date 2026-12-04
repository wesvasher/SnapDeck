using System.Drawing;
using System.Windows.Forms;

namespace SnapDeck;

/// <summary>SnapDeck's icon by the clock, and its menu. WPF has no tray icon, so this uses the Windows Forms one.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _layouts = new("Restore &layout");
    private readonly ToolStripMenuItem _designs = new("&Zone design");
    private readonly ToolStripMenuItem _autoStart = new("&Start with Windows");
    private readonly Func<IEnumerable<Layout>> _getLayouts;
    private readonly Func<IEnumerable<ZoneDesign>> _getDesigns;
    private readonly Func<bool> _isAutoStartOn;

    /// <param name="getDesigns">The designs that can be chosen, or none if they can't be changed.</param>
    public TrayIcon(Func<IEnumerable<Layout>> getLayouts, Func<IEnumerable<ZoneDesign>> getDesigns, Func<bool> isAutoStartOn)
    {
        _getLayouts = getLayouts;
        _getDesigns = getDesigns;
        _isAutoStartOn = isAutoStartOn;

        var open = new ToolStripMenuItem("&Open SnapDeck", null, (_, _) => OpenRequested?.Invoke());
        open.Font = new Font(open.Font, FontStyle.Bold); // Marks what clicking the icon does.
        _autoStart.Enabled = AutoStart.IsSupported;
        _autoStart.Click +=(_, _) => AutoStartChangeRequested?.Invoke(!_autoStart.Checked);

        _menu.Items.AddRange([
            open,
            _layouts,
            _designs,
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
    public event Action<string>? DesignRequested;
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

        Fill(_layouts, _getLayouts(), l => l.Name, l => RestoreRequested?.Invoke(l), _ => false);
        Fill(_designs, _getDesigns(), d => d.Name, d => DesignRequested?.Invoke(d.Name), d => d.IsCurrent);
    }

    private static void Fill<T>(ToolStripMenuItem menu, IEnumerable<T> items, Func<T, string> getName, Action<T> choose,
        Func<T, bool> isChecked)
    {
        while (menu.DropDownItems.Count > 0)
            menu.DropDownItems[0].Dispose(); // Disposing an item also removes it.
        foreach (var item in items)
        {
            // A single & would be read as a keyboard shortcut marker.
            menu.DropDownItems.Add(new ToolStripMenuItem(getName(item).Replace("&", "&&"), null, (_, _) => choose(item))
            {
                Checked = isChecked(item),
            });
        }
        menu.Enabled = menu.DropDownItems.Count > 0;
    }
}
