using System.Runtime.InteropServices;
using Abbrevo.Core;
using Abbrevo.Win;

namespace Abbrevo.UI;

/// <summary>
/// Pop-up opened by the hotkey: search, pick, paste into the app you were using.
/// Enter pastes · Ctrl+1–9 pastes that item · Ctrl+P pins · Ctrl+Delete removes · Esc closes.
/// </summary>
internal sealed class ClipboardPicker : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

    private readonly ClipboardHistory _clips;
    private readonly InputBox _search = new(placeholder: "Search clipboard");
    private readonly RichList _list = new() { Dock = DockStyle.Fill, MonoPrimary = true, ItemHeight = 46 };
    private IntPtr _target;

    public ClipboardPicker(ClipboardHistory clips)
    {
        _clips = clips;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(LogicalToDeviceUnits(460), LogicalToDeviceUnits(420));
        Theme.ApplyWindow(this);
        BackColor = Theme.Card;
        Padding = new Padding(10);

        _list.Primary = o => Flatten(((ClipEntry)o).Text);
        _list.Secondary = o => { var e = (ClipEntry)o; return (e.App.Length > 0 ? e.App + " · " : "") + ManagerForm.Ago(e.CopiedUtc); };
        _list.Badge = o =>
        {
            int i = _list.Items.IndexOf(o);
            var pin = ((ClipEntry)o).Pinned ? "pinned  " : "";
            return pin + (i < 9 ? $"Ctrl+{i + 1}" : "");
        };
        _list.Click += (_, _) => PasteSelected();

        var hint = Theme.Note("Enter paste · Ctrl+1–9 quick paste · Ctrl+P pin · Ctrl+Del remove · Esc close");
        hint.Dock = DockStyle.Bottom; hint.Padding = new Padding(4, 6, 0, 0);
        _search.Dock = DockStyle.Top;
        Controls.Add(_list);
        Controls.Add(_search);
        Controls.Add(hint);

        _search.Box.TextChanged += (_, _) => Fill();
        _search.Box.KeyDown += OnKey;
        _list.KeyDown += OnKey;
        Deactivate += (_, _) => Hide();
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; /* CS_DROPSHADOW */ return cp; }
    }

    private static string Flatten(string s)
    {
        var t = s.ReplaceLineEndings(" ⏎ ").Trim();
        return t.Length > 200 ? t[..200] : t;
    }

    public void Popup()
    {
        _target = GetForegroundWindow();
        _search.Text = "";
        Fill();
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        var p = Cursor.Position;
        Location = new Point(Math.Clamp(p.X - Width / 2, screen.Left, screen.Right - Width), Math.Clamp(p.Y - 40, screen.Top, screen.Bottom - Height));
        Show();
        Activate();
        _search.Box.Focus();
    }

    private void Fill()
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var e in _clips.Search(_search.Text)) _list.Items.Add(e);
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        _list.EndUpdate();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Escape: Hide(); break;
            case Keys.Enter: PasteSelected(); break;
            case Keys.Down when _list.Items.Count > 0: _list.SelectedIndex = Math.Min(_list.Items.Count - 1, _list.SelectedIndex + 1); break;
            case Keys.Up when _list.Items.Count > 0: _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1); break;
            case >= Keys.D1 and <= Keys.D9 when e.Control:
                int i = e.KeyCode - Keys.D1;
                if (i < _list.Items.Count) { _list.SelectedIndex = i; PasteSelected(); }
                break;
            case Keys.P when e.Control:
                if (_list.SelectedItem is ClipEntry c) { _clips.TogglePin(c); _list.Invalidate(); }
                break;
            case Keys.Delete when e.Control:
                if (_list.SelectedItem is ClipEntry d) { int at = _list.SelectedIndex; _clips.Remove(d); Fill(); if (_list.Items.Count > 0) _list.SelectedIndex = Math.Min(at, _list.Items.Count - 1); }
                break;
            default: return;
        }
        e.Handled = e.SuppressKeyPress = true;
    }

    private void PasteSelected()
    {
        if (_list.SelectedItem is not ClipEntry c) return;
        Hide();
        try { Clipboard.SetText(c.Text); } catch { return; }
        if (_target != IntPtr.Zero) SetForegroundWindow(_target);
        Thread.Sleep(60); // let focus settle in the target before pasting
        TextSender.Paste();
    }
}
