namespace Abbrevo.Core;

/// <summary>One configurable shortcut. Global ones work in every app (need a modifier); the rest work in Abbrevo's windows.</summary>
public sealed record ShortcutDef(string Id, string Label, string Default, bool Global, string Where);

/// <summary>
/// Every keyboard shortcut in the app, with defaults. Specs look like "Ctrl+Alt+V" (WinForms key names after the
/// modifiers). Empty = turned off. "quickPaste" holds only modifiers; the keys 1–9 are added to it.
/// </summary>
public static class Shortcuts
{
    public const string Clipboard = "clipboard", Menu = "menu", Pause = "pause", Manager = "manager",
        PlainPaste = "plainPaste", Save = "save", New = "new", Find = "find", Toggle = "toggle", Delete = "delete",
        QuickPaste = "quickPaste", CompleteWord = "completeWord", Pin = "pin", ClipRemove = "clipRemove";

    public static readonly ShortcutDef[] All =
    {
        new(Clipboard, "Open clipboard picker", "Ctrl+Alt+V", true, "Anywhere"),
        new(Menu, "Search and insert a snippet", "Ctrl+Alt+Space", true, "Anywhere"),
        new(Pause, "Pause or resume Abbrevo", "", true, "Anywhere"),
        new(Manager, "Open the Abbrevo window", "", true, "Anywhere"),
        new(PlainPaste, "Paste as plain text", "Ctrl+Alt+Shift+V", true, "Anywhere"),
        new(CompleteWord, "Accept word completion", "Tab", false, "While typing"),
        new(Save, "Save snippet", "Ctrl+S", false, "Snippets"),
        new(New, "New snippet", "Ctrl+N", false, "Snippets"),
        new(Find, "Search", "Ctrl+F", false, "Abbrevo window"),
        new(Toggle, "Turn selected snippet on or off", "Space", false, "Snippet list"),
        new(Delete, "Delete selected snippet", "Delete", false, "Snippet list"),
        new(QuickPaste, "Quick paste item 1–9 (modifier)", "Ctrl", false, "Clipboard picker"),
        new(Pin, "Pin or unpin clipboard item", "Ctrl+P", false, "Clipboard picker"),
        new(ClipRemove, "Remove clipboard item", "Ctrl+Delete", false, "Clipboard picker"),
    };

    public static ShortcutDef Def(string id) => All.First(d => d.Id == id);

    public static string Get(AppSettings s, string id) => id switch
    {
        Clipboard => s.ClipboardHotkey,
        Menu => s.MenuHotkey,
        _ => s.Shortcuts.TryGetValue(id, out var v) ? v : Def(id).Default,
    };

    public static void Set(AppSettings s, string id, string spec)
    {
        spec = Normalize(spec);
        switch (id)
        {
            case Clipboard: s.ClipboardHotkey = spec; break;
            case Menu: s.MenuHotkey = spec; break;
            default:
                if (spec == Def(id).Default) s.Shortcuts.Remove(id); else s.Shortcuts[id] = spec;
                break;
        }
    }

    public static void ResetAll(AppSettings s)
    {
        foreach (var d in All) Set(s, d.Id, d.Default);
    }

    private static readonly string[] ModOrder = { "Ctrl", "Alt", "Shift", "Win" };

    /// <summary>Canonical form: modifiers in a fixed order, then the key. "alt + ctrl+v" → "Ctrl+Alt+V".</summary>
    public static string Normalize(string spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) return "";
        var mods = new List<string>();
        string key = "";
        foreach (var raw in spec.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var p = raw.ToLowerInvariant() == "control" ? "Ctrl" : raw;
            var m = ModOrder.FirstOrDefault(x => x.Equals(p, StringComparison.OrdinalIgnoreCase));
            if (m != null) { if (!mods.Contains(m)) mods.Add(m); }
            else key = p.Length == 1 ? p.ToUpperInvariant() : char.ToUpperInvariant(p[0]) + p[1..];
        }
        var parts = ModOrder.Where(mods.Contains).ToList();
        if (key.Length > 0) parts.Add(key);
        return string.Join("+", parts);
    }

    public static bool HasModifier(string spec) =>
        spec.Split('+').Any(p => ModOrder.Contains(p, StringComparer.OrdinalIgnoreCase));

    /// <summary>Friendly text: "D1" → "1", "Oemcomma" → ",", empty → "None".</summary>
    public static string Display(string spec, string id = "")
    {
        if (string.IsNullOrEmpty(spec)) return "None";
        if (id == QuickPaste) return spec + "+1–9";
        return string.Join("+", spec.Split('+').Select(p => p switch
        {
            { Length: 2 } when p[0] == 'D' && char.IsDigit(p[1]) => p[1..],
            "Oemcomma" => ",", "OemPeriod" => ".", "OemMinus" => "-", "Oemplus" => "=", "OemQuestion" => "/",
            "Oem1" or "OemSemicolon" => ";", "Oem7" or "OemQuotes" => "'", "Oem5" or "OemPipe" => "\\",
            "OemOpenBrackets" => "[", "Oem6" or "OemCloseBrackets" => "]", "Oemtilde" or "Oem3" => "`",
            "Next" => "PageDown", "Prior" => "PageUp", "Return" => "Enter", "Back" => "Backspace",
            _ => p,
        }));
    }

    /// <summary>Pairs of shortcuts that clash: globals clash with everything; others only within the same window.</summary>
    public static List<(ShortcutDef A, ShortcutDef B)> Conflicts(AppSettings s)
    {
        static string Window(ShortcutDef d) => d.Where switch { "Snippets" or "Snippet list" or "Abbrevo window" => "manager", var w => w };
        var result = new List<(ShortcutDef, ShortcutDef)>();
        for (int i = 0; i < All.Length; i++)
        for (int j = i + 1; j < All.Length; j++)
        {
            var a = All[i]; var b = All[j];
            if (a.Id == QuickPaste || b.Id == QuickPaste) continue; // modifier-only, checked separately
            var x = Get(s, a.Id); var y = Get(s, b.Id);
            if (x.Length == 0 || !x.Equals(y, StringComparison.OrdinalIgnoreCase)) continue;
            if (a.Global || b.Global || Window(a) == Window(b)) result.Add((a, b));
        }
        return result;
    }
}
