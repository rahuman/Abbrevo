namespace Abbrevo.UI;

/// <summary>List on the left, preview on the right, one restore action (and an optional destructive one → Abort).</summary>
internal sealed class RestoreDialog : Form
{
    private readonly RichList _list = new() { Dock = DockStyle.Fill };
    public object? Chosen => _list.SelectedItem;

    public RestoreDialog(string title, System.Collections.IEnumerable items, Func<object, string> primary, Func<object, string> secondary,
                         Func<object, string> preview, string restoreLabel, string? deleteLabel)
    {
        Text = title;
        Icon = AppIcon.Create(false, 32);
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(LogicalToDeviceUnits(820), LogicalToDeviceUnits(500));
        MinimizeBox = MaximizeBox = false;
        Theme.ApplyWindow(this);
        Padding = new Padding(12);

        _list.Primary = primary;
        _list.Secondary = secondary;
        foreach (var i in items) _list.Items.Add(i);
        var text = new TextBox { Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, Font = Theme.Mono, BackColor = Theme.Card, ScrollBars = ScrollBars.Vertical };
        _list.SelectedIndexChanged += (_, _) => text.Text = _list.SelectedItem is { } o ? preview(o).ReplaceLineEndings("\r\n") : "";

        var left = new Card { Dock = DockStyle.Fill, Padding = new Padding(10), Margin = new Padding(0, 0, 6, 0) };
        left.Controls.Add(_list);
        var right = new Card { Dock = DockStyle.Fill, Padding = new Padding(14), Margin = new Padding(6, 0, 0, 0) };
        right.Controls.Add(text);

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = Color.Transparent };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(left, 0, 0);
        grid.Controls.Add(right, 1, 0);

        var restore = new PillButton(restoreLabel, ButtonKind.Primary);
        var close = new PillButton("Close");
        restore.Click += (_, _) => { if (Chosen != null) DialogResult = DialogResult.OK; };
        close.Click += (_, _) => DialogResult = DialogResult.Cancel;
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(restore);
        buttons.Controls.Add(close);
        if (deleteLabel != null)
        {
            var del = new PillButton(deleteLabel, ButtonKind.Danger);
            del.Click += (_, _) => DialogResult = DialogResult.Abort;
            buttons.Controls.Add(del);
        }
        grid.Controls.Add(buttons, 0, 1);
        grid.SetColumnSpan(buttons, 2);
        Controls.Add(grid);
        _list.DoubleClick += (_, _) => { if (Chosen != null) DialogResult = DialogResult.OK; };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
        Load += (_, _) => { if (_list.Items.Count > 0) _list.SelectedIndex = 0; };
    }
}
