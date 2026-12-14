using System.Text;

namespace Abbrevo.Core;

/// <param name="Backspaces">Characters already on screen that must be deleted.</param>
/// <param name="EndChar">The ending character the user typed (suppressed; re-insert after the text), or null for instant snippets.</param>
public readonly record struct MatchResult(Snippet Snippet, int Backspaces, char? EndChar);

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
                var s = FindSuffix(_ending);
                if (s != null)
                {
                    _buf.Clear();
                    return new MatchResult(s, s.Abbreviation.Length, c);
                }
                Append(c);
                return null;
            }

            Append(c);
            var i = FindSuffix(_instant);
            if (i != null)
            {
                _buf.Clear();
                // The last character of the abbreviation is the key being suppressed.
                return new MatchResult(i, i.Abbreviation.Length - 1, null);
            }
            return null;
        }
    }

    private void Append(char c)
    {
        _buf.Append(c);
        if (_buf.Length > MaxBuffer) _buf.Remove(0, _buf.Length - MaxBuffer);
    }

    private Snippet? FindSuffix(Snippet[] candidates)
    {
        var text = _buf.ToString();
        foreach (var s in candidates)
        {
            var a = s.Abbreviation;
            if (text.Length < a.Length) continue;
            var cmp = s.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            if (!text.EndsWith(a, cmp)) continue;
            // Word boundary: "brb" must not fire inside "xbrb". Abbreviations starting with a symbol (";sig") skip this.
            int start = text.Length - a.Length;
            if (start > 0 && char.IsLetterOrDigit(a[0]) && char.IsLetterOrDigit(text[start - 1])) continue;
            return s;
        }
        return null;
    }
}
