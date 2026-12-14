using Microsoft.Win32;

namespace Abbrevo.Win;

/// <summary>Per-user autostart (HKCU Run key). No admin rights needed.</summary>
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = AppInfo.Name;

    public static bool IsEnabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(Name) is string s && s.Contains(Environment.ProcessPath ?? "\0", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>An administrator set Abbrevo to start for every user (installer option); users can't turn that off.</summary>
    public static bool IsMachineWide
    {
        get
        {
            try { using var k = Registry.LocalMachine.OpenSubKey(RunKey); return k?.GetValue(Name) != null; }
            catch { return false; }
        }
    }

    public static void Set(bool enabled)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        foreach (var legacy in AppInfo.LegacyNames) k.DeleteValue(legacy, throwOnMissingValue: false);
        if (enabled) k.SetValue(Name, $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue(Name, throwOnMissingValue: false);
    }
}
