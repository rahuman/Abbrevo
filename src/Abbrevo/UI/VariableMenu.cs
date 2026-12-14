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
        ("Date in 3 days", "{date+3d}"),
        ("Date in 2 weeks", "{date+2w:d MMMM yyyy}"),
        ("Date next month", "{date+1m}"),
        ("Yesterday", "{date-1d}"),
        ("Next Monday", "{date@mon}"),
        ("Last day of this month", "{date@eom}"),
        ("Time in 1 hour", "{time+1h:HH:mm}"),
        ("-", ""),
        ("Ask: one line", "{input:Name}"),
        ("Ask: one line with default", "{input:Name=Default}"),
        ("Ask: several lines", "{text:Message}"),
        ("Ask: pick from a list", "{choice:Option=Yes/No/Maybe}"),
        ("Ask: tick box", "{check:Include note=Text when ticked}"),
        ("Ask: pick a date", "{pickdate:Due=d MMMM yyyy}"),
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
