using Abbrevo.Core;
using Abbrevo.Win;

namespace Abbrevo.UI;

/// <summary>Borderless rounded pop-up with a shadow, closed by Esc or clicking elsewhere.</summary>
internal class PopupForm : Form
{
    public PopupForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        StartPosition = FormStartPosition.Manual;
        Theme.ApplyWindow(this);
        BackColor = Theme.Card;
        Padding = new Padding(10);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; /* CS_DROPSHADOW */ return cp; }
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }
}

/// <summary>Pick one of several snippets that share an abbreviation (or confirm one). 1–9 or Enter picks, Esc cancels.</summary>
internal sealed class SnippetChooser : PopupForm
{
    private readonly RichList _list = new() { Dock = DockStyle.Fill, ItemHeight = 46 };
    public Snippet? Chosen { get; private set; }

    public SnippetChooser(IReadOnlyList<Snippet> options, bool confirmOnly)
    {
        var title = Theme.Note(confirmOnly ? "Expand this snippet?  Enter = yes · Esc = no" : "Choose a snippet  (1–9 or Enter · Esc cancels)", 380);
        title.Dock = DockStyle.Top;
        _list.Primary = o => ((Snippet)o).Description.Length > 0 ? ((Snippet)o).Description : ((Snippet)o).Abbreviation;
        _list.Secondary = o => Preview(((Snippet)o).Text);
        _list.Badge = o => { int i = _list.Items.IndexOf(o); return i < 9 && !confirmOnly ? (i + 1).ToString() : ""; };
        foreach (var s in options) _list.Items.Add(s);
        _list.SelectedIndex = 0;
        Controls.Add(_list);
        Controls.Add(title);
        Size = new Size(LogicalToDeviceUnits(420), Math.Min(LogicalToDeviceUnits(360), 46 * options.Count + 60));
        _list.Click += (_, _) => Pick();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { Pick(); e.Handled = true; }
            else if (!confirmOnly && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9 && e.KeyCode - Keys.D1 < _list.Items.Count)
            { _list.SelectedIndex = e.KeyCode - Keys.D1; Pick(); e.Handled = true; }
        };
        Deactivate += (_, _) => { if (DialogResult == DialogResult.None) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    internal static string Preview(string t)
    {
        var s = t.ReplaceLineEndings(" ⏎ ").Trim();
        return s.Length > 140 ? s[..140] + "…" : s;
    }

    private void Pick()
    {
        Chosen = _list.SelectedItem as Snippet;
        DialogResult = Chosen != null ? DialogResult.OK : DialogResult.Cancel;
        Close();
    }
}

/// <summary>Fill-in form shown before a snippet with {input:…}/{choice:…}/… fields is inserted.</summary>
internal sealed class FillInForm : Form
{
    private readonly List<(FormField Field, Func<string> Value)> _getters = new();
    public Dictionary<string, string> Answers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public FillInForm(string title, IReadOnlyList<FormField> fields)
    {
        Text = title.Length > 0 ? title : "Fill in";
        Icon = AppIcon.Create(false, 32);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        Theme.ApplyWindow(this);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var card = new Card { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(12) };
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent };
        Control? first = null;
        int w = LogicalToDeviceUnits(360);
        foreach (var field in fields)
        {
            Control input;
            Func<string> get;
            switch (field.Kind)
            {
                case FieldKind.Choice:
                    var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = w, Font = Theme.Body, FlatStyle = FlatStyle.Flat };
                    cb.Items.AddRange(field.Options.Cast<object>().ToArray());
                    if (cb.Items.Count > 0) cb.SelectedIndex = 0;
                    input = cb; get = () => cb.SelectedItem as string ?? "";
                    break;
                case FieldKind.Check:
                    var t = new ToggleSwitch(field.Label);
                    input = t; get = () => t.Checked ? field.Default : "";
                    break;
                case FieldKind.PickDate:
                    var dp = new DateTimePicker { Width = w, Font = Theme.Body, Format = DateTimePickerFormat.Long };
                    input = dp; get = () => { try { return dp.Value.ToString(field.Default); } catch (FormatException) { return dp.Value.ToShortDateString(); } };
                    break;
                case FieldKind.Text:
                    var mb = new InputBox(multiline: true) { Width = w, Height = LogicalToDeviceUnits(90), Text = field.Default };
                    mb.Box.Font = Theme.Body;
                    input = mb; get = () => mb.Text.ReplaceLineEndings("\n");
                    break;
                default:
                    var ib = new InputBox { Width = w, Text = field.Default };
                    input = ib; get = () => ib.Text;
                    break;
            }
            if (field.Kind != FieldKind.Check) f.Controls.Add(Theme.Caption(field.Label.ToUpperInvariant()));
            f.Controls.Add(input);
            first ??= input is InputBox ib2 ? ib2.Box : input;
            _getters.Add((field, get));
        }
        var ok = new PillButton("Insert", ButtonKind.Primary);
        var cancel = new PillButton("Cancel");
        ok.Click += (_, _) => { foreach (var (fl, g) in _getters) Answers[fl.Label] = g(); DialogResult = DialogResult.OK; Close(); };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Width = w, BackColor = Color.Transparent, Margin = new Padding(0, 12, 0, 0) };
        buttons.Controls.Add(ok); buttons.Controls.Add(cancel);
        f.Controls.Add(buttons);
        card.Controls.Add(f);
        Controls.Add(card);
        AcceptButton = fields.Any(x => x.Kind == FieldKind.Text) ? null : ok;
        CancelButton = cancel;
        Shown += (_, _) => { Activate(); first?.Focus(); };
    }
}

/// <summary>Hotkey menu: search all snippets that work in the current app and insert one.</summary>
internal sealed class SnippetMenu : PopupForm
{
    private readonly InputBox _search = new(placeholder: "Search snippets");
    private readonly RichList _list = new() { Dock = DockStyle.Fill, ItemHeight = 46 };
    private IReadOnlyList<Snippet> _all = Array.Empty<Snippet>();
    public Snippet? Chosen { get; private set; }

    public SnippetMenu()
    {
        Size = new Size(LogicalToDeviceUnits(480), LogicalToDeviceUnits(440));
        _list.Primary = o => { var s = (Snippet)o; return s.Description.Length > 0 ? $"{s.Abbreviation}  ·  {s.Description}" : s.Abbreviation; };
        _list.Secondary = o => { var s = (Snippet)o; return (s.Folder.Length > 0 ? s.Folder + " · " : "") + SnippetChooser.Preview(s.Text); };
        var hint = Theme.Note("Type to search · Enter inserts · Esc closes", 420);
        hint.Dock = DockStyle.Bottom; hint.Padding = new Padding(4, 6, 0, 0);
        _search.Dock = DockStyle.Top;
        Controls.Add(_list);
        Controls.Add(_search);
        Controls.Add(hint);
        _search.Box.TextChanged += (_, _) => Fill();
        _list.Click += (_, _) => Pick();
        KeyDown += (_, e) =>
        {
            switch (e.KeyCode)
            {
                case Keys.Enter: Pick(); break;
                case Keys.Down when _list.Items.Count > 0: _list.SelectedIndex = Math.Min(_list.Items.Count - 1, _list.SelectedIndex + 1); break;
                case Keys.Up when _list.Items.Count > 0: _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1); break;
                default: return;
            }
            e.Handled = e.SuppressKeyPress = true;
        };
        Deactivate += (_, _) => { if (DialogResult == DialogResult.None) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    public void SetSnippets(IReadOnlyList<Snippet> snippets)
    {
        _all = snippets;
        Fill();
        Shown += (_, _) => _search.Box.Focus();
    }

    private void Fill()
    {
        var q = _search.Text.Trim();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var s in _all.Where(s => q.Length == 0 || s.Abbreviation.Contains(q, StringComparison.OrdinalIgnoreCase)
                                         || s.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                                         || s.Folder.Contains(q, StringComparison.OrdinalIgnoreCase)
                                         || s.Text.Contains(q, StringComparison.OrdinalIgnoreCase))
                               .OrderBy(s => s.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Abbreviation, StringComparer.OrdinalIgnoreCase))
            _list.Items.Add(s);
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        _list.EndUpdate();
    }

    private void Pick()
    {
        Chosen = _list.SelectedItem as Snippet;
        DialogResult = Chosen != null ? DialogResult.OK : DialogResult.Cancel;
        Close();
    }
}
