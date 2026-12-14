using Abbrevo.Core;

namespace Abbrevo.UI;

/// <summary>Turn whole folders on or off and choose which apps their snippets work in.</summary>
internal sealed class FoldersDialog : Form
{
    public List<FolderOptions> Result { get; private set; } = new();

    private readonly List<(string Name, ToggleSwitch On, ComboBox Mode, InputBox Apps)> _rows = new();

    public FoldersDialog(IReadOnlyList<string> names, IReadOnlyList<FolderOptions> current)
    {
        Text = "Folders";
        Icon = AppIcon.Create(false, 32);
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(LogicalToDeviceUnits(760), LogicalToDeviceUnits(520));
        MinimizeBox = MaximizeBox = false;
        Theme.ApplyWindow(this);

        var byName = current.GroupBy(f => Scope.Norm(f.Name), StringComparer.OrdinalIgnoreCase)
                            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(12) };
        var list = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Card };
        list.Controls.Add(Theme.Heading("Folders"));
        list.Controls.Add(Theme.Note("Turn a folder off to pause all its snippets. Folder app rules apply to snippets set to \"Same as folder\". " +
                                     "Sub-folders (Work/Email) follow their parent too.", 660));
        if (names.Count == 0)
            list.Controls.Add(Theme.Note("No folders yet. Type a folder name on a snippet to create one.", 660));

        foreach (var name in names)
        {
            var f = byName.GetValueOrDefault(name) ?? new FolderOptions { Name = name };
            var on = new ToggleSwitch(name) { Checked = f.Enabled, Width = LogicalToDeviceUnits(200) };
            var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Font = Theme.Body, Width = 170, Margin = new Padding(8, 4, 8, 0) };
            mode.Items.AddRange(new object[] { "All apps", "Only in these apps", "All apps except" });
            mode.SelectedIndex = f.AppsMode switch { AppsMode.Only => 1, AppsMode.Except => 2, _ => 0 };
            var apps = new InputBox(placeholder: "e.g. outlook, teams") { Width = LogicalToDeviceUnits(240), Text = f.Apps, Visible = mode.SelectedIndex > 0 };
            mode.SelectedIndexChanged += (_, _) => apps.Visible = mode.SelectedIndex > 0;
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, 6, 0, 0) };
            row.Controls.AddRange(new Control[] { on, mode, apps });
            list.Controls.Add(row);
            _rows.Add((name, on, mode, apps));
        }

        var ok = new PillButton("Save", ButtonKind.Primary);
        var cancel = new PillButton("Cancel");
        ok.Click += (_, _) => { Collect(current); DialogResult = DialogResult.OK; };
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        card.Controls.Add(list);
        card.Controls.Add(buttons);
        Padding = new Padding(12);
        Controls.Add(card);
        AcceptButton = null;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
    }

    private void Collect(IReadOnlyList<FolderOptions> current)
    {
        var shown = _rows.Select(r => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // keep settings for folders that currently have no snippets, so they come back if reused
        Result = current.Where(f => !shown.Contains(Scope.Norm(f.Name))).ToList();
        foreach (var r in _rows)
        {
            var mode = r.Mode.SelectedIndex switch { 1 => AppsMode.Only, 2 => AppsMode.Except, _ => AppsMode.All };
            if (r.On.Checked && mode == AppsMode.All) continue; // default: nothing to store
            Result.Add(new FolderOptions { Name = r.Name, Enabled = r.On.Checked, AppsMode = mode, Apps = r.Apps.Text.Trim() });
        }
    }
}
