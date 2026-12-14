using Abbrevo.Core;


namespace Abbrevo.UI;

/// <summary>Small hint under the caret: "environment   Tab". Never takes focus, so typing continues normally.</summary>
internal sealed class CompletionPopup : Form
{
    private string _word = "", _key = "Tab";

    public CompletionPopup()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Card;
        Font = Theme.Body;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */ | 0x00000008 /* WS_EX_TOPMOST */;
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    public void ShowWord(string word, string key)
    {
        _word = word; _key = key;
        var w = TextRenderer.MeasureText(word, Font).Width + TextRenderer.MeasureText(key, Theme.Small).Width + 36;
        Size = new Size(w, LogicalToDeviceUnits(30));
        Abbrevo.Win.Focus.PlaceNear(this, Abbrevo.Win.Focus.CaretOrMouse());
        Invalidate();
        if (!Visible) Show();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Card);
        using (var p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        var keySize = TextRenderer.MeasureText(_key, Theme.Small);
        TextRenderer.DrawText(g, _word, Font, new Rectangle(10, 0, Width - keySize.Width - 24, Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        var kr = new Rectangle(Width - keySize.Width - 14, (Height - keySize.Height) / 2 - 1, keySize.Width + 6, keySize.Height + 2);
        using (var b = new SolidBrush(Theme.Hover)) g.FillRectangle(b, kr);
        TextRenderer.DrawText(g, _key, Theme.Small, kr, Theme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
