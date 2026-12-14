using System.Runtime.InteropServices;
using static Abbrevo.Win.Native;

namespace Abbrevo.Win;

/// <summary>
/// Injects keystrokes with SendInput. Every event is tagged so our own hook ignores it.
/// Keys are paced (delayMs) because many apps drop or reorder input that arrives in one burst.
/// </summary>
internal static class TextSender
{
    public static readonly UIntPtr Tag = (UIntPtr)0x54584558; // "TXEX"
    private static readonly int InputSize = Marshal.SizeOf<INPUT>();
    private const int SettleMs = 25; // after deleting, before inserting

    public static void Backspaces(int count, int delayMs)
    {
        ReleaseHeldModifiers();
        for (int i = 0; i < count; i++) Tap(VK_BACK, delayMs);
        if (count > 0) Thread.Sleep(SettleMs);
    }

    public static void Type(string text, int delayMs)
    {
        var batch = new List<INPUT>();
        foreach (char c in text)
        {
            if (c == '\n') batch.AddRange(Pair(VK_RETURN));
            else if (c == '\t') batch.AddRange(Pair(VK_TAB));
            else { batch.Add(Unicode(c, false)); batch.Add(Unicode(c, true)); }

            // Keep surrogate pairs (emoji) together; otherwise flush per character when pacing.
            if (delayMs > 0 && !char.IsHighSurrogate(c)) { Send(batch); batch.Clear(); Thread.Sleep(delayMs); }
        }
        Send(batch);
    }

    /// <summary>Types text that may contain {key:…} presses and {delay:…} pauses.</summary>
    public static void TypeWithActions(string text, int delayMs, Action<string>? run = null)
    {
        foreach (var part in Abbrevo.Core.Keystrokes.Split(text))
        {
            switch (part.Kind)
            {
                case Abbrevo.Core.Keystrokes.PartKind.Text: Type(part.Value, delayMs); break;
                case Abbrevo.Core.Keystrokes.PartKind.Delay:
                    if (int.TryParse(part.Value, out int ms)) Thread.Sleep(Math.Clamp(ms, 0, 10000));
                    break;
                case Abbrevo.Core.Keystrokes.PartKind.Run:
                    run?.Invoke(part.Value);
                    break;
                case Abbrevo.Core.Keystrokes.PartKind.Key:
                    for (int i = 0; i < Math.Clamp(part.Repeat, 1, 100); i++) Chord(part.Value, Math.Max(delayMs, 10));
                    break;
            }
        }
    }

    /// <summary>Presses e.g. "Ctrl+Shift+Tab" once. Unknown key names are skipped.</summary>
    public static void Chord(string spec, int delayMs)
    {
        var mods = new List<int>();
        int vk = 0;
        foreach (var p in spec.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (p.ToLowerInvariant())
            {
                case "ctrl" or "control": mods.Add(VK_CONTROL); break;
                case "alt": mods.Add(VK_MENU); break;
                case "shift": mods.Add(VK_SHIFT); break;
                case "win": mods.Add(VK_LWIN); break;
                case "enter": vk = VK_RETURN; break;
                case "esc": vk = 0x1B; break;
                case "del": vk = 0x2E; break;
                case "pgup": vk = 0x21; break;
                case "pgdn": vk = 0x22; break;
                default:
                    if (p.Length == 1 && char.IsLetterOrDigit(p[0])) vk = char.ToUpperInvariant(p[0]);
                    else if (Enum.TryParse<Keys>(p, true, out var k)) vk = (int)k;
                    break;
            }
        }
        if (vk == 0) return;
        var l = new List<INPUT>();
        foreach (var m in mods) l.Add(Key(m, false));
        l.Add(Key(vk, false)); l.Add(Key(vk, true));
        for (int i = mods.Count - 1; i >= 0; i--) l.Add(Key(mods[i], true));
        Send(l);
        if (delayMs > 0) Thread.Sleep(delayMs);
    }

    public static void CursorLeft(int count, int delayMs)
    {
        if (count > 0) Thread.Sleep(SettleMs);
        for (int i = 0; i < count; i++) Tap(VK_LEFT, delayMs);
    }

    public static void Paste()
    {
        Send(new List<INPUT> { Key(VK_CONTROL, false), Key(VK_V, false), Key(VK_V, true), Key(VK_CONTROL, true) });
    }

    // A still-held Shift (e.g. from typing "!") would turn Backspace/Enter into Shift+Backspace/Shift+Enter.
    private static void ReleaseHeldModifiers()
    {
        var l = new List<INPUT>();
        foreach (var vk in new[] { VK_LSHIFT, VK_RSHIFT })
            if ((GetAsyncKeyState(vk) & 0x8000) != 0) l.Add(Key(vk, true));
        Send(l);
    }

    private static void Tap(int vk, int delayMs)
    {
        Send(new List<INPUT>(Pair(vk)));
        if (delayMs > 0) Thread.Sleep(delayMs);
    }

    private static void Send(List<INPUT> list)
    {
        if (list.Count == 0) return;
        var arr = list.ToArray();
        SendInput((uint)arr.Length, arr, InputSize);
    }

    private static INPUT[] Pair(int vk) => new[] { Key(vk, false), Key(vk, true) };

    // Real scan codes: some apps (Chromium, RDP, games) ignore or misread keys sent with scan code 0.
    private static INPUT Key(int vk, bool up)
    {
        uint flags = up ? KEYEVENTF_KEYUP : 0;
        // Navigation keys share scan codes with the keypad: mark them extended so NumLock doesn't change them.
        if (vk is VK_LEFT or VK_RCONTROL or VK_RMENU or (>= 0x21 and <= 0x28) or 0x2D or 0x2E or VK_LWIN or VK_RWIN) flags |= KEYEVENTF_EXTENDEDKEY;
        return new()
        {
            type = INPUT_KEYBOARD,
            u = new InputUnion { ki = new KEYBDINPUT { wVk = (ushort)vk, wScan = (ushort)MapVirtualKey((uint)vk, 0), dwFlags = flags, dwExtraInfo = Tag } }
        };
    }

    private static INPUT Unicode(char c, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0), dwExtraInfo = Tag } }
    };
}
