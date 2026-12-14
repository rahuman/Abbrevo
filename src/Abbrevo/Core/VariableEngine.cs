using System.Globalization;
using System.Text;

namespace Abbrevo.Core;

/// <summary>
/// Expands {placeholders} in snippet text.
/// {date} {time} {datetime} {date:FORMAT} {time:FORMAT} {clipboard} {cursor} {enter} {tab} {{ (literal brace).
/// Unknown placeholders are left as typed.
/// </summary>
public static class VariableEngine
{
    public readonly record struct Result(string Text, int CursorLeft);

    public static Result Expand(string template, Func<string> clipboard, DateTime now, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var sb = new StringBuilder(template.Length + 16);
        int cursorAt = -1;
        string? clip = null;

        for (int i = 0; i < template.Length; i++)
        {
            char c = template[i];
            if (c == '{' && i + 1 < template.Length && template[i + 1] == '{') { sb.Append('{'); i++; continue; }
            if (c != '{') { sb.Append(c); continue; }

            int close = template.IndexOf('}', i + 1);
            if (close < 0) { sb.Append(c); continue; }
            string token = template.Substring(i + 1, close - i - 1);
            string name = token, arg = "";
            int colon = token.IndexOf(':');
            if (colon >= 0) { name = token[..colon]; arg = token[(colon + 1)..]; }

            string? value = name.ToLowerInvariant() switch
            {
                "date" => Format(now, arg.Length > 0 ? arg : "d", culture),
                "time" => Format(now, arg.Length > 0 ? arg : "t", culture),
                "datetime" => Format(now, arg.Length > 0 ? arg : "g", culture),
                "clipboard" => clip ??= SafeClipboard(clipboard),
                "enter" => "\n",
                "tab" => "\t",
                "cursor" => "",
                _ => null,
            };
            if (value == null) { sb.Append(c); continue; } // unknown: keep literal '{' and continue scanning
            if (name.Equals("cursor", StringComparison.OrdinalIgnoreCase) && cursorAt < 0) cursorAt = sb.Length;
            sb.Append(value);
            i = close;
        }

        string text = Normalize(sb.ToString(), ref cursorAt);
        int left = cursorAt < 0 ? 0 : CountCaretSteps(text.AsSpan(cursorAt));
        return new Result(text, left);
    }

    /// <summary>Number of Left-arrow presses to move over this text (one per code point; newline = one).</summary>
    public static int CountCaretSteps(ReadOnlySpan<char> s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) i++;
            n++;
        }
        return n;
    }

    private static string Format(DateTime now, string fmt, CultureInfo culture)
    {
        try { return now.ToString(fmt, culture); }
        catch (FormatException) { return "{" + fmt + "}"; }
    }

    private static string SafeClipboard(Func<string> f)
    {
        try { return f() ?? ""; } catch { return ""; }
    }

    // Convert CRLF / CR to LF so each line break is one Enter key; keep the cursor index valid.
    private static string Normalize(string s, ref int cursorAt)
    {
        if (s.IndexOf('\r') < 0) return s;
        var sb = new StringBuilder(s.Length);
        int newCursor = cursorAt;
        for (int i = 0; i < s.Length; i++)
        {
            if (i == cursorAt) newCursor = sb.Length;
            if (s[i] == '\r')
            {
                sb.Append('\n');
                if (i + 1 < s.Length && s[i + 1] == '\n') { i++; if (i == cursorAt) newCursor = sb.Length; }
            }
            else sb.Append(s[i]);
        }
        if (cursorAt == s.Length) newCursor = sb.Length;
        cursorAt = newCursor;
        return sb.ToString();
    }
}
