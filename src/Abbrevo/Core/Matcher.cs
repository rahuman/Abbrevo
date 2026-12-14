using System.Text;

namespace Abbrevo.Core;

/// <param name="Candidates">Snippets whose abbreviation matched (several when they share one). Never empty.</param>
/// <param name="Backspaces">Characters already on screen that make up the abbreviation.</param>
/// <param name="EndChar">The ending character the user typed (suppressed), or null for instant snippets.</param>
/// <param name="Typed">The abbreviation exactly as typed (for case matching).</param>
public readonly record struct MatchResult(Snippet[] Candidates, int Backspaces, char? EndChar, string Typed)
{
    public Snippet Snippet => Candidates[0];
}

/// <summary>
/// Tracks recently typed characters and finds abbreviations. Pure logic, no Win32: unit-testable.
/// Thread-safe: the keyboard hook thread feeds it, the UI thread may reset it.
/// </summary>
public sealed class Matcher
{
    private const int MaxBuffer = 64;
    private readonly object _gate = new();
    private readonly StringBuilder _buf = new(MaxBuffer + 8);
    private Snippet[] _ending = Array.Empty<Snippet>();
    private Snippet[] _instant = Array.Empty<Snippet>();
    private string _endChars = new AppSettings().EndChars;

    /// <summary>Current app (set by the hook when the foreground window changes).</summary>
    public string Process { get; set; } = "";
    public string Title { get; set; } = "";

    /// <summary>Snippets should already be resolved (enabled, folder rules applied): see Scope.Resolve.</summary>
    public void Configure(IEnumerable<Snippet> snippets, string endChars)
    {
        var active = snippets.Where(s => s.Enabled && s.Abbreviation.Length > 0)
                             .OrderByDescending(s => s.Abbreviation.Length) // longest match wins
                             .Select(s => s.Clone()).ToArray();
        lock (_gate)
        {
            _ending = active.Where(s => !s.Instant).ToArray();
            _instant = active.Where(s => s.Instant).ToArray();
            _endChars = endChars;
            _buf.Clear();
        }
    }

    public void Reset() { lock (_gate) _buf.Clear(); }

    public void Backspace()
    {
        lock (_gate) if (_buf.Length > 0) _buf.Length--;
    }

    /// <summary>Feed one typed character. Returns a match when the caller should suppress this key and expand.</summary>
    public MatchResult? Feed(char c)
    {
        lock (_gate)
        {
            if (_endChars.IndexOf(c) >= 0)
            {
                var hit = FindSuffix(_ending, out string typed);
                if (hit.Length > 0)
                {
                    _buf.Clear();
                    return new MatchResult(hit, typed.Length, c, typed);
                }
                Append(c);
                return null;
            }

            Append(c);
            var inst = FindSuffix(_instant, out string t2);
            if (inst.Length > 0)
            {
                _buf.Clear();
                // The last character of the abbreviation is the key being suppressed.
                return new MatchResult(inst, t2.Length - 1, null, t2);
            }
            return null;
        }
    }

    private void Append(char c)
    {
        _buf.Append(c);
        if (_buf.Length > MaxBuffer) _buf.Remove(0, _buf.Length - MaxBuffer);
    }

    private static bool CaseInsensitive(Snippet s) => !s.CaseSensitive || s.AdaptCase;

    /// <summary>All in-scope snippets sharing the longest abbreviation that ends the buffer.</summary>
    private Snippet[] FindSuffix(Snippet[] candidates, out string typed)
    {
        typed = "";
        var text = _buf.ToString();
        List<Snippet>? found = null;
        int foundLen = 0;
        foreach (var s in candidates) // sorted longest first
        {
            var a = s.Abbreviation;
            if (found != null && a.Length < foundLen) break;
            if (text.Length < a.Length) continue;
            var cmp = CaseInsensitive(s) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!text.EndsWith(a, cmp)) continue;
            // Word boundary: "brb" must not fire inside "xbrb". Abbreviations starting with a symbol (";sig") skip this.
            int start = text.Length - a.Length;
            if (!s.InsideWords && start > 0 && char.IsLetterOrDigit(a[0]) && char.IsLetterOrDigit(text[start - 1])) continue;
            if (!Abbrevo.Core.Scope.Allows(s.AppsMode, s.Apps, Process, Title)) continue;
            found ??= new List<Snippet>();
            found.Add(s);
            foundLen = a.Length;
            typed = text[start..];
        }
        return found?.ToArray() ?? Array.Empty<Snippet>();
    }
}
