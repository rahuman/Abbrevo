using System.Text;
using System.Text.Json;

namespace Abbrevo.Core;

public sealed class ClipEntry
{
    public string Text { get; set; } = "";
    public DateTime CopiedUtc { get; set; }
    public string App { get; set; } = "";
    public bool Pinned { get; set; }
}

/// <summary>
/// Text clipboard history: newest first, de-duplicated, capped (pinned items never age out).
/// Pure logic; the Windows clipboard listener feeds it. Not thread-safe: use from the UI thread.
/// </summary>
public sealed class ClipboardHistory
{
    public const int MaxTextLength = 100_000;
    private readonly List<ClipEntry> _items = new();
    public int Max { get; set; } = 50;
    public event Action? Changed;

    public IReadOnlyList<ClipEntry> Items => _items;

    public bool Add(string text, string app, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextLength) return false;
        int i = _items.FindIndex(e => e.Text == text);
        bool pinned = false;
        if (i >= 0) { pinned = _items[i].Pinned; _items.RemoveAt(i); }
        _items.Insert(0, new ClipEntry { Text = text, App = app, CopiedUtc = nowUtc, Pinned = pinned });
        Trim();
        Changed?.Invoke();
        return true;
    }

    public void Remove(ClipEntry e) { if (_items.Remove(e)) Changed?.Invoke(); }

    public void TogglePin(ClipEntry e) { e.Pinned = !e.Pinned; Trim(); Changed?.Invoke(); }

    public void Clear(bool keepPinned)
    {
        _items.RemoveAll(e => !keepPinned || !e.Pinned);
        Changed?.Invoke();
    }

    /// <summary>Text search. "link:", "email:", "path:" or "number:" (optionally followed by text) filters by kind.</summary>
    public IEnumerable<ClipEntry> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return _items;
        var q = query.Trim();
        int colon = q.IndexOf(':');
        if (colon > 0 && q[..colon].ToLowerInvariant() is "link" or "email" or "path" or "number" && !q.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var kind = q[..colon].ToLowerInvariant();
            var rest = q[(colon + 1)..].Trim();
            return _items.Where(e => ClipKind.Of(e.Text) == kind && (rest.Length == 0 || e.Text.Contains(rest, StringComparison.OrdinalIgnoreCase)));
        }
        return _items.Where(e => e.Text.Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    private void Trim()
    {
        int unpinned = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Pinned) continue;
            if (++unpinned > Math.Max(1, Max)) { _items.RemoveAt(i); i--; }
        }
    }

    /// <summary>
    /// Heuristic for secrets: a single token, 8–128 chars, mixing upper, lower, digit and symbol
    /// (typical generated passwords/API keys), or common key prefixes.
    /// </summary>
    public static bool LooksSecret(string text)
    {
        var t = text.Trim();
        if (t.Length < 8 || t.Length > 256 || t.Any(char.IsWhiteSpace)) return false;
        string[] prefixes = { "sk-", "ghp_", "gho_", "github_pat_", "xox", "AKIA", "eyJ", "-----BEGIN" };
        if (prefixes.Any(p => t.StartsWith(p, StringComparison.Ordinal))) return true;
        if (t.Length > 128 || t.Contains("://") || t.Contains('@')) return false;
        return t.Any(char.IsUpper) && t.Any(char.IsLower) && t.Any(char.IsDigit) && t.Any(c => !char.IsLetterOrDigit(c));
    }

    public byte[] Serialize() => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(_items));

    public void Load(byte[] data)
    {
        var list = JsonSerializer.Deserialize<List<ClipEntry>>(Encoding.UTF8.GetString(data)) ?? new();
        _items.Clear();
        _items.AddRange(list.Where(e => !string.IsNullOrEmpty(e.Text)));
        Trim();
        Changed?.Invoke();
    }
}
