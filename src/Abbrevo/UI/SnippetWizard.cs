using Abbrevo.Core;

namespace Abbrevo.UI;

/// <summary>Step-by-step snippet builder: type → content (with live preview) → trigger → done.</summary>
internal sealed class SnippetWizard : Form
{
    private enum Kind { Text, DateTime, Clipboard, Template }

    private readonly HashSet<string> _existing;
    private readonly Panel[] _steps;
    private int _step;

    private readonly Label _title = new() { AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont!.FontFamily, 12, FontStyle.Bold), Margin = new Padding(3, 3, 3, 10) };
    private readonly Button _back = new() { Text = "< &Back", AutoSize = true };
    private readonly Button _next = new() { Text = "&Next >", AutoSize = true };
    private readonly Button _cancel = new() { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };

    // Step 1
    private readonly RadioButton _kText = new() { Text = "Plain text  –  a phrase, address, reply you type often", AutoSize = true, Checked = true };
    private readonly RadioButton _kDate = new() { Text = "Date or time  –  today's date or the current time in a format you choose", AutoSize = true };
    private readonly RadioButton _kClip = new() { Text = "Wrap clipboard  –  put text around whatever you've copied", AutoSize = true };
    private readonly RadioButton _kTmpl = new() { Text = "Template  –  multi-line text (email, signature) with the cursor placed for you", AutoSize = true };

    // Step 2
    private readonly TextBox _body = new() { Multiline = true, AcceptsReturn = true, AcceptsTab = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 10), Dock = DockStyle.Fill };
    private readonly Button _insertVar = new() { Text = "Insert variable ▾", AutoSize = true };
    private readonly ComboBox _dateFmt = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private readonly TextBox _prefix = new() { Width = 200, Text = "\"" };
    private readonly TextBox _suffix = new() { Width = 200, Text = "\"" };
    private readonly Label _preview = new() { AutoSize = true, MaximumSize = new Size(560, 0), Font = new Font("Consolas", 10), ForeColor = Color.FromArgb(30, 64, 175) };
    private readonly Panel _bodyHost = new() { Dock = DockStyle.Fill };

    // Step 3
    private readonly TextBox _abbr = new() { Width = 200 };
    private readonly TextBox _desc = new() { Width = 360 };
    private readonly CheckBox _instant = new() { Text = "Expand instantly (don't wait for space/Enter)", AutoSize = true };
    private readonly CheckBox _case = new() { Text = "Case sensitive", AutoSize = true, Checked = true };
    private readonly Label _abbrMsg = new() { AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(3, 6, 3, 3) };

    // Step 4
    private readonly Label _summary = new() { AutoSize = true, MaximumSize = new Size(560, 0) };

    public Snippet? Result { get; private set; }

    public SnippetWizard(IEnumerable<string> existingAbbreviations)
    {
        _existing = new HashSet<string>(existingAbbreviations, StringComparer.Ordinal);
        Text = "New snippet wizard";
        Icon = AppIcon.Create(false, 32);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ClientSize = new Size(LogicalToDeviceUnits(620), LogicalToDeviceUnits(440));
        CancelButton = _cancel;
        AutoScaleMode = AutoScaleMode.Dpi;

        _steps = new[] { StepKind(), StepContent(), StepTrigger(), StepDone() };

        var nav = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        nav.Controls.AddRange(new Control[] { _cancel, _next, _back });
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 8, 16, 8) };
        foreach (var p in _steps) { p.Dock = DockStyle.Fill; p.Visible = false; host.Controls.Add(p); }
        Controls.Add(host);
        Controls.Add(_title);
        _title.Dock = DockStyle.Top; _title.Padding = new Padding(16, 12, 0, 4);
        Controls.Add(nav);

        _back.Click += (_, _) => Go(_step - 1);
        _next.Click += (_, _) => Next();
        _insertVar.Click += (_, _) => VariableMenu.Create(_body).Show(_insertVar, new Point(0, _insertVar.Height));
        foreach (var c in new Control[] { _body, _prefix, _suffix }) c.TextChanged += (_, _) => UpdatePreview();
        _dateFmt.SelectedIndexChanged += (_, _) => UpdatePreview();
        _abbr.TextChanged += (_, _) => ValidateAbbr();

        Go(0);
    }

    private Kind SelectedKind => _kDate.Checked ? Kind.DateTime : _kClip.Checked ? Kind.Clipboard : _kTmpl.Checked ? Kind.Template : Kind.Text;

    private static FlowLayoutPanel Column() => new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    private static Label Hint(string t) => new() { Text = t, AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 3, 3, 10) };

    private Panel StepKind()
    {
        var c = Column();
        c.Controls.Add(Hint("Pick what this snippet should produce. You can change everything later in the editor."));
        foreach (var r in new[] { _kText, _kDate, _kClip, _kTmpl }) { r.Margin = new Padding(3, 4, 3, 4); c.Controls.Add(r); }
        return c;
    }

    private Panel StepContent()
    {
        var now = DateTime.Now;
        foreach (var f in new[] { "yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy", "d MMMM yyyy", "dddd, d MMMM yyyy", "HH:mm", "h:mm tt", "yyyy-MM-dd HH:mm" })
            _dateFmt.Items.Add(new FormatItem(f, now.ToString(f)));
        _dateFmt.SelectedIndex = 0;

        var t = new TableLayoutPanel { ColumnCount = 1, RowCount = 3 };
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(_bodyHost, 0, 0);
        var pv = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Dock = DockStyle.Fill };
        pv.Controls.Add(new Label { Text = "Preview:", AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 8, 3, 0) });
        pv.Controls.Add(_preview);
        t.Controls.Add(pv, 0, 1);
        return t;
    }

    private void BuildContentFor(Kind k)
    {
        _bodyHost.Controls.Clear();
        switch (k)
        {
            case Kind.DateTime:
            {
                var c = Column(); c.Dock = DockStyle.Fill;
                c.Controls.Add(Hint("Choose a format. The value is filled in at the moment you type the abbreviation."));
                c.Controls.Add(_dateFmt);
                _bodyHost.Controls.Add(c);
                break;
            }
            case Kind.Clipboard:
            {
                var c = Column(); c.Dock = DockStyle.Fill;
                c.Controls.Add(Hint("Text to put before and after the copied text. Example: quotes, brackets, a markdown link."));
                c.Controls.Add(new Label { Text = "Before", AutoSize = true }); c.Controls.Add(_prefix);
                c.Controls.Add(new Label { Text = "After", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }); c.Controls.Add(_suffix);
                _bodyHost.Controls.Add(c);
                break;
            }
            default:
            {
                if (_body.TextLength == 0 && k == Kind.Template)
                    _body.Text = "Hi {cursor},\r\n\r\n\r\nKind regards,\r\nYour name";
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.Controls.Add(Hint(k == Kind.Template
                    ? "Write the template. Put {cursor} where typing should continue."
                    : "Type the text to insert. Use Insert variable for dates, clipboard, etc."), 0, 0);
                t.Controls.Add(_body, 0, 1);
                t.Controls.Add(_insertVar, 0, 2);
                _bodyHost.Controls.Add(t);
                break;
            }
        }
        UpdatePreview();
    }

    private Panel StepTrigger()
    {
        var c = Column();
        c.Controls.Add(Hint("The abbreviation is what you type to expand the snippet. " +
                            "Tip: start it with ; or , (like ;addr) so it never fires inside normal words."));
        c.Controls.Add(new Label { Text = "Abbreviation", AutoSize = true }); c.Controls.Add(_abbr);
        c.Controls.Add(_abbrMsg);
        c.Controls.Add(new Label { Text = "Description (optional)", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }); c.Controls.Add(_desc);
        _instant.Margin = new Padding(3, 12, 3, 3);
        c.Controls.Add(_instant);
        c.Controls.Add(_case);
        return c;
    }

    private Panel StepDone()
    {
        var c = Column();
        c.Controls.Add(_summary);
        return c;
    }

    private string BuildText() => SelectedKind switch
    {
        Kind.DateTime => "{date:" + ((FormatItem)_dateFmt.SelectedItem!).Format + "}",
        Kind.Clipboard => Escape(_prefix.Text) + "{clipboard}" + Escape(_suffix.Text),
        _ => _body.Text.ReplaceLineEndings("\n"),
    };

    private static string Escape(string s) => s.Replace("{", "{{");

    private void UpdatePreview()
    {
        var r = VariableEngine.Expand(BuildText(), () => "(copied text)", DateTime.Now);
        string text = r.Text;
        if (r.CursorLeft > 0) text = text.Insert(text.Length - r.CursorLeft, "│"); // approx. caret (LF = one step)
        _preview.Text = text.Length == 0 ? "(empty)" : text.Replace("\t", "    ");
    }

    private bool ValidateAbbr()
    {
        string a = _abbr.Text.Trim();
        string? err = a.Length == 0 ? "Enter an abbreviation."
            : a.Any(char.IsWhiteSpace) ? "No spaces allowed."
            : _existing.Contains(a) ? $"\"{a}\" is already used by another snippet."
            : null;
        if (err != null) { _abbrMsg.ForeColor = Color.Firebrick; _abbrMsg.Text = err; return false; }
        bool plainWord = a.All(char.IsLetter) && a.Length <= 4;
        _abbrMsg.ForeColor = plainWord ? Color.DarkOrange : Color.SeaGreen;
        _abbrMsg.Text = plainWord ? "OK, but short plain words may expand when you don't want them to." : "Looks good.";
        return true;
    }

    private void Next()
    {
        if (_step == 1 && BuildText().Length == 0) { MessageBox.Show(this, "The snippet text is empty.", Text); return; }
        if (_step == 2 && !ValidateAbbr()) { _abbr.Focus(); return; }
        if (_step == 3) { Finish(); return; }
        Go(_step + 1);
    }

    private void Go(int step)
    {
        _step = Math.Clamp(step, 0, _steps.Length - 1);
        for (int i = 0; i < _steps.Length; i++) _steps[i].Visible = i == _step;
        _title.Text = _step switch
        {
            0 => "1 of 4 · What kind of snippet?",
            1 => "2 of 4 · What should it insert?",
            2 => "3 of 4 · How do you trigger it?",
            _ => "4 of 4 · Ready",
        };
        if (_step == 1) BuildContentFor(SelectedKind);
        if (_step == 2)
        {
            if (_desc.TextLength == 0) _desc.Text = SelectedKind switch { Kind.DateTime => "Date/time", Kind.Clipboard => "Wrap clipboard", Kind.Template => "Template", _ => "" };
            _instant.Checked = _abbr.Text.StartsWith(';') || _instant.Checked;
            ValidateAbbr();
            BeginInvoke(() => _abbr.Focus());
        }
        if (_step == 3)
        {
            var how = _instant.Checked ? $"as soon as you type  {_abbr.Text.Trim()}" : $"when you type  {_abbr.Text.Trim()}  then space, Enter or punctuation";
            _summary.Text = $"Expands {how}\n\nInserts:\n{_preview.Text}\n\nClick Finish to save.";
        }
        _back.Enabled = _step > 0;
        _next.Text = _step == 3 ? "&Finish" : "&Next >";
        AcceptButton = _step == 1 && SelectedKind is Kind.Text or Kind.Template ? null : _next; // Enter = new line in the text box
    }

    private void Finish()
    {
        Result = new Snippet
        {
            Abbreviation = _abbr.Text.Trim(),
            Description = _desc.Text.Trim(),
            Text = BuildText(),
            Instant = _instant.Checked,
            CaseSensitive = _case.Checked,
        };
        DialogResult = DialogResult.OK;
        Close();
    }

    private sealed record FormatItem(string Format, string Sample)
    {
        public override string ToString() => $"{Sample}      ({Format})";
    }
}
