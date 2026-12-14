using Abbrevo.Core;
using Abbrevo.Win;

namespace Abbrevo.UI;

/// <summary>
/// Runs expansions on the UI (STA) thread (needed for the clipboard and pop-ups):
/// choose between candidates, fill in forms, expand variables, match case, then type or paste.
/// </summary>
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
    public void OnMatch(MatchResult r) => _ui.Post(_ => Run(() => Expand(r)), null);

    /// <summary>Insert a snippet chosen from the menu (nothing typed to delete).</summary>
    public void Insert(Snippet s, IntPtr target)
    {
        if (Monitor != null) Monitor.Busy = true;
        Run(() =>
        {
            Focus.Return(target);
            var text = Prepare(s, target, out int left, out bool cancelled);
            if (cancelled) return;
            Output(text, 0, left);
        });
    }

    private void Run(Action a)
    {
        try { a(); }
        catch { /* never crash on a bad snippet */ }
        finally
        {
            _matcher.Reset();
            if (Monitor != null) Monitor.Busy = false;
        }
    }

    private void Expand(MatchResult r)
    {
        var target = Focus.GetForegroundWindow();
        var cfg = _settings();
        int delay = Math.Clamp(cfg.KeyDelayMs, 0, 100);

        // 1. Pick one when several share the abbreviation, or confirm if asked to.
        var snippet = r.Snippet;
        if (r.Candidates.Length > 1 || snippet.Confirm)
        {
            using var chooser = new SnippetChooser(r.Candidates, confirmOnly: r.Candidates.Length == 1);
            Focus.PlaceNear(chooser, Focus.CaretOrMouse());
            var ok = chooser.ShowDialog() == DialogResult.OK && chooser.Chosen != null;
            Focus.Return(target);
            if (!ok) { Undo(r, delay); return; }
            snippet = chooser.Chosen!;
        }

        // 2. Variables, forms and case.
        string text = Prepare(snippet, target, out int left, out bool cancelled);
        if (cancelled) { Undo(r, delay); return; }
        if (snippet.AdaptCase) text = CaseAdapter.Apply(text, r.Typed, snippet.Abbreviation);

        // 3. What to delete and what to re-insert.
        int backspaces = r.Backspaces;
        if (snippet.KeepAbbreviation)
        {
            backspaces = 0;
            if (r.EndChar == null && r.Typed.Length > 0) text = r.Typed[^1] + text; // instant: the last key was swallowed
        }
        if (r.EndChar is char e && snippet.KeepEndChar)
        {
            text += e == '\r' ? "\n" : e.ToString();
            if (left > 0) left++;
        }
        Output(text, backspaces, left);
    }

    /// <summary>Expanded text for a snippet. Shows the fill-in form when the snippet has fields.</summary>
    private string Prepare(Snippet s, IntPtr target, out int left, out bool cancelled)
    {
        left = 0; cancelled = false;
        if (s.Raw) return s.Text;
        Dictionary<string, string>? answers = null;
        var fields = FormParser.Extract(s.Text);
        if (fields.Count > 0)
        {
            using var form = new FillInForm(s.Description.Length > 0 ? s.Description : s.Abbreviation, fields);
            Focus.PlaceNear(form, Focus.CaretOrMouse());
            bool ok = form.ShowDialog() == DialogResult.OK;
            Focus.Return(target);
            if (!ok) { cancelled = true; return ""; }
            answers = form.Answers;
        }
        var v = VariableEngine.Expand(s.Text, ReadClipboardText, DateTime.Now, answers: answers);
        left = v.CursorLeft;
        return v.Text;
    }

    /// <summary>Cancelled: put back the key we swallowed so the user's typing is unchanged.</summary>
    private static void Undo(MatchResult r, int delay)
    {
        string back = r.EndChar is char e ? (e == '\r' ? "\n" : e.ToString()) : r.Typed.Length > 0 ? r.Typed[^1].ToString() : "";
        if (back.Length > 0) TextSender.Type(back, delay);
    }

    private void Output(string text, int backspaces, int left)
    {
        var cfg = _settings();
        int delay = Math.Clamp(cfg.KeyDelayMs, 0, 100);
        TextSender.Backspaces(backspaces, delay);
        bool pasted = cfg.ClipboardThreshold > 0 && text.Length >= cfg.ClipboardThreshold && TryPaste(text);
        if (!pasted) TextSender.Type(text, delay);
        TextSender.CursorLeft(left, delay);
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
