using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Abbrevo.Win;

/// <summary>
/// Listens for clipboard changes (AddClipboardFormatListener) and one global hotkey, on a hidden
/// message-only window on the UI thread. Skips content that apps mark as private (password managers,
/// Windows "exclude from history" flags) and copies made in excluded apps.
/// </summary>
internal sealed class ClipboardMonitor : NativeWindow, IDisposable
{
    private const int WM_CLIPBOARDUPDATE = 0x031D, WM_HOTKEY = 0x0312;
    public const int ClipboardHotkey = 0xAB01, MenuHotkey = 0xAB02, PauseHotkey = 0xAB03, ManagerHotkey = 0xAB04, PlainPasteHotkey = 0xAB05, FirstSnippetHotkey = 0xAC00;
    [DllImport("user32.dll", SetLastError = true)] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);

    private static readonly uint FmtExclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint FmtViewerIgnore = RegisterClipboardFormat("Clipboard Viewer Ignore");
    private static readonly uint FmtCanInclude = RegisterClipboardFormat("CanIncludeInClipboardHistory");

    /// <summary>(text, source process name)</summary>
    public event Action<string, string>? TextCopied;
    /// <summary>Raised with the hotkey id (ClipboardHotkey or MenuHotkey).</summary>
    public event Action<int>? HotkeyPressed;
    public Func<string, bool> IsExcludedApp { get; set; } = _ => false;
    public bool Enabled { get; set; } = true;

    public ClipboardMonitor()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
        AddClipboardFormatListener(Handle);
    }

    /// <summary>Registers e.g. "Ctrl+Alt+V". Returns false if empty, invalid or taken by another app.</summary>
    public bool SetHotkey(int id, string spec)
    {
        UnregisterHotKey(Handle, id);
        if (!TryParseHotkey(spec, out uint mods, out uint vk)) return false;
        return RegisterHotKey(Handle, id, mods | 0x4000 /* MOD_NOREPEAT */, vk);
    }

    public static bool TryParseHotkey(string spec, out uint mods, out uint vk)
    {
        mods = 0; vk = 0;
        if (string.IsNullOrWhiteSpace(spec)) return false;
        foreach (var part in spec.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control": mods |= 0x2; break;
                case "alt": mods |= 0x1; break;
                case "shift": mods |= 0x4; break;
                case "win": mods |= 0x8; break;
                default:
                    if (!Enum.TryParse<Keys>(part, true, out var key)) return false;
                    vk = (uint)key; break;
            }
        }
        return vk != 0 && mods != 0;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_CLIPBOARDUPDATE && Enabled) OnClipboardUpdate();
        else if (m.Msg == WM_HOTKEY) HotkeyPressed?.Invoke((int)m.WParam);
        base.WndProc(ref m);
    }

    private void OnClipboardUpdate()
    {
        try
        {
            if (IsClipboardFormatAvailable(FmtExclude) || IsClipboardFormatAvailable(FmtViewerIgnore)) return;
            if (IsClipboardFormatAvailable(FmtCanInclude) && Clipboard.GetData("CanIncludeInClipboardHistory") is MemoryStream ms)
            {
                var b = ms.ToArray();
                if (b.Length >= 4 && BitConverter.ToInt32(b, 0) == 0) return;
            }
            if (!Clipboard.ContainsText()) return;

            string app = "";
            var owner = GetClipboardOwner();
            if (owner != IntPtr.Zero)
            {
                GetWindowThreadProcessId(owner, out uint pid);
                try { using var p = Process.GetProcessById((int)pid); app = p.ProcessName; } catch { }
            }
            if (app.Length > 0 && IsExcludedApp(app)) return;

            TextCopied?.Invoke(Clipboard.GetText(), app);
        }
        catch { /* clipboard busy or locked by another app: skip this copy */ }
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        UnregisterHotKey(Handle, ClipboardHotkey);
        UnregisterHotKey(Handle, MenuHotkey);
        RemoveClipboardFormatListener(Handle);
        DestroyHandle();
    }
}
