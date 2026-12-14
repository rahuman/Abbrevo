using System.Runtime.InteropServices;

namespace Abbrevo.Win;

/// <summary>Foreground window and caret helpers for pop-ups that must hand focus back to the app being typed in.</summary>
internal static class Focus
{
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref POINT p);

    /// <summary>Screen position just below the text caret of the foreground app, or the mouse position if unknown.</summary>
    public static Point CaretOrMouse()
    {
        try
        {
            var fg = GetForegroundWindow();
            var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
            if (fg != IntPtr.Zero && GetGUIThreadInfo(GetWindowThreadProcessId(fg, out _), ref info) && info.hwndCaret != IntPtr.Zero)
            {
                var p = new POINT { X = info.rcCaret.Left, Y = info.rcCaret.Bottom };
                if (ClientToScreen(info.hwndCaret, ref p)) return new Point(p.X, p.Y + 4);
            }
        }
        catch { }
        return Cursor.Position;
    }

    /// <summary>Gives focus back to the app and waits briefly so the next keystrokes land there.</summary>
    public static void Return(IntPtr target)
    {
        if (target == IntPtr.Zero) return;
        SetForegroundWindow(target);
        Thread.Sleep(80);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder sb, int max);

    /// <summary>Process name (no .exe) and window title, for app-scope checks.</summary>
    public static (string Process, string Title) Describe(IntPtr hwnd)
    {
        string name = "";
        try { GetWindowThreadProcessId(hwnd, out uint pid); using var p = System.Diagnostics.Process.GetProcessById((int)pid); name = p.ProcessName; } catch { }
        var sb = new System.Text.StringBuilder(256);
        GetWindowText(hwnd, sb, 256);
        return (name, sb.ToString());
    }

    public static void PlaceNear(Form f, Point p)
    {
        var screen = Screen.FromPoint(p).WorkingArea;
        int x = Math.Clamp(p.X, screen.Left, Math.Max(screen.Left, screen.Right - f.Width));
        int y = p.Y + f.Height > screen.Bottom ? p.Y - f.Height - 28 : p.Y;
        f.Location = new Point(x, Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - f.Height)));
    }
}
