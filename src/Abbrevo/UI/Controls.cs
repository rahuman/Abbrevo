using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Abbrevo.UI;

internal enum ButtonKind { Primary, Secondary, Danger, Plain }

/// <summary>Pill-shaped button.</summary>
internal sealed class PillButton : Button
{
    private bool _hover, _down;
    public ButtonKind Kind { get; set; } = ButtonKind.Secondary;

    public PillButton(string text, ButtonKind kind = ButtonKind.Secondary)
    {
        Text = text; Kind = kind;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Font = Theme.Body;
        Cursor = Cursors.Hand;
        Padding = new Padding(14, 0, 14, 0);
        Height = 32; AutoSize = false;
        Margin = new Padding(4);
        UpdateWidth();
    }

    private static Font? _iconFont;
    /// <summary>Icon font built into Windows 11 (Fluent) or 10 (MDL2).</summary>
    public static Font IconFont => _iconFont ??= new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" }
        .Select(n => new Font(n, 11f)).FirstOrDefault(f => f.Name == f.OriginalFontName) ?? new Font("Segoe UI Symbol", 11f);

    /// <summary>Round icon-only button; the tooltip and screen-reader name carry the label.</summary>
    public static PillButton Icon(string glyph, string label, ToolTip tips, ButtonKind kind = ButtonKind.Secondary)
    {
        var b = new PillButton(glyph, kind) { Font = IconFont, Padding = Padding.Empty, AccessibleName = label };
        b.Width = b.Height;
        tips.SetToolTip(b, label);
        return b;
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); UpdateWidth(); }
    private void UpdateWidth() { if (Padding == Padding.Empty) return; Width = TextRenderer.MeasureText(Text.Replace("&", ""), Font).Width + Padding.Horizontal + 6; }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.BackOf(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        (Color fill, Color fg, Color? border) = Kind switch
        {
            ButtonKind.Primary => (Theme.Accent, Color.White, (Color?)null),
            ButtonKind.Danger => (Color.White, Theme.Danger, Theme.Border),
            ButtonKind.Plain => (_hover ? Theme.Hover : Theme.BackOf(this), Theme.Accent, null),
            _ => (Color.White, Theme.Text, Theme.Border),
        };
        if (!Enabled) { fill = Theme.Hover; fg = Theme.Secondary; }
        else if (_down) fill = ControlPaint.Dark(fill, 0.05f);
        else if (_hover && Kind != ButtonKind.Plain) fill = Kind == ButtonKind.Primary ? ControlPaint.Light(fill, 0.15f) : Theme.Hover;
        using (var path = Theme.Rounded(r, Height / 2f))
        {
            using var b = new SolidBrush(fill);
            g.FillPath(b, path);
            if (border is Color bc) { using var p = new Pen(bc); g.DrawPath(p, path); }
        }
        if (Focused && ShowFocusCues)
        {
            using var path = Theme.Rounded(new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), Height / 2f - 1);
            using var p = new Pen(Color.FromArgb(120, Theme.Accent), 2);
            g.DrawPath(p, path);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>iOS-style on/off switch with a label.</summary>
internal sealed class ToggleSwitch : CheckBox
{
    public ToggleSwitch(string text = "")
    {
        Text = text;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Font = Theme.Body; Cursor = Cursors.Hand; AutoSize = false;
        Height = 28; Margin = new Padding(2, 4, 16, 4);
        Width = 50 + (text.Length > 0 ? TextRenderer.MeasureText(text, Font).Width + 8 : 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.BackOf(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = new RectangleF(1, (Height - 22) / 2f, 40, 22);
        using (var path = Theme.Rounded(track, 11))
        using (var b = new SolidBrush(Enabled ? (Checked ? Theme.Accent : Theme.Track) : Theme.Hover))
            g.FillPath(b, path);
        float x = Checked ? track.Right - 20 : track.X + 2;
        using (var shadow = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillEllipse(shadow, x, track.Y + 3, 18, 18);
        g.FillEllipse(Brushes.White, x, track.Y + 2, 18, 18);
        if (Focused && ShowFocusCues) { using var p = new Pen(Color.FromArgb(120, Theme.Accent), 2); using var fp = Theme.Rounded(RectangleF.Inflate(track, 2, 2), 13); g.DrawPath(p, fp); }
        if (Text.Length > 0)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(50, 0, Width - 50, Height), Enabled ? Theme.Text : Theme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

/// <summary>White rounded card with a hairline border.</summary>
internal class Card : Panel
{
    public int Radius { get; set; } = 12;
    public Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        Padding = new Padding(16);
        Margin = new Padding(8);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.BackOf(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius);
        using var b = new SolidBrush(BackColor);
        g.FillPath(b, path);
        using var p = new Pen(Theme.Border);
        g.DrawPath(p, path);
    }
}

/// <summary>Borderless TextBox inside a rounded field with an accent focus ring.</summary>
internal sealed class InputBox : Card
{
    public TextBox Box { get; }

    public InputBox(bool multiline = false, string placeholder = "")
    {
        Radius = 8; Margin = new Padding(0, 2, 0, 6);
        Padding = multiline ? new Padding(10, 8, 6, 6) : new Padding(10, 7, 10, 5);
        Box = new TextBox
        {
            BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, Font = multiline ? Theme.Mono : Theme.Body,
            BackColor = Theme.Card, ForeColor = Theme.Text, PlaceholderText = placeholder,
            Multiline = multiline, AcceptsReturn = multiline, AcceptsTab = multiline, WordWrap = true,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
        };
        Controls.Add(Box);
        Height = multiline ? 160 : 32;
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Cursor = Cursors.IBeam;
        Click += (_, _) => Box.Focus();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => Box.Text; set => Box.Text = value ?? ""; }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!Box.Focused) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), Radius);
        using var p = new Pen(Theme.Accent, 2);
        e.Graphics.DrawPath(p, path);
    }
}

/// <summary>Segmented control (like a tab bar), e.g. Snippets | Clipboard | Settings.</summary>
internal sealed class Segmented : Control
{
    private readonly string[] _items;
    private int _selected, _hover = -1;
    public event Action<int>? SelectedChanged;

    public Segmented(params string[] items)
    {
        _items = items;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Font = Theme.Body; Height = 34; Cursor = Cursors.Hand; TabStop = true;
        Width = items.Sum(i => TextRenderer.MeasureText(i, Theme.BodyBold).Width + 36) + 8;
    }

    public int SelectedIndex
    {
        get => _selected;
        set { if (value == _selected || value < 0 || value >= _items.Length) return; _selected = value; Invalidate(); SelectedChanged?.Invoke(value); }
    }

    private RectangleF Segment(int i)
    {
        float w = (Width - 8f) / _items.Length;
        return new RectangleF(4 + i * w, 4, w, Height - 8);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Enumerable.Range(0, _items.Length).FirstOrDefault(i => Segment(i).Contains(e.Location), -1);
        if (h != _hover) { _hover = h; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        for (int i = 0; i < _items.Length; i++) if (Segment(i).Contains(e.Location)) SelectedIndex = i;
    }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left) SelectedIndex = Math.Max(0, _selected - 1);
        if (e.KeyCode == Keys.Right) SelectedIndex = Math.Min(_items.Length - 1, _selected + 1);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.BackOf(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = Theme.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), 10))
        using (var b = new SolidBrush(Color.FromArgb(232, 232, 237)))
            g.FillPath(b, bg);
        for (int i = 0; i < _items.Length; i++)
        {
            var r = Segment(i);
            if (i == _selected)
            {
                using var shadow = Theme.Rounded(new RectangleF(r.X, r.Y + 1, r.Width, r.Height), 8);
                using var sb = new SolidBrush(Color.FromArgb(25, 0, 0, 0));
                g.FillPath(sb, shadow);
                using var path = Theme.Rounded(r, 8);
                g.FillPath(Brushes.White, path);
                if (Focused && ShowFocusCues) { using var p = new Pen(Color.FromArgb(120, Theme.Accent), 2); g.DrawPath(p, path); }
            }
            else if (i == _hover)
            {
                using var path = Theme.Rounded(r, 8);
                using var hb = new SolidBrush(Color.FromArgb(240, 240, 243));
                g.FillPath(hb, path);
            }
            TextRenderer.DrawText(g, _items[i], i == _selected ? Theme.BodyBold : Theme.Body, Rectangle.Round(r),
                i == _selected ? Theme.Text : Theme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

/// <summary>Owner-drawn list with rounded selection, two lines per row and an optional toggle on the right.</summary>
internal sealed class RichList : ListBox
{
    public Func<object, string> Primary { get; set; } = o => o.ToString() ?? "";
    public Func<object, string> Secondary { get; set; } = _ => "";
    public Func<object, bool>? Toggle { get; set; }        // when set, a switch is drawn on the right
    public Func<object, bool> Dimmed { get; set; } = _ => false;
    public Func<object, string> Badge { get; set; } = _ => "";
    public event Action<object>? ToggleClicked;
    public bool MonoPrimary { get; set; }

    public RichList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 50;
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Card;
        IntegralHeight = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
    }

    private Rectangle ToggleRect(Rectangle bounds) => new(bounds.Right - 54, bounds.Y + (bounds.Height - 22) / 2, 40, 22);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int i = IndexFromPoint(e.Location);
        if (Toggle != null && i >= 0 && ToggleRect(GetItemRectangle(i)).Contains(e.Location))
        {
            ToggleClicked?.Invoke(Items[i]);
            Invalidate(GetItemRectangle(i));
            return; // don't change selection when flipping a switch
        }
        base.OnMouseDown(e);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, e.Bounds);
        var item = Items[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var r = new RectangleF(e.Bounds.X + 4, e.Bounds.Y + 2, e.Bounds.Width - 8, e.Bounds.Height - 4);
        if (selected)
        {
            using var path = Theme.Rounded(r, 8);
            using var b = new SolidBrush(Theme.AccentSoft);
            g.FillPath(b, path);
        }
        int right = Toggle != null ? 64 : 12;
        bool dim = Dimmed(item);
        var badge = Badge(item);
        int badgeW = badge.Length > 0 ? TextRenderer.MeasureText(badge, Theme.Small).Width + 6 : 0;
        var p1 = new Rectangle(e.Bounds.X + 14, e.Bounds.Y + 6, e.Bounds.Width - 14 - right - badgeW, 22);
        var p2 = new Rectangle(e.Bounds.X + 14, e.Bounds.Y + 26, e.Bounds.Width - 14 - right, 18);
        var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g, Primary(item), MonoPrimary ? Theme.Mono : Theme.BodyBold, p1, dim ? Theme.Secondary : Theme.Text, flags);
        TextRenderer.DrawText(g, Secondary(item), Theme.Small, p2, Theme.Secondary, flags);
        if (badgeW > 0)
            TextRenderer.DrawText(g, badge, Theme.Small, new Rectangle(p1.Right, p1.Y, badgeW, p1.Height), Theme.Accent, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        if (Toggle != null)
        {
            bool on = Toggle(item);
            var t = ToggleRect(e.Bounds);
            using (var path = Theme.Rounded(t, 11))
            using (var b = new SolidBrush(on ? Theme.Accent : Theme.Track))
                g.FillPath(b, path);
            float x = on ? t.Right - 20 : t.X + 2;
            g.FillEllipse(Brushes.White, x, t.Y + 2, 18, 18);
        }
    }
}
