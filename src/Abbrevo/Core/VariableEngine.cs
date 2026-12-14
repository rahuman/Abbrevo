using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Abbrevo.Core;

/// <summary>
/// Expands {placeholders} in snippet text.
///   Dates:   {date} {time} {datetime} {date:FORMAT}  with maths: {date+3d} {date-1w:FORMAT} {date+1m} {time+2h} {date@mon} {date@eom}
///   Other:   {clipboard} {cursor} {enter} {tab} {{ (literal brace)
///   Launch:  {run:notepad.exe} {open:https://example.com} {run:program.exe|arguments}  (asks before opening)
///   Maths:   {calc:12*3+1} {calc:100/3|0.00} {random:1-100} {random:yes|no}
///   Actions: {key:Ctrl+S} {key:Down 3} {delay:500} {delay:2s}   Nested: {snippet:abbr} (inlined before expanding)
///   Forms:   {input:Label} {input:Label=default} {text:Label} {choice:Label=A/B/C} {check:Label=text if ticked} {pickdate:Label=FORMAT}
/// Form values come from <c>answers</c> (keyed by label). Unknown placeholders are left as typed.
/// </summary>
public static partial class VariableEngine
{
    public readonly record struct Result(string Text, int CursorLeft);

    [GeneratedRegex(@"^(date|time|datetime)((?:[+-]\d+(?:min|d|w|m|y|h))*)(?:@(mon|tue|wed|thu|fri|sat|sun|som|eom))?$", RegexOptions.IgnoreCase)]
    private static partial Regex DateToken();

    [GeneratedRegex(@"([+-])(\d+)(min|d|w|m|y|h)", RegexOptions.IgnoreCase)]
    private static partial Regex Offset();

    public static Result Expand(string template, Func<string> clipboard, DateTime now, CultureInfo? culture = null,
                                IReadOnlyDictionary<string, string>? answers = null, Func<string, string?>? lookup = null)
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
            string lname = name.ToLowerInvariant();

            string? value;
            var dm = DateToken().Match(name);
            if (dm.Success) value = DateValue(dm, arg, now, culture);
            else value = lname switch
            {
                "clipboard" => clip ??= SafeClipboard(clipboard),
                "enter" => "\n",
                "tab" => "\t",
                "cursor" => "",
                "input" or "text" or "choice" or "check" or "pickdate" => FormValue(lname, arg, answers),
                "key" => Keystrokes.KeyToken(arg),
                "calc" => CalcValue(arg, culture),
                "run" or "open" => Keystrokes.RunToken(arg),
                "random" => Calc.Random(arg, Rng),
                "delay" or "wait" => int.TryParse(arg.Trim().TrimEnd('s', 'm'), out int ms) ? Keystrokes.Delay(arg.Trim().EndsWith("ms") || !arg.Trim().EndsWith('s') ? ms : ms * 1000) : null,
                _ => lookup?.Invoke(token),
            };
            if (value == null) { sb.Append(c); continue; } // unknown: keep literal '{' and continue scanning
            if (lname == "cursor" && cursorAt < 0) cursorAt = sb.Length;
            sb.Append(value);
            i = close;
        }

        string text = Normalize(sb.ToString(), ref cursorAt);
        int left = cursorAt < 0 ? 0 : CountCaretSteps(text.AsSpan(cursorAt));
        return new Result(text, left);
    }

    /// <summary>Random source for {random:…}; replaceable in tests.</summary>
    public static Random Rng { get; set; } = Random.Shared;

    // {calc:12*3} or {calc:100/3|0.00}
    private static string? CalcValue(string arg, CultureInfo culture)
    {
        int bar = arg.LastIndexOf('|');
        string expr = bar >= 0 ? arg[..bar] : arg, fmt = bar >= 0 ? arg[(bar + 1)..] : "";
        if (!Calc.TryEvaluate(expr, out var v)) return null;
        try { return Calc.Format(v, fmt, culture); } catch (FormatException) { return Calc.Format(v, "", culture); }
    }

    private static string DateValue(Match m, string fmt, DateTime now, CultureInfo culture)
    {
        string kind = m.Groups[1].Value.ToLowerInvariant();
        var d = now;
        foreach (Match o in Offset().Matches(m.Groups[2].Value))
        {
            int n = int.Parse(o.Groups[2].Value, CultureInfo.InvariantCulture) * (o.Groups[1].Value == "-" ? -1 : 1);
            d = o.Groups[3].Value.ToLowerInvariant() switch
            {
                "min" => d.AddMinutes(n), "h" => d.AddHours(n), "d" => d.AddDays(n),
                "w" => d.AddDays(7 * n), "m" => d.AddMonths(n), "y" => d.AddYears(n), _ => d,
            };
        }
        if (m.Groups[3].Success) d = Anchor(d, m.Groups[3].Value.ToLowerInvariant());
        string def = kind switch { "time" => "t", "datetime" => "g", _ => "d" };
        return Format(d, fmt.Length > 0 ? fmt : def, culture);
    }

    /// <summary>@mon..@sun = the next such day (after today); @som / @eom = start / end of month.</summary>
    public static DateTime Anchor(DateTime d, string a)
    {
        if (a == "som") return new DateTime(d.Year, d.Month, 1, d.Hour, d.Minute, d.Second);
        if (a == "eom") return new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month), d.Hour, d.Minute, d.Second);
        var target = a switch
        {
            "mon" => DayOfWeek.Monday, "tue" => DayOfWeek.Tuesday, "wed" => DayOfWeek.Wednesday, "thu" => DayOfWeek.Thursday,
            "fri" => DayOfWeek.Friday, "sat" => DayOfWeek.Saturday, _ => DayOfWeek.Sunday,
        };
        int days = ((int)target - (int)d.DayOfWeek + 7) % 7;
        return d.AddDays(days == 0 ? 7 : days);
    }

    private static string FormValue(string kind, string arg, IReadOnlyDictionary<string, string>? answers)
    {
        var f = FormParser.Parse(kind, arg);
        if (answers != null && answers.TryGetValue(f.Label, out var v)) return v;
        return kind switch
        {
            "choice" => f.Options.FirstOrDefault() ?? "",
            "check" => "",
            _ => f.Default,
        };
    }

    /// <summary>Number of Left-arrow presses to move over this text (one per code point; newline = one).</summary>
    public static int CountCaretSteps(ReadOnlySpan<char> s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] is Keystrokes.KeyStart or Keystrokes.DelayStart or Keystrokes.RunStart)
            {
                int end = s[i..].IndexOf(Keystrokes.End);
                if (end > 0) { i += end; continue; } // key presses and pauses move nothing
            }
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

public enum FieldKind { Input, Text, Choice, Check, PickDate }

public sealed record FormField(FieldKind Kind, string Label, string Default, IReadOnlyList<string> Options);

/// <summary>Finds fill-in fields in a snippet so a form can ask for them before expanding.</summary>
public static class FormParser
{
    public static FormField Parse(string kind, string arg)
    {
        int eq = arg.IndexOf('=');
        string label = (eq >= 0 ? arg[..eq] : arg).Trim();
        string rest = eq >= 0 ? arg[(eq + 1)..] : "";
        if (label.Length == 0) label = kind;
        return kind switch
        {
            "choice" => new(FieldKind.Choice, label, "", rest.Split('/').Select(o => o.Trim()).Where(o => o.Length > 0).ToList()),
            "check" => new(FieldKind.Check, label, rest, Array.Empty<string>()),
            "pickdate" => new(FieldKind.PickDate, label, rest.Length > 0 ? rest : "d", Array.Empty<string>()),
            "text" => new(FieldKind.Text, label, rest, Array.Empty<string>()),
            _ => new(FieldKind.Input, label, rest, Array.Empty<string>()),
        };
    }

    /// <summary>Fields in order of first appearance; a label used twice is asked once.</summary>
    public static List<FormField> Extract(string template)
    {
        var list = new List<FormField>();
        for (int i = 0; i < template.Length; i++)
        {
            if (template[i] != '{') continue;
            if (i + 1 < template.Length && template[i + 1] == '{') { i++; continue; }
            int close = template.IndexOf('}', i + 1);
            if (close < 0) break;
            string token = template.Substring(i + 1, close - i - 1);
            int colon = token.IndexOf(':');
            string kind = (colon >= 0 ? token[..colon] : token).ToLowerInvariant();
            if (kind is "input" or "text" or "choice" or "check" or "pickdate")
            {
                var f = Parse(kind, colon >= 0 ? token[(colon + 1)..] : "");
                if (!list.Any(x => x.Label.Equals(f.Label, StringComparison.OrdinalIgnoreCase))) list.Add(f);
            }
            i = close;
        }
        return list;
    }
}

public static class CaseAdapter
{
    /// <summary>Mirror the typed case: BRB → upper-case text, Brb → capitalised first letter, brb → as written.</summary>
    public static string Apply(string text, string typed, string abbreviation, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (typed.Length == 0 || text.Length == 0 || typed == abbreviation) return text;
        int letters = typed.Count(char.IsLetter);
        if (letters >= 2 && typed.Where(char.IsLetter).All(char.IsUpper)) return text.ToUpper(culture);
        int first = typed.ToList().FindIndex(char.IsLetter);
        int firstA = abbreviation.ToList().FindIndex(char.IsLetter);
        if (first >= 0 && char.IsUpper(typed[first]) && (firstA < 0 || !char.IsUpper(abbreviation[firstA])))
        {
            int t = text.ToList().FindIndex(char.IsLetter);
            if (t >= 0) return text[..t] + char.ToUpper(text[t], culture) + text[(t + 1)..];
        }
        return text;
    }
}
