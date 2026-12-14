using Abbrevo.Core;

namespace Abbrevo.UI;

internal static class KeySpec
{
    private static bool IsModifier(Keys k) => k is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin
        or Keys.LControlKey or Keys.RControlKey or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu;

    private static string Mods(KeyEventArgs e) =>
        string.Join("+", new[] { e.Control ? "Ctrl" : null, e.Alt ? "Alt" : null, e.Shift ? "Shift" : null }.Where(x => x != null));

    /// <summary>Spec for a key press, or null while only modifiers are held.</summary>
    public static string? From(KeyEventArgs e)
    {
        if (IsModifier(e.KeyCode)) return null;
        var m = Mods(e);
        return Shortcuts.Normalize(m.Length > 0 ? m + "+" + e.KeyCode : e.KeyCode.ToString());
    }

    public static bool Is(KeyEventArgs e, AppSettings s, string id)
    {
        var spec = Shortcuts.Get(s, id);
        return spec.Length > 0 && string.Equals(From(e), spec, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Quick paste: the configured modifiers plus 1–9 (top row or keypad). Returns 0–8, or -1.</summary>
    public static int QuickPasteIndex(KeyEventArgs e, AppSettings s)
    {
        var mods = Shortcuts.Get(s, Shortcuts.QuickPaste);
        if (mods.Length == 0 || !string.Equals(Mods(e), Shortcuts.Normalize(mods), StringComparison.OrdinalIgnoreCase)) return -1;
        if (e.KeyCode is >= Keys.D1 and <= Keys.D9) return e.KeyCode - Keys.D1;
        if (e.KeyCode is >= Keys.NumPad1 and <= Keys.NumPad9) return e.KeyCode - Keys.NumPad1;
        return -1;
    }
}

/// <summary>Click, then press the keys to record a shortcut. Esc cancels.</summary>
internal sealed class HotkeyBox : Card
{
    private readonly Label _text = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Body, BackColor = Color.Transparent, Cursor = Cursors.Hand };
    private string _spec = "";
    private bool _recording;
    private readonly string _id;
    private readonly bool _modifiersOnly;

    /// <summary>Raised with the new spec after a recording finishes.</summary>
    public event Action<string>? Recorded;

    public HotkeyBox(string id)
    {
        _id = id;
        _modifiersOnly = id == Shortcuts.QuickPaste;
        Radius = 8; Padding = new Padding(10, 0, 10, 0); Height = 32; Width = 200;
        Margin = new Padding(0, 2, 6, 2);
        TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
        Controls.Add(_text);
        Cursor = Cursors.Hand;
        _text.Click += (_, _) => Focus();
        Click += (_, _) => Focus();
        UpdateText();
    }

    public string Spec { get => _spec; set { _spec = value ?? ""; UpdateText(); } }

    private void UpdateText()
    {
        _text.ForeColor = _recording ? Theme.Accent : Theme.Text;
        _text.Text = _recording ? (_modifiersOnly ? "Hold modifiers, press 1…" : "Press the keys…") : Shortcuts.Display(_spec, _id);
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) { _recording = true; UpdateText(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { _recording = false; UpdateText(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys keyData) => true; // capture Tab, arrows, Enter too

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = e.SuppressKeyPress = true;
        if (e.KeyCode == Keys.Escape && e.Modifiers == Keys.None) { Parent?.SelectNextControl(this, true, true, true, true); return; }
        var spec = KeySpec.From(e);
        if (spec == null) return; // still holding modifiers
        if (_modifiersOnly)
        {
            var mods = Shortcuts.Normalize(string.Join("+", spec.Split('+').SkipLast(1)));
            if (mods.Length == 0) return;
            spec = mods;
        }
        _spec = spec;
        _recording = false;
        UpdateText();
        Recorded?.Invoke(_spec);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!_recording) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), Radius);
        using var p = new Pen(Theme.Accent, 2);
        e.Graphics.DrawPath(p, path);
    }
}
