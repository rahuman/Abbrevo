using Abbrevo.Core;
using Abbrevo.Win;

namespace Abbrevo.UI;

/// <summary>Main window: Snippets | Clipboard | Settings, in an Apple-inspired layout. Built in code.</summary>
internal sealed class ManagerForm : Form
{
    private readonly IAppHost _host;
    private SnippetLibrary Lib => _host.Library;
    private AppSettings S => _host.Library.Settings;

    private readonly Panel _content = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 12, 12) };
    private readonly Control[] _pages;
    private readonly Segmented _tabs = new("Snippets", "Clipboard", "Settings");
    private readonly System.Windows.Forms.Timer _settingsDebounce = new() { Interval = 700 };

    // Snippets
    private readonly InputBox _search = new(placeholder: "Search snippets");
    private readonly RichList _list = new() { Dock = DockStyle.Fill };
    private readonly InputBox _abbr = new(placeholder: "e.g. ;addr");
    private readonly InputBox _desc = new(placeholder: "Optional");
    private readonly ToggleSwitch _enabled = new("Enabled") { Checked = true };
    private readonly ToggleSwitch _instant = new("Instant");
    private readonly ToggleSwitch _case = new("Case sensitive") { Checked = true };
    private readonly InputBox _text = new(multiline: true, placeholder: "Text to insert. Use Insert variable for dates, clipboard and cursor.") { Dock = DockStyle.Fill };
    private readonly Label _editorTitle = Theme.Heading("New snippet");
    private Snippet? _current;

    // Clipboard
    private readonly InputBox _clipSearch = new(placeholder: "Search clipboard history");
    private readonly RichList _clipList = new() { Dock = DockStyle.Fill, MonoPrimary = true };
    private readonly TextBox _clipPreview = new() { Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, Font = Theme.Mono, BackColor = Theme.Card, ScrollBars = ScrollBars.Vertical };
    private readonly Label _hotkeyStatus = Theme.Note("", 380);

    public ManagerForm(IAppHost host)
    {
        _host = host;
        Text = "Abbrevo";
        Icon = AppIcon.Create(false, 32);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 600);
        Size = new Size(1040, 680);
        KeyPreview = true;
        Theme.ApplyWindow(this);

        var header = new Panel { Dock = DockStyle.Top, Height = 64 };
        header.Controls.Add(_tabs);
        header.Resize += (_, _) => _tabs.Location = new Point((header.Width - _tabs.Width) / 2, 16);
        _pages = new[] { BuildSnippetsPage(), BuildClipboardPage(), BuildSettingsPage() };
        foreach (var p in _pages) { p.Dock = DockStyle.Fill; p.Visible = false; _content.Controls.Add(p); }
        Controls.Add(_content);
        Controls.Add(header);
        _tabs.SelectedChanged += ShowPage;
        ShowPage(0);

        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.S && _tabs.SelectedIndex == 0) { SaveCurrent(); e.SuppressKeyPress = true; }
            if (e.Control && e.KeyCode == Keys.N && _tabs.SelectedIndex == 0) { NewSnippet(); e.SuppressKeyPress = true; }
            if (e.Control && e.KeyCode == Keys.F) { (_tabs.SelectedIndex == 1 ? _clipSearch : _search).Box.Focus(); e.SuppressKeyPress = true; }
        };

        _host.Clips.Changed += OnClipsChanged;
        FormClosed += (_, _) => _host.Clips.Changed -= OnClipsChanged;
        _settingsDebounce.Tick += (_, _) => { _settingsDebounce.Stop(); _host.Save(); };

        WindowSettings.Restore(this, out _);
        Load += (_, _) =>
        {
            RefreshList();
            if (_list.Items.Count > 0) _list.SelectedIndex = 0; else Edit(null);
            RefreshClips();
            _hotkeyStatus.Text = _host.ApplyClipboardSettings();
        };
        FormClosing += (_, _) =>
        {
            if (_settingsDebounce.Enabled) { _settingsDebounce.Stop(); _host.Save(); }
            WindowSettings.Save(this, 0);
        };
    }

    public void ShowClipboardTab() => _tabs.SelectedIndex = 1;

    private void ShowPage(int i)
    {
        for (int p = 0; p < _pages.Length; p++) _pages[p].Visible = p == i;
    }

    private void SettingsChanged() { _settingsDebounce.Stop(); _settingsDebounce.Start(); }

    private static TableLayoutPanel Grid(int cols, int rows)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = cols, RowCount = rows, BackColor = Color.Transparent, Margin = new Padding(0), Padding = new Padding(0) };
        // A single column must fill the width; otherwise it grows to its widest child and spills out of the card.
        if (cols == 1) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    private static FlowLayoutPanel Row(params Control[] cs)
    {
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 4), Dock = DockStyle.Fill };
        f.Controls.AddRange(cs);
        return f;
    }

    // ───────────────────────── Snippets ─────────────────────────

    private Control BuildSnippetsPage()
    {
        _list.Primary = o => ((Snippet)o).Abbreviation;
        _list.Secondary = o => { var s = (Snippet)o; return s.Description.Length > 0 ? s.Description : OneLine(s.Text); };
        _list.Toggle = o => ((Snippet)o).Enabled;
        _list.Dimmed = o => !((Snippet)o).Enabled;
        _list.Badge = o => ((Snippet)o).Instant ? "instant" : "";
        _list.ToggleClicked += o =>
        {
            var s = (Snippet)o;
            s.Enabled = !s.Enabled;
            if (ReferenceEquals(s, _current)) _enabled.Checked = s.Enabled;
            _host.Save();
        };
        _list.SelectedIndexChanged += (_, _) => { if (_list.SelectedItem is Snippet s && !ReferenceEquals(s, _current)) Edit(s); };
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space && _list.SelectedItem is Snippet s) { s.Enabled = !s.Enabled; _enabled.Checked = s.Enabled; _host.Save(); _list.Invalidate(); e.Handled = true; }
            if (e.KeyCode == Keys.Delete) DeleteCurrent();
        };
        _search.Box.TextChanged += (_, _) => RefreshList();

        // Left card: search, list, actions
        var left = new Card { Dock = DockStyle.Fill, Padding = new Padding(10) };
        var lg = Grid(1, 3);
        lg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        lg.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        lg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _search.Dock = DockStyle.Fill;
        lg.Controls.Add(_search, 0, 0);
        lg.Controls.Add(_list, 0, 1);
        var newBtn = new PillButton("+ New", ButtonKind.Primary);
        var wizBtn = new PillButton("Wizard…");
        var delBtn = new PillButton("Delete", ButtonKind.Danger);
        newBtn.Click += (_, _) => NewSnippet();
        wizBtn.Click += (_, _) => RunWizard();
        delBtn.Click += (_, _) => DeleteCurrent();
        lg.Controls.Add(Row(newBtn, wizBtn, delBtn), 0, 2);
        left.Controls.Add(lg);

        // Right card: editor
        var right = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 14) };
        var rg = Grid(1, 6);
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.Controls.Add(_editorTitle, 0, 0);

        var fields = Grid(2, 2);
        fields.AutoSize = true;
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        fields.Controls.Add(Theme.Caption("ABBREVIATION"), 0, 0);
        fields.Controls.Add(Theme.Caption("DESCRIPTION"), 1, 0);
        _abbr.Dock = DockStyle.Fill; _abbr.Margin = new Padding(0, 2, 10, 6);
        _desc.Dock = DockStyle.Fill;
        fields.Controls.Add(_abbr, 0, 1);
        fields.Controls.Add(_desc, 1, 1);
        rg.Controls.Add(fields, 0, 1);
        rg.Controls.Add(Row(_enabled, _instant, _case), 0, 2);
        rg.Controls.Add(Theme.Caption("EXPANDS TO"), 0, 3);
        rg.Controls.Add(_text, 0, 4);

        var insertVar = new PillButton("Insert variable ▾", ButtonKind.Plain);
        insertVar.Click += (_, _) => VariableMenu.Create(_text.Box).Show(insertVar, new Point(0, insertVar.Height));
        var save = new PillButton("Save", ButtonKind.Primary);
        save.Click += (_, _) => SaveCurrent();
        var hint = Theme.Note("Ctrl+S save · Ctrl+N new · Space toggles the selected snippet");
        hint.Anchor = AnchorStyles.Left; hint.Margin = new Padding(8, 10, 0, 0);
        var bottom = Grid(3, 1);
        bottom.AutoSize = true;
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(insertVar, 0, 0);
        bottom.Controls.Add(hint, 1, 0);
        bottom.Controls.Add(save, 2, 0);
        rg.Controls.Add(bottom, 0, 5);
        right.Controls.Add(rg);

        var page = Grid(2, 1);
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(340)));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.Margin = new Padding(0, 0, 6, 0); right.Margin = new Padding(6, 0, 0, 0);
        page.Controls.Add(left, 0, 0);
        page.Controls.Add(right, 1, 0);
        return page;
    }

    private static string OneLine(string s)
    {
        var t = s.ReplaceLineEndings(" ⏎ ").Trim();
        return t.Length > 120 ? t[..120] + "…" : t;
    }

    private void RefreshList()
    {
        string q = _search.Text.Trim();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var s in Lib.Snippets.OrderBy(s => s.Abbreviation, StringComparer.OrdinalIgnoreCase))
        {
            if (q.Length > 0 && !(s.Abbreviation.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || s.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || s.Text.Contains(q, StringComparison.OrdinalIgnoreCase))) continue;
            _list.Items.Add(s);
        }
        if (_current != null && _list.Items.Contains(_current)) _list.SelectedItem = _current;
        _list.EndUpdate();
    }

    private void NewSnippet()
    {
        _list.ClearSelected();
        Edit(null);
        _abbr.Box.Focus();
    }

    private void Edit(Snippet? s)
    {
        _current = s;
        _editorTitle.Text = s == null ? "New snippet" : s.Abbreviation;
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
        if (Lib.Snippets.Any(x => !ReferenceEquals(x, _current) && x.Abbreviation == abbr))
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
        if (_current == null) Lib.Snippets.Add(s);
        _current = s;
        _editorTitle.Text = s.Abbreviation;
        _host.Save();
        RefreshList();
    }

    private void DeleteCurrent()
    {
        if (_current == null) return;
        if (MessageBox.Show(this, $"Delete \"{_current.Abbreviation}\"?", AppInfo.Name, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        Lib.Snippets.Remove(_current);
        _host.Save();
        Edit(null);
        RefreshList();
    }

    private void RunWizard()
    {
        using var w = new SnippetWizard(Lib.Snippets.Select(x => x.Abbreviation));
        if (w.ShowDialog(this) != DialogResult.OK || w.Result == null) return;
        Lib.Snippets.Add(w.Result);
        _host.Save();
        _search.Text = "";
        Edit(w.Result);
        RefreshList();
    }

    // ───────────────────────── Clipboard ─────────────────────────

    private Control BuildClipboardPage()
    {
        _clipList.Primary = o => OneLine(((ClipEntry)o).Text);
        _clipList.Secondary = o => { var e = (ClipEntry)o; return (e.App.Length > 0 ? e.App + " · " : "") + Ago(e.CopiedUtc); };
        _clipList.Badge = o => ((ClipEntry)o).Pinned ? "pinned" : "";
        _clipList.SelectedIndexChanged += (_, _) => _clipPreview.Text = (_clipList.SelectedItem as ClipEntry)?.Text.ReplaceLineEndings("\r\n") ?? "";
        _clipList.DoubleClick += (_, _) => CopySelectedClip();
        _clipList.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete && _clipList.SelectedItem is ClipEntry c) { _host.Clips.Remove(c); e.Handled = true; }
            if (e.KeyCode == Keys.Enter) { CopySelectedClip(); e.Handled = true; }
        };
        _clipSearch.Box.TextChanged += (_, _) => RefreshClips();

        var left = new Card { Dock = DockStyle.Fill, Padding = new Padding(10), Margin = new Padding(0, 0, 6, 0) };
        var lg = Grid(1, 2);
        lg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        lg.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _clipSearch.Dock = DockStyle.Fill;
        lg.Controls.Add(_clipSearch, 0, 0);
        lg.Controls.Add(_clipList, 0, 1);
        left.Controls.Add(lg);

        var copy = new PillButton("Copy", ButtonKind.Primary);
        var pin = new PillButton("Pin / Unpin");
        var del = new PillButton("Delete", ButtonKind.Danger);
        copy.Click += (_, _) => CopySelectedClip();
        pin.Click += (_, _) => { if (_clipList.SelectedItem is ClipEntry c) _host.Clips.TogglePin(c); };
        del.Click += (_, _) => { if (_clipList.SelectedItem is ClipEntry c) _host.Clips.Remove(c); };

        var preview = new Card { Dock = DockStyle.Fill, Padding = new Padding(12), Margin = new Padding(0, 4, 0, 8), Radius = 8 };
        preview.Controls.Add(_clipPreview);

        var right = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 14), Margin = new Padding(6, 0, 0, 0) };
        var rg = Grid(1, 6);
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rg.Controls.Add(Theme.Heading("Preview"), 0, 0);
        rg.Controls.Add(preview, 0, 1);
        rg.Controls.Add(Row(copy, pin, del), 0, 2);
        rg.Controls.Add(Theme.Heading("Clipboard history"), 0, 3);
        rg.Controls.Add(BuildClipboardOptions(), 0, 4);
        right.Controls.Add(rg);

        var page = Grid(2, 1);
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        page.Controls.Add(left, 0, 0);
        page.Controls.Add(right, 1, 0);
        return page;
    }

    private Control BuildClipboardOptions()
    {
        var on = new ToggleSwitch("Keep clipboard history") { Checked = S.ClipboardEnabled };
        var persist = new ToggleSwitch("Remember after restart (encrypted)") { Checked = S.ClipboardPersist };
        var secrets = new ToggleSwitch("Skip passwords and keys") { Checked = S.ClipboardSkipSecrets };
        var max = new NumericUpDown { Minimum = 5, Maximum = 1000, Value = Math.Clamp(S.ClipboardMax, 5, 1000), Width = 80, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
        var hotkey = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, FlatStyle = FlatStyle.Flat, Font = Theme.Body };
        hotkey.Items.AddRange(new object[] { "Ctrl+Alt+V", "Ctrl+Shift+V", "Ctrl+Alt+C", "Ctrl+Shift+Space", "None" });
        hotkey.SelectedItem = string.IsNullOrEmpty(S.ClipboardHotkey) ? "None" : S.ClipboardHotkey;
        if (hotkey.SelectedIndex < 0) { hotkey.Items.Insert(0, S.ClipboardHotkey); hotkey.SelectedIndex = 0; }
        var clear = new PillButton("Clear history", ButtonKind.Danger);

        void Apply()
        {
            S.ClipboardEnabled = on.Checked;
            S.ClipboardPersist = persist.Checked;
            S.ClipboardSkipSecrets = secrets.Checked;
            S.ClipboardMax = (int)max.Value;
            S.ClipboardHotkey = hotkey.SelectedItem as string is "None" or null ? "" : (string)hotkey.SelectedItem;
            _hotkeyStatus.Text = _host.ApplyClipboardSettings();
            SettingsChanged();
        }
        on.CheckedChanged += (_, _) => Apply();
        persist.CheckedChanged += (_, _) => Apply();
        secrets.CheckedChanged += (_, _) => Apply();
        max.ValueChanged += (_, _) => Apply();
        hotkey.SelectedIndexChanged += (_, _) => Apply();
        clear.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Clear clipboard history? Pinned items are kept.", AppInfo.Name, MessageBoxButtons.YesNo) == DialogResult.Yes)
                _host.Clips.Clear(keepPinned: true);
        };

        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill, BackColor = Color.Transparent };
        f.Controls.Add(on);
        f.Controls.Add(secrets);
        f.Controls.Add(persist);
        var keepLbl = new Label { Text = "Keep newest", AutoSize = true, Margin = new Padding(2, 7, 6, 0) };
        var hkLbl = new Label { Text = "Open picker with", AutoSize = true, Margin = new Padding(18, 7, 6, 0) };
        f.Controls.Add(Row(keepLbl, max, hkLbl, hotkey));
        f.Controls.Add(_hotkeyStatus);
        f.Controls.Add(Theme.Note("History stays on this PC, per Windows user. Password managers and Windows \"private\" copies are never recorded, and excluded apps are skipped.", 380));
        f.Controls.Add(clear);
        return f;
    }

    private void OnClipsChanged() { if (IsHandleCreated && !IsDisposed) BeginInvoke(RefreshClips); }

    private void RefreshClips()
    {
        var sel = _clipList.SelectedItem as ClipEntry;
        _clipList.BeginUpdate();
        _clipList.Items.Clear();
        foreach (var e in _host.Clips.Search(_clipSearch.Text)) _clipList.Items.Add(e);
        if (sel != null && _clipList.Items.Contains(sel)) _clipList.SelectedItem = sel;
        else if (_clipList.Items.Count > 0) _clipList.SelectedIndex = 0;
        else _clipPreview.Text = "";
        _clipList.EndUpdate();
    }

    private void CopySelectedClip()
    {
        if (_clipList.SelectedItem is not ClipEntry c) return;
        try { Clipboard.SetText(c.Text); } catch { }
    }

    internal static string Ago(DateTime utc)
    {
        var d = DateTime.UtcNow - utc;
        if (d.TotalMinutes < 1) return "just now";
        if (d.TotalHours < 1) return $"{(int)d.TotalMinutes} min ago";
        if (d.TotalDays < 1) return $"{(int)d.TotalHours} h ago";
        return utc.ToLocalTime().ToString("d MMM, HH:mm");
    }

    // ───────────────────────── Settings ─────────────────────────

    private Control BuildSettingsPage()
    {
        var scroll = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Canvas, Padding = new Padding(0, 0, 0, 12) };
        Card Section(string title, params Control[] items)
        {
            var c = new Card { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0, 0, 0, 12), MinimumSize = new Size(LogicalToDeviceUnits(680), 0) };
            var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Dock = DockStyle.Fill };
            f.Controls.Add(Theme.Heading(title));
            f.Controls.AddRange(items);
            c.Controls.Add(f);
            return c;
        }

        // General
        var startup = new ToggleSwitch("Start with Windows") { Checked = Startup.IsEnabled };
        var encrypt = new ToggleSwitch("Encrypt snippet file (Windows DPAPI, this user only)") { Checked = S.Encrypt };
        var excluded = new InputBox(placeholder: "e.g. KeePass, 1Password") { Width = LogicalToDeviceUnits(600), Text = string.Join(", ", S.ExcludedApps) };
        startup.CheckedChanged += (_, _) => { try { Startup.Set(startup.Checked); } catch (Exception ex) { MessageBox.Show(this, ex.Message, AppInfo.Name); } };
        encrypt.CheckedChanged += (_, _) => { S.Encrypt = encrypt.Checked; SettingsChanged(); };
        excluded.Box.TextChanged += (_, _) =>
        {
            S.ExcludedApps = excluded.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            SettingsChanged();
        };
        scroll.Controls.Add(Section("General", startup, encrypt,
            Theme.Caption("DON'T EXPAND OR RECORD CLIPBOARD IN THESE APPS (PROCESS NAMES)"), excluded,
            Theme.Note("Privacy: no network access, no telemetry. Keystrokes live only in a 64-character in-memory buffer and are never written to disk. " +
                       "Windows running as administrator can't be reached unless Abbrevo also runs as administrator.")));

        // Typing
        var keyDelay = new NumericUpDown { Minimum = 0, Maximum = 100, Value = Math.Clamp(S.KeyDelayMs, 0, 100), Width = 80, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
        var threshold = new NumericUpDown { Minimum = 0, Maximum = 100000, Value = Math.Clamp(S.ClipboardThreshold, 0, 100000), Width = 90, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
        keyDelay.ValueChanged += (_, _) => { S.KeyDelayMs = (int)keyDelay.Value; SettingsChanged(); };
        threshold.ValueChanged += (_, _) => { S.ClipboardThreshold = (int)threshold.Value; SettingsChanged(); };
        scroll.Controls.Add(Section("Typing",
            Row(new Label { Text = "Delay between typed keys (ms)", AutoSize = true, Margin = new Padding(2, 7, 8, 0) }, keyDelay),
            Theme.Note("Raise this if characters go missing or arrive out of order in some apps. 0 = fastest."),
            Row(new Label { Text = "Paste instead of typing from (characters)", AutoSize = true, Margin = new Padding(2, 7, 8, 0) }, threshold),
            Theme.Note("Long snippets are pasted via the clipboard (kept out of clipboard history). 0 = always type.")));

        // Backup
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, FlatStyle = FlatStyle.Flat, Font = Theme.Body };
        mode.Items.AddRange(new object[] { "Off", "After every change", "Daily", "Weekly" });
        mode.SelectedIndex = (int)S.BackupMode;
        var folder = new InputBox(placeholder: AppInfo.BackupDir(new AppSettings())) { Width = LogicalToDeviceUnits(480), Text = S.BackupFolder };
        var browse = new PillButton("Browse…");
        var keep = new NumericUpDown { Minimum = 0, Maximum = 10000, Value = Math.Clamp(S.BackupKeep, 0, 10000), Width = 80, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
        var backupNow = new PillButton("Back up now", ButtonKind.Primary);
        var restore = new PillButton("Restore…");
        var openFolder = new PillButton("Open folder");
        var lastLbl = Theme.Note("");
        void ShowLast() => lastLbl.Text = S.LastBackupUtc is { } d ? "Last backup: " + d.ToLocalTime().ToString("g") : "No backup yet";
        ShowLast();

        void ApplyBackup()
        {
            S.BackupMode = (BackupMode)mode.SelectedIndex;
            S.BackupFolder = folder.Text.Trim();
            S.BackupKeep = (int)keep.Value;
            SettingsChanged();
        }
        mode.SelectedIndexChanged += (_, _) => ApplyBackup();
        folder.Box.TextChanged += (_, _) => ApplyBackup();
        keep.ValueChanged += (_, _) => ApplyBackup();
        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { SelectedPath = AppInfo.BackupDir(S), UseDescriptionForTitle = true, Description = "Choose a backup folder" };
            if (dlg.ShowDialog(this) == DialogResult.OK) folder.Text = dlg.SelectedPath;
        };
        backupNow.Click += (_, _) =>
        {
            var file = _host.BackupNow();
            ShowLast();
            if (file != null) MessageBox.Show(this, "Saved backup:\n" + file, AppInfo.Name);
        };
        restore.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog
            {
                InitialDirectory = Directory.Exists(AppInfo.BackupDir(S)) ? AppInfo.BackupDir(S) : null,
                Filter = "Abbrevo backup (*.json)|*.json|All files|*.*",
                Title = "Restore snippets from backup"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK) _host.Restore(dlg.FileName);
        };
        openFolder.Click += (_, _) =>
        {
            var dir = AppInfo.BackupDir(S);
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
        };
        folder.Margin = new Padding(0, 2, 8, 6);
        scroll.Controls.Add(Section("Backup",
            Row(new Label { Text = "Automatic backup", AutoSize = true, Margin = new Padding(2, 7, 8, 0) }, mode,
                new Label { Text = "Keep newest", AutoSize = true, Margin = new Padding(18, 7, 8, 0) }, keep),
            Theme.Caption("FOLDER"), Row(folder, browse),
            Row(backupNow, restore, openFolder), lastLbl,
            Theme.Note("Backups are copies of your snippet file. With encryption on, backups are encrypted too and only this Windows account can restore them. " +
                       "Avoid shared folders unless encryption is on.")));
        return scroll;
    }
}
