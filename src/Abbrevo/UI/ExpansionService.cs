using Abbrevo.Core;
using Abbrevo.Win;

namespace Abbrevo.UI;

/// <summary>Runs expansions on the UI (STA) thread: needed for clipboard access.</summary>
internal sealed class ExpansionService
{
    private readonly SynchronizationContext _ui;
    private readonly Func<AppSettings> _settings;
    private readonly Matcher _matcher;
    public InputMonitor? Monitor { get; set; }

    public ExpansionService(SynchronizationContext ui, Func<AppSettings> settings, Matcher matcher)
    {
        _ui = ui; _settings = settings; _matcher = matcher;
    }

    // Called on the hook thread: hand off immediately.
    public void OnMatch(MatchResult r) => _ui.Post(_ => Expand(r), null);

    private void Expand(MatchResult r)
    {
        try
        {
            var v = VariableEngine.Expand(r.Snippet.Text, ReadClipboardText, DateTime.Now);
            string text = v.Text;
            int left = v.CursorLeft;
            if (r.EndChar is char e)
            {
                text += e == '\r' ? "\n" : e.ToString();
                if (left > 0) left++;
            }

            var cfg = _settings();
            int delay = Math.Clamp(cfg.KeyDelayMs, 0, 100);
            TextSender.Backspaces(r.Backspaces, delay);
            bool pasted = cfg.ClipboardThreshold > 0 && text.Length >= cfg.ClipboardThreshold && TryPaste(text);
            if (!pasted) TextSender.Type(text, delay);
            TextSender.CursorLeft(left, delay);
        }
        catch { /* never crash on a bad snippet */ }
        finally
        {
            _matcher.Reset();
            if (Monitor != null) Monitor.Busy = false;
        }
    }

    private static string ReadClipboardText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { return ""; }
    }

    /// <summary>
    /// Paste long text via the clipboard, then restore the old text. Skipped (falls back to typing) when the
    /// clipboard holds non-text data such as an image, so the user's clipboard is never destroyed.
    /// The temporary content is marked to stay out of Windows clipboard history and clipboard managers.
    /// </summary>
    private static bool TryPaste(string text)
    {
        string? previous;
        try
        {
            var current = Clipboard.GetDataObject();
            bool hasOnlyText = current == null || current.GetFormats().Length == 0 || Clipboard.ContainsText();
            if (!hasOnlyText || Clipboard.ContainsImage() || Clipboard.ContainsFileDropList()) return false;
            previous = Clipboard.ContainsText() ? Clipboard.GetText() : null;

            var data = new DataObject();
            data.SetText(text.Replace("\n", "\r\n"));
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4])); // DWORD 0
            data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
            Clipboard.SetDataObject(data, copy: true, retryTimes: 5, retryDelay: 50);
        }
        catch { return false; }

        TextSender.Paste();
        Thread.Sleep(30); // let the target read the clipboard before moving the caret

        // Restore after the target app has had time to read the clipboard.
        var t = new System.Windows.Forms.Timer { Interval = 400 };
        t.Tick += (_, _) =>
        {
            t.Stop(); t.Dispose();
            try
            {
                if (previous != null) Clipboard.SetText(previous);
                else Clipboard.Clear();
            }
            catch { }
        };
        t.Start();
        return true;
    }
}
