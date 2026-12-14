using Abbrevo.Core;
using Abbrevo.Win;

namespace Abbrevo.UI;

/// <summary>Snippet manager: list + editor + settings. Built in code (no designer files).</summary>
internal sealed class ManagerForm : Form
{
    private readonly SnippetLibrary _lib;
    private readonly Action _save;
    private readonly Func<string?> _backupNow;
    private readonly Action<string> _restore;

    private readonly TextBox _search = new() { PlaceholderText = "Search…", Dock = DockStyle.Top };
    private readonly ListView _list = new() { View = View.Details, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill, MultiSelect = false };
    private readonly TextBox _abbr = new() { Width = 220 };
    private readonly TextBox _desc = new() { Width = 360 };
    private readonly CheckBox _instant = new() { Text = "Instant (no ending key needed)", AutoSize = true };
    private readonly CheckBox _case = new() { Text = "Case sensitive", AutoSize = true, Checked = true };
    private readonly CheckBox _enabled = new() { Text = "Enabled", AutoSize = true, Checked = true };
    private readonly TextBox _text = new() { Multiline = true, AcceptsReturn = true, AcceptsTab = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill, Font = new Font("Consolas", 10), WordWrap = false };
    private Snippet? _current;

    public ManagerForm(SnippetLibrary lib, Action save, Func<string?> backupNow, Action<string> restore)
    {
        _lib = lib; _save = save; _backupNow = backupNow; _restore = restore;
        Text = "Abbrevo – Snippets";
        Icon = AppIcon.Create(false, 32);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(820, 520);
        Size = new Size(980, 620);
        KeyPreview = true;

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var snippetsTab = new TabPage("Snippets");
        var settingsTab = new TabPage("Settings");
        tabs.TabPages.Add(snippetsTab);
        tabs.TabPages.Add(settingsTab);
        Controls.Add(tabs);

        // Left: search + list
        _list.Columns.Add("Abbreviation", 140);
        _list.Columns.Add("Description", 200);
        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(_list);
        left.Controls.Add(_search);
        var leftButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false };
        var add = new Button { Text = "&New", AutoSize = true };
        var del = new Button { Text = "&Delete", AutoSize = true };
        leftButtons.Controls.AddRange(new Control[] { add, del });
        left.Controls.Add(leftButtons);

        // Right: editor
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(6) };
        fields.Controls.Add(new Label { Text = "Abbreviation", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        fields.Controls.Add(_abbr, 1, 0);
        fields.Controls.Add(new Label { Text = "Description", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        fields.Controls.Add(_desc, 1, 1);
        var flags = new FlowLayoutPanel { AutoSize = true };
        flags.Controls.AddRange(new Control[] { _instant, _case, _enabled });
        fields.Controls.Add(flags, 1, 2);

        var insertVar = new Button { Text = "Insert variable ▾", AutoSize = true };
        insertVar.Click += (_, _) => VariableMenu.Create(_text).Show(insertVar, new Point(0, insertVar.Height));
        var wizard = new Button { Text = "&Wizard…", AutoSize = true };
        wizard.Click += (_, _) => RunWizard();
        var saveBtn = new Button { Text = "&Save snippet", AutoSize = true };
        var hint = new Label { Text = "Ctrl+S saves", AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Left, Margin = new Padding(8, 8, 3, 3) };
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4 };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(insertVar, 0, 0);
        bottom.Controls.Add(wizard, 1, 0);
        bottom.Controls.Add(hint, 2, 0);
        bottom.Controls.Add(saveBtn, 3, 0);

        // Rows: fields (auto) / text (fills) / buttons (auto). A table layout cannot overlap like stacked docks can.
        fields.Dock = DockStyle.Fill;
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.Controls.Add(fields, 0, 0);
        right.Controls.Add(_text, 0, 1);
        right.Controls.Add(bottom, 0, 2);

        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, Panel1MinSize = 220 };
        _split = split;
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        snippetsTab.Controls.Add(split);

        BuildSettings(settingsTab);

        _search.TextChanged += (_, _) => RefreshList();
        _list.SelectedIndexChanged += (_, _) => { if (_list.SelectedItems.Count == 1) Edit((Snippet)_list.SelectedItems[0].Tag!); };
        add.Click += (_, _) => { _list.SelectedItems.Clear(); Edit(null); _abbr.Focus(); };
        del.Click += (_, _) => DeleteCurrent();
        saveBtn.Click += (_, _) => SaveCurrent();
        KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.S) { SaveCurrent(); e.SuppressKeyPress = true; } };

        WindowSettings.Restore(this, out int? splitter);
        Load += (_, _) =>
        {
            split.SplitterDistance = splitter ?? LogicalToDeviceUnits(330);
            RefreshList();
            if (_list.Items.Count > 0) _list.Items[0].Selected = true; else Edit(null);
        };
        FormClosing += (_, _) => WindowSettings.Save(this, _split.SplitterDistance);
    }

    private readonly SplitContainer _split;

    private void RunWizard()
    {
        using var w = new SnippetWizard(_lib.Snippets.Select(x => x.Abbreviation));
        if (w.ShowDialog(this) != DialogResult.OK || w.Result == null) return;
        _lib.Snippets.Add(w.Result);
        _save();
        _current = w.Result;
        _search.Text = "";
        RefreshList();
        Edit(w.Result);
    }

    private void BuildSettings(TabPage page)
    {
        var s = _lib.Settings;
        var encrypt = new CheckBox { Text = "Encrypt snippet file (Windows DPAPI, this user only)", AutoSize = true, Checked = s.Encrypt };
        var startup = new CheckBox { Text = "Start with Windows", AutoSize = true, Checked = Startup.IsEnabled };
        var excluded = new TextBox { Width = 520, Text = string.Join(", ", s.ExcludedApps) };
        var threshold = new NumericUpDown { Minimum = 0, Maximum = 100000, Value = s.ClipboardThreshold, Width = 100 };
        var keyDelay = new NumericUpDown { Minimum = 0, Maximum = 100, Value = Math.Clamp(s.KeyDelayMs, 0, 100), Width = 100 };
        var apply = new Button { Text = "Apply", AutoSize = true };

        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12), AutoScroll = true };
        t.Controls.Add(encrypt);
        t.Controls.Add(startup);
        t.Controls.Add(new Label { Text = "Disable expansion in these apps (process names, comma-separated):", AutoSize = true, Margin = new Padding(3, 12, 3, 3) });
        t.Controls.Add(excluded);
        t.Controls.Add(new Label { Text = "Paste via clipboard when text is at least this many characters (0 = always type):", AutoSize = true, Margin = new Padding(3, 12, 3, 3) });
        t.Controls.Add(threshold);
        t.Controls.Add(new Label { Text = "Delay between typed keys in ms (raise it if characters go missing or out of order; 0 = fastest):", AutoSize = true, Margin = new Padding(3, 12, 3, 3) });
        t.Controls.Add(keyDelay);
        t.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(640, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 12, 3, 3),
            Text = "Privacy: no network access, no telemetry. Keystrokes are only kept in a 64-character in-memory buffer " +
                   "to detect abbreviations and are never written to disk. Expansion does not work in apps running as " +
                   "administrator unless Abbrevo is also run as administrator (Windows security boundary)."
        });
        // Backup
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        mode.Items.AddRange(new object[] { "Off", "After every change", "Daily", "Weekly" });
        mode.SelectedIndex = (int)s.BackupMode;
        var folder = new TextBox { Width = 420, Text = s.BackupFolder, PlaceholderText = AppInfo.BackupDir(new AppSettings()) };
        var browse = new Button { Text = "Browse…", AutoSize = true };
        var keep = new NumericUpDown { Minimum = 0, Maximum = 10000, Value = Math.Clamp(s.BackupKeep, 0, 10000), Width = 100 };
        var backupNow = new Button { Text = "Back up now", AutoSize = true };
        var restore = new Button { Text = "Restore from backup…", AutoSize = true };
        var openFolder = new Button { Text = "Open backup folder", AutoSize = true };
        var lastLbl = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };
        void ShowLast() => lastLbl.Text = s.LastBackupUtc is { } d ? "Last backup: " + d.ToLocalTime().ToString("g") : "No backup yet";
        ShowLast();

        var backupBox = new GroupBox { Text = "Backup", AutoSize = true, Padding = new Padding(10), Margin = new Padding(3, 16, 3, 3) };
        var b = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill };
        b.Controls.Add(new Label { Text = "Automatic backup", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        b.Controls.Add(mode, 1, 0);
        b.Controls.Add(new Label { Text = "Folder", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        b.Controls.Add(folder, 1, 1);
        b.Controls.Add(browse, 2, 1);
        b.Controls.Add(new Label { Text = "Keep newest", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        var keepRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        keepRow.Controls.Add(keep);
        keepRow.Controls.Add(new Label { Text = "backups (0 = keep all)", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
        b.Controls.Add(keepRow, 1, 2);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        actions.Controls.AddRange(new Control[] { backupNow, restore, openFolder });
        b.Controls.Add(actions, 1, 3);
        b.Controls.Add(lastLbl, 1, 4);
        b.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = SystemColors.GrayText,
            Text = "Backups are copies of your snippet file. If encryption is on, backups are encrypted too and only this Windows account can restore them."
        }, 1, 5);
        backupBox.Controls.Add(b);
        t.Controls.Add(backupBox);
        t.Controls.Add(apply);
        page.Controls.Add(t);

        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { SelectedPath = AppInfo.BackupDir(s), UseDescriptionForTitle = true, Description = "Choose a backup folder" };
            if (dlg.ShowDialog(this) == DialogResult.OK) folder.Text = dlg.SelectedPath;
        };
        backupNow.Click += (_, _) =>
        {
            ApplyBackupFields();
            var file = _backupNow();
            ShowLast();
            if (file != null) MessageBox.Show(this, "Saved backup:\n" + file, AppInfo.Name);
        };
        restore.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog
            {
                InitialDirectory = Directory.Exists(AppInfo.BackupDir(s)) ? AppInfo.BackupDir(s) : null,
                Filter = "Abbrevo backup (*.json)|*.json|All files|*.*",
                Title = "Restore snippets from backup"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK) _restore(dlg.FileName);
        };
        openFolder.Click += (_, _) =>
        {
            var dir = AppInfo.BackupDir(s);
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
        };

        void ApplyBackupFields()
        {
            s.BackupMode = (BackupMode)mode.SelectedIndex;
            s.BackupFolder = folder.Text.Trim();
            s.BackupKeep = (int)keep.Value;
        }

        apply.Click += (_, _) =>
        {
            s.Encrypt = encrypt.Checked;
            s.ExcludedApps = excluded.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            s.ClipboardThreshold = (int)threshold.Value;
            s.KeyDelayMs = (int)keyDelay.Value;
            ApplyBackupFields();
            try { Startup.Set(startup.Checked); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Start with Windows"); }
            _save();
        };
    }

    private void RefreshList()
    {
        string q = _search.Text.Trim();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var s in _lib.Snippets.OrderBy(s => s.Abbreviation, StringComparer.OrdinalIgnoreCase))
        {
            if (q.Length > 0 && !(s.Abbreviation.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || s.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || s.Text.Contains(q, StringComparison.OrdinalIgnoreCase))) continue;
            var item = new ListViewItem(new[] { s.Abbreviation, s.Description }) { Tag = s };
            if (!s.Enabled) item.ForeColor = SystemColors.GrayText;
            _list.Items.Add(item);
            if (ReferenceEquals(s, _current)) item.Selected = true;
        }
        _list.EndUpdate();
    }

    private void Edit(Snippet? s)
    {
        _current = s;
        _abbr.Text = s?.Abbreviation ?? "";
        _desc.Text = s?.Description ?? "";
        _instant.Checked = s?.Instant ?? false;
        _case.Checked = s?.CaseSensitive ?? true;
        _enabled.Checked = s?.Enabled ?? true;
        _text.Text = (s?.Text ?? "").ReplaceLineEndings("\r\n");
    }

    private void SaveCurrent()
    {
        string abbr = _abbr.Text.Trim();
        if (abbr.Length == 0 || abbr.Any(char.IsWhiteSpace))
        {
            MessageBox.Show(this, "Abbreviation must be non-empty and contain no spaces.", AppInfo.Name);
            return;
        }
        var dupe = _lib.Snippets.FirstOrDefault(x => !ReferenceEquals(x, _current) && x.Abbreviation == abbr);
        if (dupe != null)
        {
            MessageBox.Show(this, $"\"{abbr}\" already exists.", AppInfo.Name);
            return;
        }
        var s = _current ?? new Snippet();
        s.Abbreviation = abbr;
        s.Description = _desc.Text.Trim();
        s.Instant = _instant.Checked;
        s.CaseSensitive = _case.Checked;
        s.Enabled = _enabled.Checked;
        s.Text = _text.Text.ReplaceLineEndings("\n");
        if (_current == null) _lib.Snippets.Add(s);
        _current = s;
        _save();
        RefreshList();
    }

    private void DeleteCurrent()
    {
        if (_current == null) return;
        if (MessageBox.Show(this, $"Delete \"{_current.Abbreviation}\"?", AppInfo.Name, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        _lib.Snippets.Remove(_current);
        _save();
        Edit(null);
        RefreshList();
    }
}
