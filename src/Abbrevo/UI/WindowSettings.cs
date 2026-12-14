using System.Text.Json;

namespace Abbrevo.UI;

/// <summary>Remembers the manager window's position, size, maximized state and list width (window.json, no snippet data).</summary>
internal static class WindowSettings
{
    private sealed class State { public int X { get; set; } public int Y { get; set; } public int W { get; set; } public int H { get; set; } public bool Max { get; set; } public int Split { get; set; } }

    private static string FilePath => Path.Combine(AppInfo.DataDir, "window.json");

    public static void Restore(Form f, out int? splitter)
    {
        splitter = null;
        try
        {
            if (!File.Exists(FilePath)) return;
            var s = JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath));
            if (s == null || s.W < 200 || s.H < 200) return;
            var r = new Rectangle(s.X, s.Y, s.W, s.H);
            // Only restore if the title bar is still on a connected screen (monitor may have been unplugged).
            var title = new Rectangle(r.X + 20, r.Y + 5, Math.Max(1, r.Width - 40), 20);
            if (!Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(title))) return;
            f.StartPosition = FormStartPosition.Manual;
            f.Bounds = r;
            if (s.Max) f.WindowState = FormWindowState.Maximized;
            if (s.Split > 50) splitter = s.Split;
        }
        catch { /* corrupt file: use defaults */ }
    }

    public static void Save(Form f, int splitter)
    {
        try
        {
            var b = f.WindowState == FormWindowState.Normal ? f.Bounds : f.RestoreBounds;
            var s = new State { X = b.X, Y = b.Y, W = b.Width, H = b.Height, Max = f.WindowState == FormWindowState.Maximized, Split = splitter };
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(s));
        }
        catch { }
    }
}
