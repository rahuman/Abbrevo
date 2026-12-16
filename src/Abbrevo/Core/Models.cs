using System.Text.Json.Serialization;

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

    /// <summary>Stable id (usage stats, history). Assigned on load if missing.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Folder path, e.g. "Work/Email". Empty = top level.</summary>
    public string Folder { get; set; } = "";
    /// <summary>Where the snippet works. Inherit = use the folder's rule.</summary>
    public AppsMode AppsMode { get; set; } = AppsMode.Inherit;
    /// <summary>Comma-separated process names or window-title words.</summary>
    public string Apps { get; set; } = "";

    // Trigger options
    /// <summary>Re-insert the space/Enter/punctuation that triggered the expansion.</summary>
    public bool KeepEndChar { get; set; } = true;
    /// <summary>Expand even when the abbreviation is inside a word.</summary>
    public bool InsideWords { get; set; }
    /// <summary>Leave the typed abbreviation and insert after it.</summary>
    public bool KeepAbbreviation { get; set; }
    /// <summary>Insert the text exactly as written: no {variables}.</summary>
    public bool Raw { get; set; }
    /// <summary>Ask before expanding.</summary>
    public bool Confirm { get; set; }
    /// <summary>Match any case and mirror it: brb → be right back, Brb → Be right back, BRB → BE RIGHT BACK.</summary>
    public bool AdaptCase { get; set; }

    /// <summary>Global hotkey that inserts this snippet, e.g. "Ctrl+Alt+1". Empty = none.</summary>
    public string Hotkey { get; set; } = "";
    /// <summary>Formatted version (RTF). Empty = plain text snippet. Text holds the plain-text equivalent.</summary>
    public string Rtf { get; set; } = "";
    public int Uses { get; set; }
    public DateTime? LastUsedUtc { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Earlier versions, newest first (capped).</summary>
    public List<SnippetVersion> History { get; set; } = new();
    /// <summary>Comes from the shared team library: read-only, never saved to the personal file.</summary>
    [JsonIgnore] public bool Shared { get; set; }

    public bool IsRich => Rtf.Length > 0;

    public Snippet Clone() => (Snippet)MemberwiseClone();
}

public sealed class SnippetVersion
{
    public DateTime SavedUtc { get; set; }
    public string Abbreviation { get; set; } = "";
    public string Text { get; set; } = "";
    public string Rtf { get; set; } = "";
}

public sealed class DeletedSnippet
{
    public DateTime DeletedUtc { get; set; }
    public Snippet Snippet { get; set; } = new();
}

public enum AppsMode { Inherit, All, Only, Except }

public sealed class FolderOptions
{
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public AppsMode AppsMode { get; set; } = AppsMode.All;
    public string Apps { get; set; } = "";
}

public sealed class AppSettings
{
    /// <summary>Old setting (Windows-account encryption on/off); read for upgrades, see Encryption.</summary>
    public bool Encrypt { get; set; }
    /// <summary>How the snippet file (and saved clipboard history) is protected.</summary>
    public Encryption Encryption { get; set; }
    /// <summary>Process names (without .exe) where expansion is disabled.</summary>
    public List<string> ExcludedApps { get; set; } = new() { "KeePass", "KeePassXC", "1Password", "Bitwarden" };
    /// <summary>Texts at least this long are pasted via the clipboard instead of typed. 0 = always type.</summary>
    public int ClipboardThreshold { get; set; } = 300;
    /// <summary>Pause between injected keys, in ms. Some apps (browsers, Electron, RDP) drop or reorder keys sent in one burst.</summary>
    public int KeyDelayMs { get; set; } = 4;
    public const int MaxKeyDelayMs = 200;
    /// <summary>Typing delay in ms, kept within 0..MaxKeyDelayMs.</summary>
    public int KeyDelay => Math.Clamp(KeyDelayMs, 0, MaxKeyDelayMs);
    public static readonly int[] KeyDelayPresets = { 0, 2, 4, 8, 15, 30, 60, 100 };
    // Clipboard manager
    public bool ClipboardEnabled { get; set; } = true;
    public int ClipboardMax { get; set; } = 50;
    /// <summary>Keep history after restart (always DPAPI-encrypted). Off by default: history lives in memory only.</summary>
    public bool ClipboardPersist { get; set; }
    /// <summary>Skip copies that look like passwords or keys.</summary>
    public bool ClipboardSkipSecrets { get; set; } = true;
    /// <summary>Hotkey that opens the clipboard picker, e.g. "Ctrl+Alt+V". Empty = none.</summary>
    public string ClipboardHotkey { get; set; } = "Ctrl+Alt+V";
    /// <summary>Hotkey that opens the searchable snippet menu. Empty = none.</summary>
    public string MenuHotkey { get; set; } = "Ctrl+Alt+Space";
    /// <summary>Changed shortcuts by id (see Shortcuts.All); missing = default, "" = off.</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = new();
    /// <summary>Launches the user allowed without asking again: "snippetId\ntarget".</summary>
    public List<string> TrustedLaunches { get; set; } = new();
    /// <summary>Fix common typos (built-in list). Off by default.</summary>
    public bool Autocorrect { get; set; }
    /// <summary>Offer to finish long words you've typed before (learned in memory only). Off by default.</summary>
    public bool WordComplete { get; set; }
    /// <summary>Check GitHub for a newer version once a week (only the version number is fetched). Off by default.</summary>
    public bool AutoUpdate { get; set; }
    public DateTime? LastUpdateCheckUtc { get; set; }
    /// <summary>A version the user chose to skip, e.g. "0.8.0".</summary>
    public string SkippedVersion { get; set; } = "";
    /// <summary>Notice phrases typed again and again and offer to make them snippets. Off by default; memory only.</summary>
    public bool SuggestSnippets { get; set; }
    /// <summary>Read-only team library (.json or .csv), e.g. on a network share. Empty = none.</summary>
    public string SharedLibraryPath { get; set; } = "";
    /// <summary>Per-folder on/off and app rules.</summary>
    public List<FolderOptions> Folders { get; set; } = new();

    public BackupMode BackupMode { get; set; } = BackupMode.OnChange;
    /// <summary>Empty = Documents\Abbrevo Backups.</summary>
    public string BackupFolder { get; set; } = "";
    /// <summary>How many automatic backups to keep (oldest are deleted). 0 = keep all.</summary>
    public int BackupKeep { get; set; } = 30;
    public DateTime? LastBackupUtc { get; set; }
    /// <summary>Characters that end an abbreviation and trigger expansion.</summary>
    public string EndChars { get; set; } = " \t\r.,;:!?)]}'\"";
}

public enum Encryption { None, WindowsAccount, MasterPassword }

public enum BackupMode { Off, OnChange, Daily, Weekly }

public sealed class SnippetLibrary
{
    public int Version { get; set; } = 1;
    public AppSettings Settings { get; set; } = new();
    public List<Snippet> Snippets { get; set; } = new();
    /// <summary>Recycle bin: deleted snippets, kept for TrashDays.</summary>
    public List<DeletedSnippet> Trash { get; set; } = new();
    public const int TrashDays = 30, HistoryMax = 10;

    public void MoveToTrash(Snippet s, DateTime nowUtc)
    {
        if (!Snippets.Remove(s)) return;
        Trash.Insert(0, new DeletedSnippet { DeletedUtc = nowUtc, Snippet = s });
    }

    public void RestoreFromTrash(DeletedSnippet d)
    {
        if (!Trash.Remove(d)) return;
        Snippets.Add(d.Snippet);
    }

    public void PurgeTrash(DateTime nowUtc) => Trash.RemoveAll(d => nowUtc - d.DeletedUtc > TimeSpan.FromDays(TrashDays));

    /// <summary>Call before changing a snippet: keeps the old version when the content changes.</summary>
    public static void RecordVersion(Snippet s, string newAbbr, string newText, string newRtf, DateTime nowUtc)
    {
        if (s.Abbreviation == newAbbr && s.Text == newText && s.Rtf == newRtf) return;
        if (s.Text.Length == 0 && s.Abbreviation.Length == 0) return; // brand new
        s.History.Insert(0, new SnippetVersion { SavedUtc = nowUtc, Abbreviation = s.Abbreviation, Text = s.Text, Rtf = s.Rtf });
        if (s.History.Count > HistoryMax) s.History.RemoveRange(HistoryMax, s.History.Count - HistoryMax);
    }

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
