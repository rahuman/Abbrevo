using Abbrevo.Core;

namespace Abbrevo.UI;

/// <summary>What the windows need from the running app (implemented by TrayContext).</summary>
internal interface IAppHost
{
    SnippetLibrary Library { get; }
    ClipboardHistory Clips { get; }
    /// <summary>Saves snippets/settings, applies them, and runs an on-change backup if enabled.</summary>
    void Save();
    /// <summary>Re-applies clipboard settings (hotkey, cap, persistence). Returns a status message for the hotkey.</summary>
    string ApplyClipboardSettings();
    /// <summary>Re-registers one global shortcut (see Shortcuts). Returns a status message.</summary>
    string ApplyHotkey(string id);
    string? BackupNow();
    void Restore(string path);
}
