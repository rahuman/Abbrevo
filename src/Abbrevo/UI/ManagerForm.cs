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
    private readonly InputBox _folder = new(placeholder: "None") { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 10, 6) };
    private readonly ToolTip _tips = new() { InitialDelay = 300 };
    private readonly Label _editorHint = Theme.Note("");
    private PillButton? _newBtn, _delBtn;
    private readonly ComboBox _folderFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Font = Theme.Body, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 4) };
    private readonly ComboBox _scope = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Font = Theme.Body, Width = 190, Margin = new Padding(0, 4, 8, 0) };
    private readonly InputBox _apps = new(placeholder: "Process names or title words, e.g. outlook, Gmail") { Width = 340 };
    private readonly ToggleSwitch _keepEnd = new("Keep the space/punctuation") { Checked = true };
    private readonly ToggleSwitch _inside = new("Expand inside words");
    private readonly ToggleSwitch _keepAbbr = new("Keep the abbreviation");
    private readonly ToggleSwitch _raw = new("Plain text (no variables)");
    private readonly ToggleSwitch _confirm = new("Ask before expanding");
    private readonly ToggleSwitch _adapt = new("Match my capitals");
    private readonly FlowLayoutPanel _more = new() { AutoSize = true, WrapContents = true, BackColor = Color.Transparent, Dock = DockStyle.Fill, Visible = false, Margin = new Padding(0, 0, 0, 4) };
    private const string AllFolders = "All folders", NoFolder = "(no folder)", MostUsed = "★ Most used",
        Unused = "◌ Not used in 90 days", Dupes = "⧉ Duplicates", Team = "◆ Team library";
    private readonly HotkeyBox _hotkey = new("");
    private readonly ToggleSwitch _formatted = new("Formatted");
    private readonly Card _richCard = new() { Dock = DockStyle.Fill, Radius = 8, Padding = new Padding(10, 8, 6, 6), Visible = false };
    private readonly RichTextBox _rich = new() { BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, Font = Theme.Body, BackColor = Theme.Card, DetectUrls = true };
    private readonly FlowLayoutPanel _richTools = new() { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Visible = false, Margin = Padding.Empty };
    private PillButton? _saveBtn;
    private bool _readOnly;
    private TextBoxBase Editor => _formatted.Checked ? _rich : _text.Box;
    private Snippet? _current;

    // Clipboard
    private readonly InputBox _clipSearch = new(placeholder: "Search history  (try link:, email:, path:)");
    private readonly RichList _clipList = new() { Dock = DockStyle.Fill, MonoPrimary = true };
    private readonly TextBox _clipPreview = new() { Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, Font = Theme.Mono, BackColor = Theme.Card, ScrollBars = ScrollBars.Vertical };
    private readonly Label _hotkeyStatus = Theme.Note("", 380);

    public ManagerForm(IAppHost host)
    {
        _host = host;
        Text = AppInfo.Portable ? "Abbrevo (portable)" : "Abbrevo";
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
            if (DeepFocus() is HotkeyBox) return; // recording a shortcut
            if (_tabs.SelectedIndex == 0 && KeySpec.Is(e, S, Shortcuts.Save)) { SaveCurrent(); e.Handled = e.SuppressKeyPress = true; }
            else if (_tabs.SelectedIndex == 0 && KeySpec.Is(e, S, Shortcuts.New)) { NewSnippet(); e.Handled = e.SuppressKeyPress = true; }
            else if (_tabs.SelectedIndex < 2 && KeySpec.Is(e, S, Shortcuts.Find)) { (_tabs.SelectedIndex == 1 ? _clipSearch : _search).Box.Focus(); e.Handled = e.SuppressKeyPress = true; }
        };

        _host.Clips.Changed += OnClipsChanged;
        FormClosed += (_, _) => _host.Clips.Changed -= OnClipsChanged;
        _settingsDebounce.Tick += (_, _) => { _settingsDebounce.Stop(); _host.Save(); };

        WindowSettings.Restore(this, out _);
        Load += (_, _) =>
        {
            foreach (var p in _pages) { Theme.Solidify(p); CreateHandles(p); }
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

    private Control? DeepFocus()
    {
        Control? c = ActiveControl;
        while (c is ContainerControl cc && cc.ActiveControl != null) c = cc.ActiveControl;
        return c;
    }

    private string K(string id) => Shortcuts.Display(Shortcuts.Get(S, id), id);

    /// <summary>Hints and tooltips that mention shortcuts follow the user's choices.</summary>
    private void RefreshShortcutHints()
    {
        _editorHint.Text = $"{K(Shortcuts.Save)} save · {K(Shortcuts.New)} new · {K(Shortcuts.Toggle)} toggles the selected snippet";
        if (_newBtn != null) _tips.SetToolTip(_newBtn, $"New snippet ({K(Shortcuts.New)})");
        if (_delBtn != null) _tips.SetToolTip(_delBtn, $"Delete snippet ({K(Shortcuts.Delete)})");
    }

    public void ShowClipboardTab() => _tabs.SelectedIndex = 1;

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr h, IntPtr rc, IntPtr rgn, uint flags);

    /// <summary>
    /// Swap pages with drawing frozen, then paint once. Without this every rounded control repaints
    /// (and transparent labels repaint their parents) one by one while the page appears.
    /// </summary>
    private void ShowPage(int i)
    {
        if (!_content.IsHandleCreated) { for (int p = 0; p < _pages.Length; p++) _pages[p].Visible = p == i; return; }
        SendMessage(_content.Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
        try
        {
            _content.SuspendLayout();
            _pages[i].Visible = true;
            for (int p = 0; p < _pages.Length; p++) if (p != i) _pages[p].Visible = false;
            _content.ResumeLayout(true);
        }
        finally
        {
            SendMessage(_content.Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
            RedrawWindow(_content.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100); // INVALIDATE|ERASE|ALLCHILDREN|UPDATENOW
        }
    }

    /// <summary>Create every page's window handles up front so the first switch to a tab isn't slow.</summary>
    private static void CreateHandles(Control c)
    {
        _ = c.Handle;
        foreach (Control child in c.Controls) CreateHandles(child);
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
        _list.Secondary = o =>
        {
            var s = (Snippet)o;
            var f = _folderFilter.SelectedItem as string;
            var usage = f is MostUsed or Unused ? SnippetStats.UsageText(s, DateTime.UtcNow) + " · " : "";
            return usage + (s.Folder.Length > 0 && f is null or AllFolders or MostUsed or Unused or Dupes or Team ? s.Folder + " · " : "") + (s.Description.Length > 0 ? s.Description : OneLine(s.Text));
        };
        _list.Toggle = o => ((Snippet)o).Enabled;
        _list.Dimmed = o => !((Snippet)o).Enabled;
        _list.Badge = o =>
        {
            var s = (Snippet)o;
            var parts = new List<string>();
            if (s.Shared) parts.Add("team");
            if (s.IsRich) parts.Add("formatted");
            if (s.Instant) parts.Add("instant");
            if (s.Hotkey.Length > 0) parts.Add(Shortcuts.Display(s.Hotkey));
            return string.Join(" · ", parts);
        };
        _list.ToggleClicked += o =>
        {
            var s = (Snippet)o;
            if (s.Shared) { MessageBox.Show(this, "Team snippets are read-only. Turn off the whole team library in Settings, or copy this snippet to your own and change that.", AppInfo.Name); _list.Invalidate(); return; }
            s.Enabled = !s.Enabled;
            if (ReferenceEquals(s, _current)) _enabled.Checked = s.Enabled;
            _host.Save();
        };
        _list.SelectedIndexChanged += (_, _) => { if (_list.SelectedItem is Snippet s && !ReferenceEquals(s, _current)) Edit(s); };
        _list.KeyDown += (_, e) =>
        {
            if (KeySpec.Is(e, S, Shortcuts.Toggle) && _list.SelectedItem is Snippet { Shared: false } s) { s.Enabled = !s.Enabled; _enabled.Checked = s.Enabled; _host.Save(); _list.Invalidate(); e.Handled = e.SuppressKeyPress = true; }
            else if (KeySpec.Is(e, S, Shortcuts.Delete)) { DeleteCurrent(); e.Handled = true; }
        };
        _search.Box.TextChanged += (_, _) => RefreshList();
        _folderFilter.SelectedIndexChanged += (_, _) => RefreshList();
        _scope.Items.AddRange(new object[] { "Same as folder", "All apps", "Only in these apps", "All apps except" });
        _scope.SelectedIndexChanged += (_, _) => _apps.Visible = _scope.SelectedIndex >= 2;

        // Left card: search, list, actions
        var left = new Card { Dock = DockStyle.Fill, Padding = new Padding(10) };
        var lg = Grid(1, 4);
        lg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        lg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        lg.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        lg.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _search.Dock = DockStyle.Fill;
        lg.Controls.Add(_search, 0, 0);
        lg.Controls.Add(_folderFilter, 0, 1);
        lg.Controls.Add(_list, 0, 2);
        var newBtn = _newBtn = PillButton.Icon("\uE710", "New snippet", _tips, ButtonKind.Primary);
        var wizBtn = PillButton.Icon("\uE945", "Build a snippet step by step", _tips);
        var delBtn = _delBtn = PillButton.Icon("\uE74D", "Delete snippet", _tips, ButtonKind.Danger);
        var moreBtn = PillButton.Icon("\uE712", "Folders, import, export, print", _tips);
        newBtn.Click += (_, _) => NewSnippet();
        wizBtn.Click += (_, _) => RunWizard();
        delBtn.Click += (_, _) => DeleteCurrent();
        var tools = new ContextMenuStrip { Font = Theme.Body, ShowImageMargin = false };
        tools.Items.Add("Folders…", null, (_, _) => EditFolders());
        tools.Items.Add("Version history of this snippet…", null, (_, _) => ShowHistory());
        tools.Items.Add("Recycle bin…", null, (_, _) => ShowTrash());
        tools.Items.Add(new ToolStripSeparator());
        tools.Items.Add("Import (CSV, TXT, JSON)…", null, (_, _) => ImportSnippets());
        tools.Items.Add("Export to CSV…", null, (_, _) => ExportSnippets("csv"));
        tools.Items.Add("Export to JSON…", null, (_, _) => ExportSnippets("json"));
        tools.Items.Add("Print or save list (HTML)…", null, (_, _) => ExportSnippets("html"));
        moreBtn.Click += (_, _) => tools.Show(moreBtn, new Point(0, moreBtn.Height));
        lg.Controls.Add(Row(newBtn, wizBtn, delBtn, moreBtn), 0, 3);
        left.Controls.Add(lg);

        // Right card: editor
        var right = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 14) };
        var rg = Grid(1, 8);
        for (int i = 0; i < 8; i++) rg.RowStyles.Add(i == 6 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        rg.Controls.Add(_editorTitle, 0, 0);

        var fields = Grid(3, 2);
        fields.AutoSize = true;
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        fields.Controls.Add(Theme.Caption("ABBREVIATION"), 0, 0);
        fields.Controls.Add(Theme.Caption("FOLDER"), 1, 0);
        fields.Controls.Add(Theme.Caption("DESCRIPTION"), 2, 0);
        _abbr.Dock = DockStyle.Fill; _abbr.Margin = new Padding(0, 2, 10, 6);
        _desc.Dock = DockStyle.Fill;
        _tips.SetToolTip(_folder.Box, "Group snippets, e.g. Work or Work/Email. Leave empty for none.");
        fields.Controls.Add(_abbr, 0, 1);
        fields.Controls.Add(_folder, 1, 1);
        fields.Controls.Add(_desc, 2, 1);
        rg.Controls.Add(fields, 0, 1);
        var moreToggle = new PillButton("More options ▾", ButtonKind.Plain);
        moreToggle.Click += (_, _) => { _more.Visible = !_more.Visible; moreToggle.Text = _more.Visible ? "Fewer options ▴" : "More options ▾"; };
        rg.Controls.Add(Row(_enabled, _instant, _case, moreToggle), 0, 2);
        var hkLabel = new Label { Text = "Hotkey", AutoSize = true, Margin = new Padding(6, 8, 8, 0) };
        var hkOff = PillButton.Icon("\uE711", "No hotkey", _tips, ButtonKind.Plain);
        hkOff.Click += (_, _) => _hotkey.Spec = "";
        _tips.SetToolTip(_hotkey, "Press a key combo (with Ctrl, Alt or Shift) to insert this snippet from any app.");
        _hotkey.Width = 170;
        var hkRow = Row(hkLabel, _hotkey, hkOff);
        hkRow.Dock = DockStyle.None; hkRow.Margin = new Padding(0, 2, 0, 2);
        _more.Controls.AddRange(new Control[] { _keepEnd, _inside, _keepAbbr, _adapt, _confirm, _raw, hkRow });
        rg.Controls.Add(_more, 0, 3);
        var worksIn = new Label { Text = "Works in", AutoSize = true, Margin = new Padding(2, 8, 8, 0) };
        rg.Controls.Add(Row(worksIn, _scope, _apps), 0, 4);
        var cap = Theme.Caption("EXPANDS TO");
        cap.Margin = new Padding(0, 10, 12, 0);
        _formatted.Margin = new Padding(0, 2, 8, 0);
        _tips.SetToolTip(_formatted, "Keep fonts, bold, colours and links. Formatted snippets are pasted.");
        foreach (var (glyph, tip, style) in new[] { ("\uE8DD", "Bold", FontStyle.Bold), ("\uE8DB", "Italic", FontStyle.Italic), ("\uE8DC", "Underline", FontStyle.Underline) })
        {
            var b = PillButton.Icon(glyph, tip, _tips, ButtonKind.Plain);
            b.Click += (_, _) => ToggleStyle(style);
            _richTools.Controls.Add(b);
        }
        var bullets = PillButton.Icon("\uE8FD", "Bullets", _tips, ButtonKind.Plain);
        bullets.Click += (_, _) => { _rich.SelectionBullet = !_rich.SelectionBullet; _rich.Focus(); };
        var colour = PillButton.Icon("\uE790", "Text colour", _tips, ButtonKind.Plain);
        colour.Click += (_, _) =>
        {
            using var cd = new ColorDialog { Color = _rich.SelectionColor, FullOpen = false };
            if (cd.ShowDialog(this) == DialogResult.OK) _rich.SelectionColor = cd.Color;
            _rich.Focus();
        };
        _richTools.Controls.Add(bullets);
        _richTools.Controls.Add(colour);
        _formatted.CheckedChanged += (_, _) => SwitchFormatted();
        var capRow = Row(cap, _formatted, _richTools);
        rg.Controls.Add(capRow, 0, 5);
        var editorHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
        _richCard.Controls.Add(_rich);
        editorHost.Controls.Add(_richCard);
        editorHost.Controls.Add(_text);
        rg.Controls.Add(editorHost, 0, 6);

        var insertVar = new PillButton("Insert variable ▾", ButtonKind.Plain);
        insertVar.Click += (_, _) => VariableMenu.Create(Editor, Lib.Snippets.Select(x => x.Abbreviation)).Show(insertVar, new Point(0, insertVar.Height));
        var save = _saveBtn = new PillButton("Save", ButtonKind.Primary);
        save.Click += (_, _) => SaveCurrent();
        var hint = _editorHint;
        hint.Anchor = AnchorStyles.Left; hint.Margin = new Padding(8, 10, 0, 0);
        var bottom = Grid(3, 1);
        bottom.AutoSize = true;
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(insertVar, 0, 0);
        bottom.Controls.Add(hint, 1, 0);
        bottom.Controls.Add(save, 2, 0);
        rg.Controls.Add(bottom, 0, 7);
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
        RefreshFolders();
        string q = _search.Text.Trim();
        string? f = _folderFilter.SelectedItem as string;
        _list.BeginUpdate();
        _list.Items.Clear();
        var now = DateTime.UtcNow;
        IEnumerable<Snippet> source = f == Team ? _host.Shared : Lib.Snippets.Concat(f is null or AllFolders ? _host.Shared : Array.Empty<Snippet>());
        source = f == MostUsed ? source.Where(x => x.Uses > 0).OrderByDescending(x => x.Uses)
               : f == Unused ? source.Where(x => SnippetStats.IsUnused(x, now)).OrderBy(x => x.LastUsedUtc ?? DateTime.MinValue)
               : f == Dupes ? SnippetStats.Duplicates(Lib.Snippets).OrderBy(x => x.Abbreviation, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Text)
               : source.OrderBy(x => x.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Abbreviation, StringComparer.OrdinalIgnoreCase);
        foreach (var s in source)
        {
            if (f == NoFolder && s.Folder.Length > 0) continue;
            if (f is not (null or AllFolders or NoFolder or MostUsed or Unused or Dupes or Team) && !Scope.Chain(Scope.Norm(s.Folder)).Contains(f, StringComparer.OrdinalIgnoreCase)) continue;
            if (q.Length > 0 && !(s.Abbreviation.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || s.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || s.Folder.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || s.Text.Contains(q, StringComparison.OrdinalIgnoreCase))) continue;
            _list.Items.Add(s);
        }
        if (_current != null && _list.Items.Contains(_current)) _list.SelectedItem = _current;
        _list.EndUpdate();
    }

    private List<string> FolderNames() =>
        Lib.Snippets.Select(s => Scope.Norm(s.Folder)).Where(n => n.Length > 0).SelectMany(Scope.Chain)
            .Concat(S.Folders.Select(x => Scope.Norm(x.Name)).Where(n => n.Length > 0))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

    private void RefreshFolders()
    {
        var names = FolderNames();
        var keep = _folderFilter.SelectedItem as string ?? AllFolders;
        var items = new List<string> { AllFolders, MostUsed, Unused, Dupes };
        if (_host.Shared.Count > 0) items.Add(Team);
        if (names.Count > 0) items.Add(NoFolder);
        items.AddRange(names);
        if (!_folderFilter.Items.Cast<string>().SequenceEqual(items))
        {
            _folderFilter.Items.Clear();
            _folderFilter.Items.AddRange(items.ToArray());
            _folderFilter.SelectedItem = items.Contains(keep) ? keep : AllFolders;
            var src = new AutoCompleteStringCollection();
            src.AddRange(names.ToArray());
            _folder.Box.AutoCompleteCustomSource = src;
            _folder.Box.AutoCompleteSource = AutoCompleteSource.CustomSource;
            _folder.Box.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        }

    }

    private void EditFolders()
    {
        using var d = new FoldersDialog(FolderNames(), S.Folders);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        S.Folders = d.Result;
        _host.Save();
        RefreshList();
    }

    private void ImportSnippets()
    {
        using var dlg = new OpenFileDialog { Filter = "Snippet files (*.csv;*.txt;*.json)|*.csv;*.txt;*.tsv;*.json|All files|*.*" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        List<Snippet> items;
        try { items = SnippetIO.Import(dlg.FileName); }
        catch (Exception ex) { MessageBox.Show(this, "Can't read this file: " + ex.Message, AppInfo.Name); return; }
        items = items.Where(x => x.Abbreviation.Trim().Length > 0 && !x.Abbreviation.Any(char.IsWhiteSpace)).ToList();
        if (items.Count == 0) { MessageBox.Show(this, "No snippets found in this file.", AppInfo.Name); return; }
        var existing = Lib.Snippets.Select(x => (x.Abbreviation, x.Text)).ToHashSet();
        var fresh = items.Where(x => !existing.Contains((x.Abbreviation, x.Text))).ToList();
        foreach (var x in fresh) x.Id = Guid.NewGuid().ToString("N");
        if (MessageBox.Show(this, $"Add {fresh.Count} snippets? ({items.Count - fresh.Count} exact duplicates skipped.)\n\nYour current snippets are kept.",
                AppInfo.Name, MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        Lib.Snippets.AddRange(fresh);
        _host.Save();
        RefreshList();
    }

    private void ExportSnippets(string kind)
    {
        var filter = kind switch { "csv" => "CSV (*.csv)|*.csv", "json" => "JSON (*.json)|*.json", _ => "Web page (*.html)|*.html" };
        using var dlg = new SaveFileDialog { Filter = filter, FileName = $"{AppInfo.Name} snippets.{kind}" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var list = Lib.Snippets.OrderBy(s => s.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Abbreviation, StringComparer.OrdinalIgnoreCase).ToList();
        try
        {
            File.WriteAllText(dlg.FileName, kind switch
            {
                "csv" => SnippetIO.ToCsv(list),
                "json" => SnippetIO.ToJson(list),
                _ => SnippetIO.ToHtml(list, AppInfo.Name + " snippets"),
            }, new System.Text.UTF8Encoding(true));
            if (kind == "html") System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, "Export failed: " + ex.Message, AppInfo.Name); }
    }

    private void NewSnippet()
    {
        _list.ClearSelected();
        Edit(null);
        _abbr.Box.Focus();
    }

    public void NewSnippetFromText(string text)
    {
        _tabs.SelectedIndex = 0;
        NewSnippet();
        _text.Text = text.ReplaceLineEndings("\r\n");
        _desc.Text = OneLine(text).Length > 40 ? OneLine(text)[..40] + "…" : OneLine(text);
        Activate();
    }

    private void Edit(Snippet? s)
    {
        _current = s;
        _readOnly = s?.Shared == true;
        _editorTitle.Text = s == null ? "New snippet" : s.Abbreviation;
        _abbr.Text = s?.Abbreviation ?? "";
        _desc.Text = s?.Description ?? "";
        _instant.Checked = s?.Instant ?? false;
        _case.Checked = s?.CaseSensitive ?? true;
        _enabled.Checked = s?.Enabled ?? true;
        var filter = _folderFilter.SelectedItem as string;
        _folder.Text = s?.Folder ?? (filter is null or AllFolders or NoFolder ? "" : filter);
        _scope.SelectedIndex = (int)(s?.AppsMode ?? AppsMode.Inherit);
        _apps.Text = s?.Apps ?? "";
        _apps.Visible = _scope.SelectedIndex >= 2;
        _keepEnd.Checked = s?.KeepEndChar ?? true;
        _inside.Checked = s?.InsideWords ?? false;
        _keepAbbr.Checked = s?.KeepAbbreviation ?? false;
        _raw.Checked = s?.Raw ?? false;
        _confirm.Checked = s?.Confirm ?? false;
        _adapt.Checked = s?.AdaptCase ?? false;
        if (s != null && (s.InsideWords || s.KeepAbbreviation || s.Raw || s.Confirm || s.AdaptCase || !s.KeepEndChar)) _more.Visible = true;
        _hotkey.Spec = s?.Hotkey ?? "";
        if (s?.Hotkey.Length > 0) _more.Visible = true;
        _suppressSwitch = true;
        _formatted.Checked = s?.IsRich ?? false;
        _suppressSwitch = false;
        ShowEditor();
        _text.Text = (s?.Text ?? "").ReplaceLineEndings("\r\n");
        if (s?.IsRich == true) { try { _rich.Rtf = s.Rtf; } catch { _rich.Text = s.Text; } } else _rich.Clear();
        foreach (Control c in new Control[] { _abbr, _desc, _folder, _text, _rich, _scope, _apps, _hotkey })
            if (c is TextBoxBase tb) tb.ReadOnly = _readOnly; else if (c is InputBox ib) ib.Box.ReadOnly = _readOnly; else c.Enabled = !_readOnly;
        if (_saveBtn != null) _saveBtn.Text = _readOnly ? "Copy to my snippets" : "Save";
        if (_readOnly) _editorTitle.Text = s!.Abbreviation + "  (team, read-only)";
    }

    private void SaveCurrent()
    {
        if (_readOnly && _current != null)
        {
            var copy = _current.Clone();
            copy.Shared = false; copy.Id = Guid.NewGuid().ToString("N"); copy.History = new(); copy.Uses = 0; copy.LastUsedUtc = null; copy.CreatedUtc = DateTime.UtcNow;
            Lib.Snippets.Add(copy);
            _host.Save();
            _folderFilter.SelectedItem = AllFolders;
            Edit(copy);
            RefreshList();
            return;
        }
        string abbr = _abbr.Text.Trim();
        if (abbr.Length == 0 || abbr.Any(char.IsWhiteSpace))
        {
            MessageBox.Show(this, "Abbreviation must be non-empty and contain no spaces.", AppInfo.Name);
            return;
        }
        if (_current == null && Lib.Snippets.Any(x => x.Abbreviation == abbr) &&
            MessageBox.Show(this, $"\"{abbr}\" already exists. Keep both? You'll be asked which one to use when you type it.",
                AppInfo.Name, MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;
        var s = _current ?? new Snippet();
        string rtf = _formatted.Checked ? _rich.Rtf ?? "" : "";
        string text = _formatted.Checked ? _rich.Text : _text.Text.ReplaceLineEndings("\n");
        string hk = Shortcuts.Normalize(_hotkey.Spec);
        if (hk.Length > 0 && !Shortcuts.HasModifier(hk)) { MessageBox.Show(this, "A snippet hotkey needs Ctrl, Alt or Shift, so it doesn't block normal typing.", AppInfo.Name); return; }
        var clash = hk.Length == 0 ? null
            : Shortcuts.All.Where(d => d.Global && Shortcuts.Get(S, d.Id).Equals(hk, StringComparison.OrdinalIgnoreCase)).Select(d => d.Label)
                .Concat(Lib.Snippets.Where(x => !ReferenceEquals(x, s) && x.Hotkey.Equals(hk, StringComparison.OrdinalIgnoreCase)).Select(x => "snippet " + x.Abbreviation)).FirstOrDefault();
        if (clash != null) { MessageBox.Show(this, $"{Shortcuts.Display(hk)} is already used by {clash}. Pick another hotkey.", AppInfo.Name); return; }
        if (_current != null) SnippetLibrary.RecordVersion(s, abbr, text, rtf, DateTime.UtcNow);
        s.Abbreviation = abbr;
        s.Rtf = rtf;
        s.Hotkey = hk;
        s.Description = _desc.Text.Trim();
        s.Instant = _instant.Checked;
        s.CaseSensitive = _case.Checked;
        s.Enabled = _enabled.Checked;
        s.Folder = Scope.Norm(_folder.Text);
        s.AppsMode = (AppsMode)Math.Max(0, _scope.SelectedIndex);
        s.Apps = _apps.Text.Trim();
        s.KeepEndChar = _keepEnd.Checked;
        s.InsideWords = _inside.Checked;
        s.KeepAbbreviation = _keepAbbr.Checked;
        s.Raw = _raw.Checked;
        s.Confirm = _confirm.Checked;
        s.AdaptCase = _adapt.Checked;
        s.Text = text;
        if (_current == null) Lib.Snippets.Add(s);
        _current = s;
        _editorTitle.Text = s.Abbreviation;
        _host.Save();
        RefreshList();
        var problems = _host.SnippetHotkeyProblems.Where(p => hk.Length > 0 && p.Contains(Shortcuts.Display(hk))).ToList();
        if (problems.Count > 0) MessageBox.Show(this, string.Join("\n", problems), AppInfo.Name);
    }

    private bool _suppressSwitch;

    private void ShowEditor()
    {
        _richCard.Visible = _richTools.Visible = _formatted.Checked;
        _text.Visible = !_formatted.Checked;
    }

    private void SwitchFormatted()
    {
        if (_suppressSwitch) return;
        if (_formatted.Checked) { _rich.Clear(); _rich.Text = _text.Text.Replace("\r\n", "\n"); }
        else
        {
            if (_rich.Rtf != null && _rich.Text.Length > 0 &&
                MessageBox.Show(this, "Switch to plain text? Bold, colours and other formatting will be removed.", AppInfo.Name, MessageBoxButtons.OKCancel) != DialogResult.OK)
            { _suppressSwitch = true; _formatted.Checked = true; _suppressSwitch = false; return; }
            _text.Text = _rich.Text.ReplaceLineEndings("\r\n");
        }
        ShowEditor();
        Editor.Focus();
    }

    private void ToggleStyle(FontStyle style)
    {
        var f = _rich.SelectionFont ?? _rich.Font;
        _rich.SelectionFont = new Font(f, f.Style ^ style);
        _rich.Focus();
    }

    private void ShowHistory()
    {
        if (_current is not { Shared: false } s) { MessageBox.Show(this, "Select one of your snippets first.", AppInfo.Name); return; }
        if (s.History.Count == 0) { MessageBox.Show(this, $"No earlier versions of {s.Abbreviation} yet. A version is kept each time you change and save it (last {SnippetLibrary.HistoryMax}).", AppInfo.Name); return; }
        using var d = new RestoreDialog($"Earlier versions of {s.Abbreviation}", s.History,
            o => { var v = (SnippetVersion)o; return v.SavedUtc.ToLocalTime().ToString("g"); },
            o => { var v = (SnippetVersion)o; return v.Abbreviation + (v.Rtf.Length > 0 ? " · formatted" : ""); },
            o => ((SnippetVersion)o).Text, "Restore this version", deleteLabel: null);
        if (d.ShowDialog(this) != DialogResult.OK || d.Chosen is not SnippetVersion v) return;
        SnippetLibrary.RecordVersion(s, v.Abbreviation, v.Text, v.Rtf, DateTime.UtcNow); // current becomes a version too
        s.Abbreviation = v.Abbreviation; s.Text = v.Text; s.Rtf = v.Rtf;
        s.History.Remove(v);
        _host.Save();
        Edit(s);
        RefreshList();
    }

    private void ShowTrash()
    {
        if (Lib.Trash.Count == 0) { MessageBox.Show(this, $"The recycle bin is empty. Deleted snippets stay here for {SnippetLibrary.TrashDays} days.", AppInfo.Name); return; }
        using var d = new RestoreDialog("Recycle bin", Lib.Trash,
            o => ((DeletedSnippet)o).Snippet.Abbreviation,
            o => { var x = (DeletedSnippet)o; return "deleted " + Ago(x.DeletedUtc) + (x.Snippet.Description.Length > 0 ? " · " + x.Snippet.Description : ""); },
            o => ((DeletedSnippet)o).Snippet.Text, "Restore", deleteLabel: "Empty recycle bin");
        var r = d.ShowDialog(this);
        if (r == DialogResult.Abort)
        {
            if (MessageBox.Show(this, $"Delete {Lib.Trash.Count} snippets for good? This can't be undone.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            Lib.Trash.Clear();
            _host.Save();
            return;
        }
        if (r != DialogResult.OK || d.Chosen is not DeletedSnippet x) return;
        Lib.RestoreFromTrash(x);
        _host.Save();
        _folderFilter.SelectedItem = AllFolders;
        Edit(x.Snippet);
        RefreshList();
    }

    private void DeleteCurrent()
    {
        if (_current == null) return;
        if (_current.Shared) { MessageBox.Show(this, "Team snippets are read-only.", AppInfo.Name); return; }
        int at = _list.SelectedIndex;
        Lib.MoveToTrash(_current, DateTime.UtcNow); // no prompt: it can be restored from the recycle bin
        _host.Save();
        Edit(null);
        RefreshList();
        if (_list.Items.Count > 0) _list.SelectedIndex = Math.Clamp(at, 0, _list.Items.Count - 1);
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
        _clipList.Badge = o => { var e = (ClipEntry)o; var k = ClipKind.Of(e.Text); return e.Pinned ? (k.Length > 0 ? "pinned · " + k : "pinned") : k; };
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
        var asSnippet = new PillButton("Save as snippet…");
        asSnippet.Click += (_, _) => { if (_clipList.SelectedItem is ClipEntry c) NewSnippetFromText(c.Text); };
        rg.Controls.Add(Row(copy, asSnippet, pin, del), 0, 2);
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
        var clear = new PillButton("Clear history", ButtonKind.Danger);

        void Apply()
        {
            S.ClipboardEnabled = on.Checked;
            S.ClipboardPersist = persist.Checked;
            S.ClipboardSkipSecrets = secrets.Checked;
            S.ClipboardMax = (int)max.Value;
            _hotkeyStatus.Text = _host.ApplyClipboardSettings();
            SettingsChanged();
        }
        on.CheckedChanged += (_, _) => Apply();
        persist.CheckedChanged += (_, _) => Apply();
        secrets.CheckedChanged += (_, _) => Apply();
        max.ValueChanged += (_, _) => Apply();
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
        f.Controls.Add(Row(keepLbl, max));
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

    private Control BuildShortcuts()
    {
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
        f.Controls.Add(Theme.Note("Click a shortcut and press the new keys. Shortcuts marked \"Anywhere\" work in every app and need Ctrl, Alt or Shift.", 640));
        var conflicts = Theme.Note("", 640);
        conflicts.ForeColor = Theme.Danger;
        var rows = new List<(ShortcutDef Def, HotkeyBox Box, Label Status)>();

        void Refresh()
        {
            foreach (var (d, box, status) in rows)
            {
                box.Spec = Shortcuts.Get(S, d.Id);
                status.Text = d.Global ? _host.ApplyHotkey(d.Id) : d.Where;
                status.ForeColor = d.Global && !status.Text.StartsWith("Works") && !status.Text.StartsWith("Off") ? Theme.Danger : Theme.Secondary;
            }
            var c = Shortcuts.Conflicts(S);
            conflicts.Text = c.Count == 0 ? "" : "Clash: " + string.Join("; ", c.Select(x => $"{x.A.Label} and {x.B.Label} both use {K(x.A.Id)}"));
            conflicts.Visible = c.Count > 0;
            RefreshShortcutHints();
        }

        foreach (var d in Shortcuts.All)
        {
            var label = new Label { Text = d.Label, AutoSize = false, Width = LogicalToDeviceUnits(250), Height = 32, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(2, 2, 8, 2), BackColor = Color.Transparent };
            var box = new HotkeyBox(d.Id);
            var off = PillButton.Icon("\uE711", "Turn off", _tips, ButtonKind.Plain);
            var reset = PillButton.Icon("\uE777", $"Default: {Shortcuts.Display(d.Default, d.Id)}", _tips, ButtonKind.Plain);
            var status = Theme.Note("", 220);
            status.Margin = new Padding(6, 9, 0, 0);
            var id = d.Id;
            box.Recorded += spec => { Shortcuts.Set(S, id, spec); Refresh(); SettingsChanged(); };
            off.Click += (_, _) => { Shortcuts.Set(S, id, ""); Refresh(); SettingsChanged(); };
            reset.Click += (_, _) => { Shortcuts.Set(S, id, Shortcuts.Def(id).Default); Refresh(); SettingsChanged(); };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, 1, 0, 1) };
            row.Controls.AddRange(new Control[] { label, box, off, reset, status });
            f.Controls.Add(row);
            rows.Add((d, box, status));
        }
        var resetAll = new PillButton("Reset all to defaults");
        resetAll.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Put every shortcut back to its default?", AppInfo.Name, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Shortcuts.ResetAll(S); Refresh(); SettingsChanged();
        };
        f.Controls.Add(conflicts);
        f.Controls.Add(resetAll);
        Load += (_, _) => Refresh();
        return f;
    }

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
        var startup = Startup.IsMachineWide
            ? new ToggleSwitch("Start with Windows (set for all users by the installer)") { Checked = true, Enabled = false }
            : new ToggleSwitch("Start with Windows") { Checked = Startup.IsEnabled };
        var encrypt = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, FlatStyle = FlatStyle.Flat, Font = Theme.Body };
        encrypt.Items.AddRange(new object[] { "Nothing (plain file)", "My Windows account", "A master password" });
        encrypt.SelectedIndex = (int)_host.Encryption;
        var changePw = new PillButton("Change password…") { Visible = _host.Encryption == Encryption.MasterPassword };
        var encryptNote = Theme.Note("", 640);
        void EncNote() => encryptNote.Text = _host.Encryption switch
        {
            Encryption.WindowsAccount => "Only your Windows account on this PC can open your snippets and backups. Nothing to remember, but they can't be opened on another PC.",
            Encryption.MasterPassword => "Your snippets, backups and saved clipboard are locked with your password (AES-256). You type it when Abbrevo starts. Works on any PC, but a forgotten password can't be recovered. Backups made earlier keep the protection they had.",
            _ => "Your snippets are saved as a plain file in your Windows profile. Choose a protection if they hold anything private.",
        };
        EncNote();
        bool switching = false;
        encrypt.SelectedIndexChanged += (_, _) =>
        {
            if (switching) return;
            var want = (Encryption)encrypt.SelectedIndex;
            if (!_host.SetEncryption(want, this)) { switching = true; encrypt.SelectedIndex = (int)_host.Encryption; switching = false; }
            changePw.Visible = _host.Encryption == Encryption.MasterPassword;
            EncNote();
        };
        changePw.Click += (_, _) => { if (_host.ChangePassword(this)) MessageBox.Show(this, "Master password changed. Backups made before now still open with the old password.", AppInfo.Name); };
        var excluded = new InputBox(placeholder: "e.g. KeePass, 1Password") { Width = LogicalToDeviceUnits(600), Text = string.Join(", ", S.ExcludedApps) };
        startup.CheckedChanged += (_, _) => { try { Startup.Set(startup.Checked); } catch (Exception ex) { MessageBox.Show(this, ex.Message, AppInfo.Name); } };
        excluded.Box.TextChanged += (_, _) =>
        {
            S.ExcludedApps = excluded.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            SettingsChanged();
        };
        scroll.Controls.Add(Section("General", startup,
            Theme.Caption("PROTECT MY SNIPPETS WITH"), Row(encrypt, changePw), encryptNote,
            Theme.Caption("DON'T EXPAND OR RECORD CLIPBOARD IN THESE APPS (PROCESS NAMES)"), excluded,
            Theme.Note("Privacy: no network access, no telemetry. Keystrokes live only in a 64-character in-memory buffer and are never written to disk. " +
                       "Windows running as administrator can't be reached unless Abbrevo also runs as administrator.")));

        scroll.Controls.Add(Section("Shortcuts", BuildShortcuts()));

        // Updates
        var autoUpdate = new ToggleSwitch("Check for updates once a week") { Checked = S.AutoUpdate && !Updater.DisabledByPolicy, Enabled = !Updater.DisabledByPolicy };
        autoUpdate.CheckedChanged += (_, _) => { S.AutoUpdate = autoUpdate.Checked; SettingsChanged(); };
        var checkNow = new PillButton("Check now");
        var updateStatus = Theme.Note(Updater.DisabledByPolicy ? "Updates are managed by your administrator."
            : $"You have version {Updater.Current.ToString(3)}." + (S.LastUpdateCheckUtc is { } last ? $" Last checked {Ago(last)}." : ""), 640);
        checkNow.Enabled = !Updater.DisabledByPolicy;
        checkNow.Click += async (_, _) =>
        {
            checkNow.Enabled = false;
            updateStatus.Text = "Checking…";
            updateStatus.Text = await _host.CheckForUpdatesAsync(manual: true);
            checkNow.Enabled = true;
        };
        scroll.Controls.Add(Section("Updates", autoUpdate, Row(checkNow), updateStatus,
            Theme.Note("This is the only time Abbrevo goes online. It asks GitHub for the latest version number, and downloads an update only after you say yes. " +
                       "The installer is checked against its published SHA-256 before it runs. Nothing about you, your snippets or your typing is ever sent.", 640)));

        // Suggestions and team library
        var suggest = new ToggleSwitch("Suggest snippets for sentences I type often") { Checked = S.SuggestSnippets };
        suggest.CheckedChanged += (_, _) => { S.SuggestSnippets = suggest.Checked; SettingsChanged(); };
        var autocorrect = new ToggleSwitch($"Fix common typos ({Autocorrect.List.Count} built in, e.g. teh → the)") { Checked = S.Autocorrect };
        autocorrect.CheckedChanged += (_, _) => { S.Autocorrect = autocorrect.Checked; SettingsChanged(); };
        var complete = new ToggleSwitch("Offer to finish long words I've typed before") { Checked = S.WordComplete };
        complete.CheckedChanged += (_, _) => { S.WordComplete = complete.Checked; SettingsChanged(); };
        var teamPath = new InputBox(placeholder: @"e.g. \\server\share\team-snippets.csv") { Width = LogicalToDeviceUnits(480), Text = S.SharedLibraryPath };
        var teamBrowse = new PillButton("Browse…");
        var teamReload = new PillButton("Reload");
        var teamStatus = Theme.Note(_host.SharedStatus, 640);
        void ApplyTeam() { S.SharedLibraryPath = teamPath.Text.Trim(); _host.Save(); teamStatus.Text = _host.ReloadShared(); RefreshList(); }
        teamPath.Box.Leave += (_, _) => { if (teamPath.Text.Trim() != S.SharedLibraryPath) ApplyTeam(); };
        teamBrowse.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "Snippet files (*.csv;*.txt;*.json)|*.csv;*.txt;*.tsv;*.json|All files|*.*" };
            if (dlg.ShowDialog(this) == DialogResult.OK) { teamPath.Text = dlg.FileName; ApplyTeam(); }
        };
        teamReload.Click += (_, _) => ApplyTeam();
        scroll.Controls.Add(Section("Typing helpers and team library", autocorrect,
            Theme.Note("Corrections keep your capitals and only fire on whole words. To change one, make a snippet with the same abbreviation; yours wins.", 640),
            complete,
            Theme.Note($"After a word of {WordCompleter.MinWord}+ letters has been typed twice, its first letters show the rest in a small hint. " +
                       "Press the accept key (Tab, change it under Shortcuts) to finish it, or keep typing to ignore it.", 640),
            suggest,
            Theme.Note($"When you type the same sentence {PhraseTracker.Threshold} times, Abbrevo offers to save it as a snippet. " +
                       "All three are off by default. What you type is only held in memory while Abbrevo runs; it's never saved or sent anywhere.", 640),
            Theme.Caption("TEAM LIBRARY (READ-ONLY, SHARED FILE)"),
            Row(teamPath, teamBrowse, teamReload), teamStatus,
            Theme.Note("Point everyone at one CSV, TXT or JSON file (for example on a network share). Its snippets show up as \"team\" and are " +
                       "re-read when the file changes. Your own snippet with the same abbreviation wins. Export from ⋯ to make one.", 640)));

        // Typing
        var keyDelay = new NumericUpDown { Minimum = 0, Maximum = AppSettings.MaxKeyDelayMs, Value = S.KeyDelay, Increment = 1, Width = 80, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
        var threshold = new NumericUpDown { Minimum = 0, Maximum = 100000, Value = Math.Clamp(S.ClipboardThreshold, 0, 100000), Width = 90, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
        keyDelay.ValueChanged += (_, _) => { S.KeyDelayMs = (int)keyDelay.Value; SettingsChanged(); };
        threshold.ValueChanged += (_, _) => { S.ClipboardThreshold = (int)threshold.Value; SettingsChanged(); };
        scroll.Controls.Add(Section("Typing",
            Row(new Label { Text = "Typing speed: delay between keys (ms)", AutoSize = true, Margin = new Padding(2, 7, 8, 0) }, keyDelay),
            Theme.Note("Lower = faster, higher = slower (0 to 200 ms, default 4). Raise it if characters go missing or arrive out of order in some apps. Also in the tray menu under Typing speed."),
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
