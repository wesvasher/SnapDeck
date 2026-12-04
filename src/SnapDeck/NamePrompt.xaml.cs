using System.Windows;
using System.Windows.Controls;

namespace SnapDeck;

/// <summary>Asks for a name that isn't already used.</summary>
public partial class NamePrompt : Window
{
    private readonly Func<string, bool> _isTaken;

    private NamePrompt(string title, string name, Func<string, bool> isTaken)
    {
        _isTaken = isTaken;
        InitializeComponent();
        Title = title;
        NameBox.Text = name;
        NameBox.SelectAll();
        CheckName();
    }

    /// <summary>Returns the name, or null if the user cancelled.</summary>
    public static string? Ask(Window owner, string title, string name, Func<string, bool> isTaken)
    {
        var prompt = new NamePrompt(title, name, isTaken) { Owner = owner };
        return prompt.ShowDialog() == true ? prompt.NameBox.Text.Trim() : null;
    }

    private void CheckName()
    {
        var name = NameBox.Text.Trim();
        var taken = name.Length > 0 && _isTaken(name);
        ProblemText.Text = taken ? "That name is already used." : "";
        OkButton.IsEnabled = name.Length > 0 && !taken;
    }

    private void OnNameChanged(object sender, TextChangedEventArgs e) => CheckName();

    private void OnOkClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
