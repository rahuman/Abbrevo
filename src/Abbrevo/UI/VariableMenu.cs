namespace Abbrevo.UI;

/// <summary>"Insert variable" dropdown: inserts a placeholder at the caret of a TextBox.</summary>
internal static class VariableMenu
{
    public static readonly (string Label, string Token)[] Items =
    {
        ("Date (system format)", "{date}"),
        ("Date  2026-12-31", "{date:yyyy-MM-dd}"),
        ("Date  31/12/2026", "{date:dd/MM/yyyy}"),
        ("Date  31 December 2026", "{date:d MMMM yyyy}"),
        ("Weekday  Thursday", "{date:dddd}"),
        ("Time (system format)", "{time}"),
        ("Time  14:30", "{time:HH:mm}"),
        ("Time  2:30 PM", "{time:h:mm tt}"),
        ("Date and time", "{datetime}"),
        ("-", ""),
        ("Clipboard text", "{clipboard}"),
        ("Cursor position after expanding", "{cursor}"),
        ("Enter key / new line", "{enter}"),
        ("Tab key", "{tab}"),
        ("Literal {", "{{"),
    };

    public static ContextMenuStrip Create(TextBox target)
    {
        var menu = new ContextMenuStrip();
        foreach (var (label, token) in Items)
        {
            if (label == "-") { menu.Items.Add(new ToolStripSeparator()); continue; }
            var t = token;
            menu.Items.Add($"{label}    {token}", null, (_, _) =>
            {
                target.SelectedText = t;
                target.Focus();
            });
        }
        return menu;
    }
}
