using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace SnapDeck;

/// <summary>Shows every layout over the current app, so one can be picked with a key or a click.</summary>
public partial class LayoutHud : Window
{
    private const double PreviewWidth = 240;
    private const double CardWidth = PreviewWidth + 36; // With its padding, border and margin.
    private const double ScrollBarRoom = 20;
    private const int MaximumColumns = 4;
    private const int NumberKeys = 9;

    private readonly IReadOnlyList<Layout> _layouts;
    private bool _isDone;

    public LayoutHud(IReadOnlyList<Layout> layouts)
    {
        InitializeComponent();
        _layouts = layouts;

        if (layouts.Count == 0)
        {
            EmptyPanel.Visibility = Visibility.Visible;
            Cards.Visibility = Visibility.Collapsed;
            HintText.Text = "Esc closes this.";
        }

        Cards.MaxWidth = Math.Min(layouts.Count, MaximumColumns) * CardWidth + ScrollBarRoom;
        for (var i = 0; i < layouts.Count; i++)
            Cards.Items.Add(CreateCard(layouts[i], i));
        Cards.SelectedIndex = layouts.Count > 0 ? 0 : -1;

        Deactivated += (_, _) => Finish();
    }

    /// <summary>Raised while the HUD is still open, because only the active app may hand focus to another.</summary>
    public event Action<Layout>? Chosen;

    public event Action? OpenRequested;

    public void ShowOnMonitor(nint monitor)
    {
        MonitorCover.Show(this, monitor, NativeMethods.WS_EX_TOOLWINDOW);
        WindowService.Focus(new WindowInteropHelper(this).Handle);

        UpdateLayout(); // Creates the cards, so the first one can take the keyboard.
        if (_layouts.Count == 0)
            OpenButton.Focus();
        else
            ((ListBoxItem)Cards.Items[0]!).Focus();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _isDone = true; // Closing also deactivates the window, which mustn't close it again.
        base.OnClosing(e);
    }

    public void Finish()
    {
        if (!_isDone)
            Close();
    }

    private static ListBoxItem CreateCard(Layout layout, int index)
    {
        var title = new TextBlock
        {
            Text = index < NumberKeys ? $"{index + 1}   {layout.Name}" : layout.Name,
            Margin = new Thickness(0, 8, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = PreviewWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var card = new ListBoxItem
        {
            Content = new StackPanel { Children = { LayoutPreview.Create(layout, PreviewWidth), title } },
        };
        AutomationProperties.SetName(card, layout.Name);
        return card;
    }

    private void Choose(int index)
    {
        if (_isDone || index < 0 || index >= _layouts.Count)
            return;
        _isDone = true; // Restoring moves focus away, which would otherwise close this part way through.
        Chosen?.Invoke(_layouts[index]);
        Close();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Alt may still be down from the shortcut, which makes Windows report the key differently.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
            Finish();
        else if (key is >= Key.D1 and <= Key.D9)
            Choose(key - Key.D1);
        else if (key is >= Key.NumPad1 and <= Key.NumPad9)
            Choose(key - Key.NumPad1);
        else if (key == Key.Enter && _layouts.Count > 0)
            Choose(Cards.SelectedIndex);
        else
            return;
        e.Handled = true;
    }

    private void OnCardClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Choose(Cards.Items.IndexOf(sender));
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        _isDone = true;
        OpenRequested?.Invoke();
        Close();
    }

    private void OnPanelClick(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void OnBackgroundClick(object sender, MouseButtonEventArgs e) => Finish();
}
