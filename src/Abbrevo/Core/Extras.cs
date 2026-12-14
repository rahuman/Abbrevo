using System.Text;
using System.Text.RegularExpressions;

namespace Abbrevo.Core;

/// <summary>
/// Keys and pauses inside expanded text. The variable engine writes them as private-use markers;
/// the sender turns them into key presses and waits.
/// </summary>
public static class Keystrokes
{
    public const char KeyStart = '\uF8F0', DelayStart = '\uF8F2', RunStart = '\uF8F3', End = '\uF8F1';

    public enum PartKind { Text, Key, Delay, Run }
    public readonly record struct Part(PartKind Kind, string Value, int Repeat = 1);

    public static string Key(string spec) => KeyStart + spec + End;
    public static string Delay(int ms) => DelayStart + Math.Clamp(ms, 0, 10000).ToString(System.Globalization.CultureInfo.InvariantCulture) + End;

    public static bool HasActions(string s) => s.IndexOfAny(new[] { KeyStart, DelayStart, RunStart }) >= 0;

    /// <summary>{run:target} / {open:target}: open a program, file, folder or web address (asks first).</summary>
    public static string? RunToken(string arg) => arg.Trim().Length == 0 ? null : RunStart + arg.Trim() + End;

    public static IEnumerable<string> RunTargets(string s) => Split(s).Where(p => p.Kind == PartKind.Run).Select(p => p.Value);

    /// <summary>{key:Ctrl+S}, {key:Down 3} (pressed 3 times). Returns the marker, or null if invalid.</summary>
    public static string? KeyToken(string arg)
    {
        arg = arg.Trim();
        int repeat = 1;
        int sp = arg.LastIndexOf(' ');
        if (sp > 0 && int.TryParse(arg[(sp + 1)..], out var r)) { repeat = Math.Clamp(r, 1, 100); arg = arg[..sp].Trim(); }
        var spec = Shortcuts.Normalize(arg);
        if (spec.Length == 0) return null;
        return KeyStart + spec + (repeat > 1 ? " " + repeat : "") + End;
    }

    public static List<Part> Split(string s)
    {
        var parts = new List<Part>();
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c is KeyStart or DelayStart or RunStart)
            {
                int end = s.IndexOf(End, i + 1);
                if (end < 0) { sb.Append(c); continue; }
                if (sb.Length > 0) { parts.Add(new(PartKind.Text, sb.ToString())); sb.Clear(); }
                var body = s.Substring(i + 1, end - i - 1);
                if (c == DelayStart) parts.Add(new(PartKind.Delay, body));
                else if (c == RunStart) parts.Add(new(PartKind.Run, body));
                else
                {
                    int repeat = 1, sp = body.LastIndexOf(' ');
                    if (sp > 0 && int.TryParse(body[(sp + 1)..], out var r)) { repeat = r; body = body[..sp]; }
                    parts.Add(new(PartKind.Key, body, repeat));
                }
                i = end;
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) parts.Add(new(PartKind.Text, sb.ToString()));
        return parts;
    }

    /// <summary>Plain text without key/pause markers (for previews and pasting).</summary>
    public static string Strip(string s) => string.Concat(Split(s).Where(p => p.Kind == PartKind.Text).Select(p => p.Value));
}

/// <summary>Replaces {snippet:abbr} with that snippet's text, recursively (loops and deep nesting are cut off).</summary>
public static class SnippetInliner
{
    public const int MaxDepth = 5;

    public static string Inline(string template, Func<string, string?> find, int depth = 0, HashSet<string>? seen = null)
    {
        if (template.IndexOf("{snippet:", StringComparison.OrdinalIgnoreCase) < 0) return template;
        seen ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder(template.Length);
        int i = 0;
        while (i < template.Length)
        {
            int at = template.IndexOf("{snippet:", i, StringComparison.OrdinalIgnoreCase);
            if (at < 0 || (at > 0 && template[at - 1] == '{' && (at < 2 || template[at - 2] != '{'))) // "{{snippet:" is literal
            {
                if (at < 0) { sb.Append(template, i, template.Length - i); break; }
                sb.Append(template, i, at + 1 - i); i = at + 1; continue;
            }
            int close = template.IndexOf('}', at);
            if (close < 0) { sb.Append(template, i, template.Length - i); break; }
            sb.Append(template, i, at - i);
            var abbr = template.Substring(at + 9, close - at - 9).Trim();
            var text = depth < MaxDepth && !seen.Contains(abbr) ? find(abbr) : null;
            if (text == null) sb.Append(template, at, close - at + 1); // unknown or loop: leave as typed
            else
            {
                seen.Add(abbr);
                sb.Append(Inline(text, find, depth + 1, seen));
                seen.Remove(abbr);
            }
            i = close + 1;
        }
        return sb.ToString();
    }
}

/// <summary>Usage and tidy-up helpers for the snippet list.</summary>
public static class SnippetStats
{
    /// <summary>Snippets that share an abbreviation or have identical text with another snippet.</summary>
    public static HashSet<Snippet> Duplicates(IEnumerable<Snippet> snippets)
    {
        var list = snippets.ToList();
        var result = new HashSet<Snippet>(ReferenceEqualityComparer.Instance);
        foreach (var g in list.GroupBy(s => s.Abbreviation, StringComparer.Ordinal).Where(g => g.Count() > 1)) result.UnionWith(g);
        foreach (var g in list.Where(s => s.Text.Trim().Length > 0).GroupBy(s => s.Text.Trim(), StringComparer.Ordinal).Where(g => g.Count() > 1)) result.UnionWith(g);
        return result;
    }

    /// <summary>Not used in the last <paramref name="days"/> days (and older than that).</summary>
    public static bool IsUnused(Snippet s, DateTime nowUtc, int days = 90) =>
        (s.LastUsedUtc ?? DateTime.MinValue) < nowUtc.AddDays(-days) && s.CreatedUtc < nowUtc.AddDays(-days);

    public static string UsageText(Snippet s, DateTime nowUtc) => s.Uses switch
    {
        0 => "never used",
        1 => "used once",
        _ => $"used {s.Uses}×",
    };
}

/// <summary>What a copied text looks like, for clipboard tags and search ("link", "email", "path", "number").</summary>
public static partial class ClipKind
{
    [GeneratedRegex(@"^(https?://|www\.)\S+$", RegexOptions.IgnoreCase)] private static partial Regex Url();
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$")] private static partial Regex Email();
    [GeneratedRegex(@"^([A-Za-z]:\\|\\\\)[^\r\n]*$")] private static partial Regex WinPath();
    [GeneratedRegex(@"^[+-]?[\d.,' ]*\d$")] private static partial Regex Number();

    public static string Of(string text)
    {
        var t = text.Trim();
        if (t.Length == 0 || t.Length > 2048 || t.Contains('\n')) return "";
        if (Url().IsMatch(t)) return "link";
        if (Email().IsMatch(t)) return "email";
        if (WinPath().IsMatch(t)) return "path";
        if (t.Any(char.IsDigit) && Number().IsMatch(t)) return "number";
        return "";
    }
}

/// <summary>
/// Opt-in: notices sentences typed again and again. Kept in memory only, never written to disk.
/// </summary>
public sealed class PhraseTracker
{
    public const int MinLength = 20, MaxLength = 200, MinWords = 4, Threshold = 3, MaxTracked = 300;
    private readonly StringBuilder _buf = new();
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _order = new();
    private readonly HashSet<string> _suggested = new(StringComparer.Ordinal);

    /// <summary>Phrases we must not suggest (already snippets, dismissed).</summary>
    public Func<string, bool> IsKnown { get; set; } = _ => false;

    /// <summary>Feed one typed character. Returns a phrase to suggest, or null.</summary>
    public string? Feed(char c)
    {
        if (c == '\b') { if (_buf.Length > 0) _buf.Length--; return null; }
        bool end = c is '\r' or '\n' or '.' or '!' or '?';
        if (!end)
        {
            if (char.IsControl(c)) { Reset(); return null; }
            _buf.Append(c);
            if (_buf.Length > MaxLength) Reset();
            return null;
        }
        if (c != '\r' && c != '\n') _buf.Append(c);
        var phrase = _buf.ToString().Trim();
        _buf.Clear();
        return Count(phrase);
    }

    public void Reset() => _buf.Clear();

    public void Forget() { _buf.Clear(); _counts.Clear(); _order.Clear(); }

    private string? Count(string phrase)
    {
        if (phrase.Length < MinLength || phrase.Length > MaxLength) return null;
        if (phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < MinWords) return null;
        if (ClipboardHistory.LooksSecret(phrase) || _suggested.Contains(phrase) || IsKnown(phrase)) return null;
        _counts.TryGetValue(phrase, out int n);
        if (n == 0)
        {
            _order.AddLast(phrase);
            if (_order.Count > MaxTracked) { _counts.Remove(_order.First!.Value); _order.RemoveFirst(); }
        }
        _counts[phrase] = ++n;
        if (n < Threshold) return null;
        _suggested.Add(phrase);
        return phrase;
    }
}
