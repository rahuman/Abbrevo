using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Abbrevo.Core;
using static Abbrevo.Win.Native;

namespace Abbrevo.Win;

/// <summary>
/// Low-level keyboard/mouse hooks on a dedicated thread (so UI work never slows typing).
/// Keeps no keystroke history beyond the matcher's 64-char in-memory buffer; nothing is logged or stored.
/// </summary>
internal sealed class InputMonitor : IDisposable
{
    private readonly Matcher _matcher;
    private readonly Action<MatchResult> _onMatch; // invoked on the hook thread; must only post work elsewhere
    private readonly HookProc _kbProc, _msProc;     // held in fields so the GC cannot collect them
    private readonly int _ownPid = Environment.ProcessId;
    private readonly StringBuilder _chars = new(8);
    private readonly byte[] _state = new byte[256];
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _kbHook, _msHook;
    private IntPtr _lastFg;
    private bool _fgExcluded;
    private volatile HashSet<string> _excluded = new(StringComparer.OrdinalIgnoreCase);

    public volatile bool Paused;
    public volatile bool Busy; // set while an expansion is being sent

    public InputMonitor(Matcher matcher, Action<MatchResult> onMatch)
    {
        _matcher = matcher;
        _onMatch = onMatch;
        _kbProc = KeyboardProc;
        _msProc = MouseProc;
    }

    public void SetExcludedApps(IEnumerable<string> names)
    {
        _excluded = new HashSet<string>(names.Select(n => n.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase))
                                             .Where(n => n.Length > 0), StringComparer.OrdinalIgnoreCase);
        _lastFg = IntPtr.Zero; // force re-check
    }

    public void Start()
    {
        using var ready = new ManualResetEventSlim();
        Exception? error = null;
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            var mod = GetModuleHandle(null);
            _kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, mod, 0);
            _msHook = SetWindowsHookEx(WH_MOUSE_LL, _msProc, mod, 0);
            if (_kbHook == IntPtr.Zero) error = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            ready.Set();
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0) { /* hooks are called from inside GetMessage */ }
            if (_kbHook != IntPtr.Zero) UnhookWindowsHookEx(_kbHook);
            if (_msHook != IntPtr.Zero) UnhookWindowsHookEx(_msHook);
        }) { IsBackground = true, Name = "Abbrevo hook", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        ready.Wait();
        if (error != null) throw error;
    }

    /// <summary>Opt-in word completer (null = off). Used only on the hook thread.</summary>
    public WordCompleter? Completer { get; set; }
    /// <summary>Key that accepts a completion (default Tab, no modifiers).</summary>
    public int AcceptVk { get; set; } = 0x09;
    public bool AcceptCtrl { get; set; }
    public bool AcceptAlt { get; set; }
    public bool AcceptShift { get; set; }
    /// <summary>Raised on the hook thread with the suggested whole word, or null to hide it.</summary>
    public event Action<string?>? CompletionChanged;
    /// <summary>Raised on the hook thread with the letters to insert.</summary>
    public event Action<string>? CompletionAccepted;

    private void FeedTrackers(char c)
    {
        if (Phrases?.Feed(c) is { } phrase) PhraseRepeated?.Invoke(phrase);
        if (Completer is { } w && w.Feed(c)) CompletionChanged?.Invoke(w.Word);
    }

    private void ResetTrackers()
    {
        Phrases?.Reset();
        if (Completer is { } w && w.Reset()) CompletionChanged?.Invoke(null);
    }

    /// <summary>Opt-in phrase tracker (null = off). Used only on the hook thread.</summary>
    public PhraseTracker? Phrases { get; set; }
    /// <summary>Raised on the hook thread when a phrase was typed often enough to suggest it.</summary>
    public event Action<string>? PhraseRepeated;

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
        _thread?.Join(1000);
    }

    private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int m = (int)wParam;
            if (m == WM_LBUTTONDOWN || m == WM_RBUTTONDOWN || m == WM_MBUTTONDOWN) { _matcher.Reset(); ResetTrackers(); } // caret may have moved
        }
        return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int m = (int)wParam;
            if (m == WM_KEYDOWN || m == WM_SYSKEYDOWN)
            {
                var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if (k.dwExtraInfo != TextSender.Tag)
                {
                    try { if (HandleKeyDown(k)) return (IntPtr)1; } // 1 = swallow the key
                    catch { _matcher.Reset(); }                     // never let an exception break the user's keyboard
                }
            }
        }
        return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    private static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private bool HandleKeyDown(KBDLLHOOKSTRUCT k)
    {
        if (Paused) return false;
        if (Busy) { _matcher.Reset(); return false; }

        var fg = GetForegroundWindow();
        if (fg != _lastFg) { _lastFg = fg; _matcher.Reset(); ResetTrackers(); _fgExcluded = IsExcluded(fg); }
        _matcher.Title = WindowTitle(fg); // browser tabs change the title without changing the window
        if (_fgExcluded) return false;

        int vk = (int)k.vkCode;
        // Accept a word completion (Tab by default): swallow the key and insert the rest of the word.
        if (Completer?.Suggestion is { } rest && vk == AcceptVk && Down(VK_CONTROL) == AcceptCtrl && Down(VK_MENU) == AcceptAlt && Down(VK_SHIFT) == AcceptShift)
        {
            Completer.Accepted();
            CompletionChanged?.Invoke(null);
            Busy = true;
            CompletionAccepted?.Invoke(rest);
            return true;
        }
        switch (vk)
        {
            case VK_SHIFT or VK_LSHIFT or VK_RSHIFT or VK_CONTROL or VK_LCONTROL or VK_RCONTROL
                 or VK_MENU or VK_LMENU or VK_RMENU or VK_CAPITAL:
                return false;
            case VK_LWIN or VK_RWIN:
                _matcher.Reset(); return false;
            case VK_BACK:
                _matcher.Backspace(); FeedTrackers('\b'); return false;
        }

        bool ctrl = Down(VK_CONTROL), alt = Down(VK_MENU);
        bool altGr = Down(VK_RMENU) && ctrl; // AltGr = Ctrl+RightAlt on many layouts: still typing
        if ((ctrl || alt) && !altGr || Down(VK_LWIN) || Down(VK_RWIN)) { _matcher.Reset(); ResetTrackers(); return false; }

        // Translate to characters using the foreground window's layout.
        Array.Clear(_state);
        if (Down(VK_SHIFT)) _state[VK_SHIFT] = 0x80;
        if ((GetKeyState(VK_CAPITAL) & 1) != 0) _state[VK_CAPITAL] = 0x01;
        if (altGr) { _state[VK_CONTROL] = 0x80; _state[VK_MENU] = 0x80; }
        var hkl = GetKeyboardLayout(GetWindowThreadProcessId(fg, out _));
        _chars.Clear();
        // flags 0x4: do not change kernel keyboard state, so dead keys (´ + e = é) keep working.
        int n = ToUnicodeEx(k.vkCode, k.scanCode, _state, _chars, 8, 0x4, hkl);
        if (n < 0) return false;                  // dead key: wait for the next key
        if (n == 0) { _matcher.Reset(); ResetTrackers(); return false; } // arrows, Home, Delete, F-keys...: caret moved

        for (int i = 0; i < n && i < _chars.Length; i++)
        {
            FeedTrackers(_chars[i]);
            var match = _matcher.Feed(_chars[i]);
            if (match is { } r)
            {
                Busy = true;
                _onMatch(r);
                return true;
            }
        }
        return false;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder sb, int max);
    private readonly StringBuilder _title = new(256);

    private string WindowTitle(IntPtr hwnd)
    {
        _title.Clear();
        GetWindowText(hwnd, _title, 256);
        return _title.ToString();
    }

    private bool IsExcluded(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        string name = "";
        try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch { }
        _matcher.Process = name;
        if (pid == _ownPid) return true; // never expand inside our own windows
        return name.Length > 0 && _excluded.Contains(name);
    }
}
