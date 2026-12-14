namespace Abbrevo.Core;

public sealed class Snippet
{
    public string Abbreviation { get; set; } = "";
    public string Text { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Expand as soon as the last character is typed, without waiting for an ending character.</summary>
    public bool Instant { get; set; }
    public bool CaseSensitive { get; set; } = true;
    public bool Enabled { get; set; } = true;

    public Snippet Clone() => (Snippet)MemberwiseClone();
}

public sealed class AppSettings
{
    /// <summary>Encrypt the snippet file with Windows DPAPI (current user only).</summary>
    public bool Encrypt { get; set; }
    /// <summary>Process names (without .exe) where expansion is disabled.</summary>
    public List<string> ExcludedApps { get; set; } = new() { "KeePass", "KeePassXC", "1Password", "Bitwarden" };
    /// <summary>Texts at least this long are pasted via the clipboard instead of typed. 0 = always type.</summary>
    public int ClipboardThreshold { get; set; } = 300;
    /// <summary>Pause between injected keys, in ms. Some apps (browsers, Electron, RDP) drop or reorder keys sent in one burst.</summary>
    public int KeyDelayMs { get; set; } = 4;
    // Clipboard manager
    public bool ClipboardEnabled { get; set; } = true;
    public int ClipboardMax { get; set; } = 50;
    /// <summary>Keep history after restart (always DPAPI-encrypted). Off by default: history lives in memory only.</summary>
    public bool ClipboardPersist { get; set; }
    /// <summary>Skip copies that look like passwords or keys.</summary>
    public bool ClipboardSkipSecrets { get; set; } = true;
    /// <summary>Hotkey that opens the clipboard picker, e.g. "Ctrl+Alt+V". Empty = none.</summary>
    public string ClipboardHotkey { get; set; } = "Ctrl+Alt+V";

    public BackupMode BackupMode { get; set; } = BackupMode.OnChange;
    /// <summary>Empty = Documents\Abbrevo Backups.</summary>
    public string BackupFolder { get; set; } = "";
    /// <summary>How many automatic backups to keep (oldest are deleted). 0 = keep all.</summary>
    public int BackupKeep { get; set; } = 30;
    public DateTime? LastBackupUtc { get; set; }
    /// <summary>Characters that end an abbreviation and trigger expansion.</summary>
    public string EndChars { get; set; } = " \t\r.,;:!?)]}'\"";
}

public enum BackupMode { Off, OnChange, Daily, Weekly }

public sealed class SnippetLibrary
{
    public int Version { get; set; } = 1;
    public AppSettings Settings { get; set; } = new();
    public List<Snippet> Snippets { get; set; } = new();

    public static SnippetLibrary CreateDefault() => new()
    {
        Snippets =
        {
            new() { Abbreviation = "ddate", Text = "{date:yyyy-MM-dd}", Description = "Today's date (ISO)" },
            new() { Abbreviation = "ttime", Text = "{time:HH:mm}", Description = "Current time" },
            new() { Abbreviation = "brb", Text = "be right back", Description = "Example" },
            new() { Abbreviation = ";sig", Text = "Best regards,{enter}{cursor}", Description = "Signature (instant)", Instant = true },
            new() { Abbreviation = "qq", Text = "\"{clipboard}\"", Description = "Quote clipboard" },
        }
    };
}
