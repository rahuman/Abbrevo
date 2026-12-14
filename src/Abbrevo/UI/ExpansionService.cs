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
    /// <summary>All snippets that {snippet:abbr} may refer to.</summary>
    public Func<IEnumerable<Snippet>> Library { get; set; } = () => Array.Empty<Snippet>();
    /// <summary>Called after a snippet was inserted (usage stats).</summary>
    public Action<Snippet>? Used { get; set; }
    /// <summary>Saves settings (after the user trusts a launch).</summary>
    public Action? SaveSettings { get; set; }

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
            if (s.IsRich) { if (OutputRich(s, target, 0)) Used?.Invoke(s); return; }
            var text = Prepare(s, target, out int left, out bool cancelled);
            if (cancelled || !ConfirmLaunches(s, text, target)) return;
            Output(text, 0, left);
            Used?.Invoke(s);
        });
    }

    /// <summary>Types plain text at the caret (word completion). The hook already set Busy.</summary>
    public void TypeText(string text) => Run(() => TextSender.Type(text, Math.Clamp(_settings().KeyDelayMs, 0, 100)));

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

        if (snippet.IsRich)
        {
            if (snippet.KeepAbbreviation || !OutputRich(snippet, target, r.Backspaces, r.EndChar is char ec && snippet.KeepEndChar ? ec : null))
            { if (!snippet.KeepAbbreviation) Undo(r, delay); }
            else Used?.Invoke(snippet);
            return;
        }

        // 2. Variables, forms and case.
        string text = Prepare(snippet, target, out int left, out bool cancelled);
        if (cancelled || !ConfirmLaunches(snippet, text, target)) { Undo(r, delay); return; }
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
        Used?.Invoke(snippet);
    }

    /// <summary>
    /// A snippet may open programs, files or web pages only after the user says yes (once, or every time).
    /// A changed target asks again, so an edited or imported snippet can't silently run something new.
    /// </summary>
    private bool ConfirmLaunches(Snippet s, string text, IntPtr target)
    {
        var cfg = _settings();
        var ask = Keystrokes.RunTargets(text).Distinct().Where(t => !cfg.TrustedLaunches.Contains(s.Id + "\n" + t)).ToList();
        if (ask.Count == 0) return true;
        var remember = new TaskDialogVerificationCheckBox("Don't ask again for this snippet");
        var open = new TaskDialogButton("Open");
        var page = new TaskDialogPage
        {
            Caption = AppInfo.Name,
            Heading = $"\"{s.Abbreviation}\" wants to open:",
            Text = string.Join("\n", ask.Select(t => "• " + t.Replace("|", "  ")) ) + (s.Shared ? "\n\nThis snippet comes from the team library." : ""),
            Icon = TaskDialogIcon.ShieldWarningYellowBar,
            Buttons = { open, TaskDialogButton.Cancel },
            DefaultButton = TaskDialogButton.Cancel,
            Verification = remember,
        };
        bool ok = TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen) == open;
        Focus.Return(target);
        if (ok && remember.Checked)
        {
            cfg.TrustedLaunches.AddRange(ask.Select(t => s.Id + "\n" + t));
            SaveSettings?.Invoke();
        }
        return ok;
    }

    private static void Launch(string target)
    {
        int bar = target.IndexOf('|');
        string file = Environment.ExpandEnvironmentVariables((bar >= 0 ? target[..bar] : target).Trim().Trim('"'));
        string args = bar >= 0 ? target[(bar + 1)..].Trim() : "";
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, args) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { MessageBox.Show($"Can't open {file}:\n{ex.Message}", AppInfo.Name); }
    }

    private string? FindText(string abbr) =>
        Library().FirstOrDefault(x => x.Enabled && x.Abbreviation.Equals(abbr, StringComparison.Ordinal))?.Text
        ?? Library().FirstOrDefault(x => x.Enabled && x.Abbreviation.Equals(abbr, StringComparison.OrdinalIgnoreCase))?.Text;

    /// <summary>Formatted snippet: fill in fields and variables inside the RTF, then paste it (keeps fonts, bold, links).</summary>
    private bool OutputRich(Snippet s, IntPtr target, int backspaces, char? endChar = null)
    {
        using var rtb = new RichTextBox();
        try { rtb.Rtf = s.Rtf; } catch { rtb.Text = s.Text; }
        Dictionary<string, string>? answers = null;
        var fields = FormParser.Extract(rtb.Text);
        if (fields.Count > 0)
        {
            using var form = new FillInForm(s.Description.Length > 0 ? s.Description : s.Abbreviation, fields);
            Focus.PlaceNear(form, Focus.CaretOrMouse());
            bool ok = form.ShowDialog() == DialogResult.OK;
            Focus.Return(target);
            if (!ok) return false;
            answers = form.Answers;
        }
        // Replace tokens from the end so earlier positions stay valid. Formatting of each token is kept.
        var tokens = System.Text.RegularExpressions.Regex.Matches(rtb.Text, @"\{\{|\{[^{}\r\n]+\}").Cast<System.Text.RegularExpressions.Match>().Reverse();
        foreach (var m in tokens)
        {
            string value;
            if (m.Value == "{{") value = "{";
            else if (m.Value.StartsWith("{snippet:", StringComparison.OrdinalIgnoreCase))
                value = FindText(m.Value[9..^1].Trim()) is { } nested ? Keystrokes.Strip(VariableEngine.Expand(nested, ReadClipboardText, DateTime.Now, answers: answers).Text) : m.Value;
            else value = Keystrokes.Strip(VariableEngine.Expand(m.Value, ReadClipboardText, DateTime.Now, answers: answers).Text);
            rtb.Select(m.Index, m.Length);
            rtb.SelectedText = value.Replace("\r\n", "\n");
        }
        if (endChar is char e) { rtb.Select(rtb.TextLength, 0); rtb.SelectedText = e == '\r' ? "\n" : e.ToString(); }
        var cfg = _settings();
        TextSender.Backspaces(backspaces, Math.Clamp(cfg.KeyDelayMs, 0, 100));
        var data = new DataObject();
        data.SetData(DataFormats.Rtf, rtb.Rtf);
        data.SetText(rtb.Text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        if (!TryPaste(data)) TextSender.Type(rtb.Text.Replace("\r\n", "\n"), Math.Clamp(cfg.KeyDelayMs, 0, 100)); // clipboard busy: plain text
        return true;
    }

    /// <summary>Expanded text for a snippet. Shows the fill-in form when the snippet has fields.</summary>
    private string Prepare(Snippet s, IntPtr target, out int left, out bool cancelled)
    {
        left = 0; cancelled = false;
        if (s.Raw) return s.Text;
        var template = SnippetInliner.Inline(s.Text, FindText);
        Dictionary<string, string>? answers = null;
        var fields = FormParser.Extract(template);
        if (fields.Count > 0)
        {
            using var form = new FillInForm(s.Description.Length > 0 ? s.Description : s.Abbreviation, fields);
            Focus.PlaceNear(form, Focus.CaretOrMouse());
            bool ok = form.ShowDialog() == DialogResult.OK;
            Focus.Return(target);
            if (!ok) { cancelled = true; return ""; }
            answers = form.Answers;
        }
        var v = VariableEngine.Expand(template, ReadClipboardText, DateTime.Now, answers: answers);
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
        if (Keystrokes.HasActions(text)) { TextSender.TypeWithActions(text, delay, Launch); TextSender.CursorLeft(left, delay); return; }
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
        var data = new DataObject();
        data.SetText(text.Replace("\n", "\r\n"));
        return TryPaste(data);
    }

    public static bool TryPaste(DataObject data)
    {
        string? previous;
        try
        {
            var current = Clipboard.GetDataObject();
            bool hasOnlyText = current == null || current.GetFormats().Length == 0 || Clipboard.ContainsText();
            if (!hasOnlyText || Clipboard.ContainsImage() || Clipboard.ContainsFileDropList()) return false;
            previous = Clipboard.ContainsText() ? Clipboard.GetText() : null;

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
