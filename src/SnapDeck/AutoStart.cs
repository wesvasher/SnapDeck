using Microsoft.Win32;

namespace SnapDeck;

/// <summary>Starts SnapDeck in the tray when this user signs in to Windows.</summary>
public sealed class AutoStart(string keyPath, string programPath)
{
    public const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SnapDeck";

    private readonly string _command = $"\"{programPath}\" {App.BackgroundArgument}";

    /// <summary>False if the entry is for a copy of SnapDeck somewhere else, so turning it on again fixes it.</summary>
    public bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);
            return key?.GetValue(ValueName) is string command
                && command.Equals(_command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath);
        if (on)
            key.SetValue(ValueName, _command);
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
