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
    Encryption Encryption { get; }
    /// <summary>Checks GitHub for a newer version (and offers it). Returns a status line.</summary>
    System.Threading.Tasks.Task<string> CheckForUpdatesAsync(bool manual);
    /// <summary>Switch how snippets are protected (asks for passwords as needed). False = cancelled.</summary>
    bool SetEncryption(Encryption mode, IWin32Window owner);
    bool ChangePassword(IWin32Window owner);
    /// <summary>Read-only team snippets (shared library file).</summary>
    IReadOnlyList<Snippet> Shared { get; }
    string SharedStatus { get; }
    /// <summary>Reloads the team library now; returns a status line.</summary>
    string ReloadShared();
    /// <summary>Problems registering per-snippet hotkeys (clashes, taken by other apps).</summary>
    IReadOnlyList<string> SnippetHotkeyProblems { get; }
    void Restore(string path);
}
