using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Abbrevo.UI;

/// <summary>
/// Calm, Apple-inspired look built from our own palette: soft grey canvas, white rounded cards,
/// generous spacing, one accent colour, toggle switches and pill buttons. Uses Windows system fonts only.
/// </summary>
internal static class Theme
{
    public static readonly Color Canvas = Color.FromArgb(245, 245, 247);
    public static readonly Color Card = Color.White;
    public static readonly Color Border = Color.FromArgb(220, 220, 225);
    public static readonly Color Text = Color.FromArgb(29, 29, 31);
    public static readonly Color Secondary = Color.FromArgb(110, 110, 115);
    public static readonly Color Accent = Color.FromArgb(37, 99, 235);
    public static readonly Color AccentSoft = Color.FromArgb(232, 240, 254);
    public static readonly Color Danger = Color.FromArgb(220, 38, 38);
    public static readonly Color Hover = Color.FromArgb(240, 240, 243);
    public static readonly Color Track = Color.FromArgb(214, 214, 219);

    private static readonly string Family = FontExists("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
    private static readonly string DisplayFamily = FontExists("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI Semibold";
    public static readonly Font Body = new(Family, 10f);
    public static readonly Font BodyBold = new(Family, 10f, FontStyle.Bold);
    public static readonly Font Small = new(Family, 8.75f);
    public static readonly Font Title = new(DisplayFamily, 14f, FontStyle.Bold);
    public static readonly Font Section = new(DisplayFamily, 11f, FontStyle.Bold);
    public static readonly Font Mono = new(FontExists("Cascadia Mono") ? "Cascadia Mono" : "Consolas", 10f);

    private static bool FontExists(string name)
    {
        using var fonts = new InstalledFontCollection();
        return fonts.Families.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The colour actually behind a control. Layout panels use Color.Transparent, and
    /// Graphics.Clear(Transparent) paints black, so walk up to the first opaque parent.
    /// </summary>
    public static Color BackOf(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
            if (p.BackColor.A == 255) return p.BackColor;
        return Canvas;
    }

    /// <summary>
    /// Give see-through controls the solid colour behind them. Transparent WinForms controls make their parent
    /// repaint once per control, which is what makes page switches feel slow. Looks identical.
    /// </summary>
    public static void Solidify(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c.BackColor.A < 255) c.BackColor = BackOf(c);
            Solidify(c);
        }
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Window chrome: Windows 11 rounded corners and a title bar that blends with the canvas (no-op on older Windows).</summary>
    public static void ApplyWindow(Form f)
    {
        f.BackColor = Canvas;
        f.ForeColor = Text;
        f.Font = Body;
        f.HandleCreated += (_, _) =>
        {
            int round = 2; DwmSetWindowAttribute(f.Handle, 33, ref round, 4);           // DWMWA_WINDOW_CORNER_PREFERENCE
            int caption = ColorTranslator.ToWin32(Canvas); DwmSetWindowAttribute(f.Handle, 35, ref caption, 4); // DWMWA_CAPTION_COLOR
            int border = ColorTranslator.ToWin32(Border); DwmSetWindowAttribute(f.Handle, 34, ref border, 4);   // DWMWA_BORDER_COLOR
        };
    }

    public static Label Caption(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Secondary, Font = Small, Margin = new Padding(2, 10, 2, 4)
    };

    public static Label Heading(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Text, Font = Section, Margin = new Padding(0, 0, 0, 8)
    };

    public static Label Note(string text, int maxWidth = 560) => new()
    {
        Text = text, AutoSize = true, MaximumSize = new Size(maxWidth, 0), ForeColor = Secondary, Font = Small, Margin = new Padding(2, 4, 2, 4)
    };
}
