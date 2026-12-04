using Microsoft.Win32;

namespace SnapDeck;

/// <summary>
/// Starts SnapDeck in the tray when this user signs in to Windows. It is on unless they turn it off.
/// The choice is stored apart from Windows' own startup list, so "never chosen" and "turned off" differ.
/// </summary>
public sealed class AutoStart(string settingsKeyPath, string runKeyPath, string programPath)
{
    public const string SettingsKey = @"Software\SnapDeck";
    public const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string SettingName = "StartWithWindows";
    private const string RunName = "SnapDeck";

    private readonly string _command = $"\"{programPath}\" {App.BackgroundArgument}";

    /// <summary>
    /// False for development builds, which would otherwise replace the installed copy in the startup list.
    /// </summary>
    public static bool IsSupported { get; } =
#if DEBUG
        false;
#else
        true;
#endif

    public bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(settingsKeyPath);
            return key?.GetValue(SettingName) is not 0;
        }
    }

    public void Set(bool on)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(settingsKeyPath))
            key.SetValue(SettingName, on ? 1 : 0, RegistryValueKind.DWord);
        Apply();
    }

    /// <summary>Makes Windows' startup list match the setting and point to this copy of SnapDeck.</summary>
    public void Apply()
    {
        using var key = Registry.CurrentUser.CreateSubKey(runKeyPath);
        if (!IsOn)
            key.DeleteValue(RunName, throwOnMissingValue: false);
        else if (key.GetValue(RunName) as string != _command)
            key.SetValue(RunName, _command);
    }
}
