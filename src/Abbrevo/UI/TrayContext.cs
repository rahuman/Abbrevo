using Abbrevo.Core;
using Abbrevo.Win;

namespace Abbrevo.UI;

internal sealed class TrayContext : ApplicationContext, IAppHost
{
    private readonly SnippetStore _store;
    private SnippetLibrary _lib;
    private readonly Matcher _matcher = new();
    private readonly InputMonitor _monitor;
    private readonly ClipboardMonitor _clipMonitor = new();
    private readonly ClipboardHistory _clips = new();
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly Icon _iconOn = AppIcon.Create(false), _iconOff = AppIcon.Create(true);
    private readonly System.Windows.Forms.Timer _backupTimer = new() { Interval = 30 * 60 * 1000 };
    private readonly System.Windows.Forms.Timer _clipSaveTimer = new() { Interval = 3000 };
    private ManagerForm? _manager;
    private ClipboardPicker? _picker;
    private readonly ExpansionService _expander;
    private List<Snippet> _shared = new();
    private DateTime _sharedStamp;
    private string _sharedStatus = "";
    private readonly Dictionary<int, string> _snippetHotkeys = new();
    private readonly System.Windows.Forms.Timer _usageSaveTimer = new() { Interval = 5000 };
    private readonly System.Windows.Forms.Timer _sharedTimer = new() { Interval = 60_000 };
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 60_000 }; // first check a minute after start, then every 6 h
    private bool _updateBusy;
    private UpdateInfo? _pendingUpdate;
    private readonly PhraseTracker _phrases = new();
    private readonly WordCompleter _completer = new();
    private readonly List<Snippet> _autocorrect = Autocorrect.Snippets();
    private CompletionPopup? _completionPopup;
    private volatile HashSet<string> _knownTexts = new();
    private string? _pendingSuggestion;
    private bool _menuOpen;
    private bool _backupErrorShown;
    private HashSet<string> _excluded = new(StringComparer.OrdinalIgnoreCase);

    private static string ClipFile => Path.Combine(AppInfo.DataDir, "clipboard.dat");

    public SnippetLibrary Library => _lib;
    public ClipboardHistory Clips => _clips;

    public TrayContext(SnippetStore store, SnippetLibrary lib)
    {
        _store = store;
        _lib = lib;

        var expander = _expander = new ExpansionService(SynchronizationContext.Current!, () => _lib.Settings, _matcher);
        _monitor = new InputMonitor(_matcher, expander.OnMatch);
        expander.Monitor = _monitor;
        EnsureUniqueIds();
        _lib.PurgeTrash(DateTime.UtcNow);
        expander.Library = () => AllSnippets;
        expander.Used = RecordUse;
        expander.SaveSettings = () => SaveCore(backup: false);
        _usageSaveTimer.Tick += (_, _) => { _usageSaveTimer.Stop(); try { _store.Save(_lib); } catch { } };
        _phrases.IsKnown = p => _knownTexts.Contains(p);
        var ui = SynchronizationContext.Current!;
        _monitor.PhraseRepeated += p => ui.Post(_ => SuggestSnippet(p), null);
        _monitor.CompletionChanged += w => ui.Post(_ => ShowCompletion(w), null);
        _monitor.CompletionAccepted += rest => ui.Post(_ => { ShowCompletion(null); _expander.TypeText(rest); }, null);
        LoadShared(force: true);
        _sharedTimer.Tick += (_, _) => { if (LoadShared(force: false)) ApplyLibrary(); };
        _sharedTimer.Start();
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = 6 * 60 * 60 * 1000;
            var s = _lib.Settings;
            if (s.AutoUpdate && !Updater.DisabledByPolicy && UpdateInfo.IsDue(s.LastUpdateCheckUtc, DateTime.UtcNow))
                await CheckForUpdatesAsync(manual: false);
        };
        _updateTimer.Start();
        ApplyLibrary();
        _monitor.Start();

        _clipMonitor.IsExcludedApp = app => _excluded.Contains(app);
        _clipMonitor.TextCopied += OnTextCopied;
        _clipMonitor.HotkeyPressed += OnHotkey;
        _clips.Changed += () => { if (_lib.Settings.ClipboardPersist) { _clipSaveTimer.Stop(); _clipSaveTimer.Start(); } };
        _clipSaveTimer.Tick += (_, _) => { _clipSaveTimer.Stop(); SaveClips(); };
        LoadClips();
        ApplyClipboardSettings();
        foreach (var g in Globals) ApplyHotkey(g.Id);

        _pauseItem = new ToolStripMenuItem("&Pause", null, (_, _) => TogglePause());
        var menu = new ContextMenuStrip { Font = Theme.Body, ShowImageMargin = false };
        menu.Items.Add("&Snippets…", null, (_, _) => ShowManager());
        menu.Items.Add("&Clipboard history…", null, (_, _) => ShowPicker());
        menu.Items.Add("Insert snippet…", null, (_, _) => ShowSnippetMenu());
        menu.Items.Add(_pauseItem);
        var speed = new ToolStripMenuItem("Typing &speed");
        speed.DropDown = new ToolStripDropDownMenu { Font = Theme.Body, ShowImageMargin = true, ShowCheckMargin = true };
        foreach (var ms in AppSettings.KeyDelayPresets)
        {
            var label = ms == 0 ? "0 ms (fastest)" : ms == 4 ? "4 ms (default)" : $"{ms} ms";
            var item = new ToolStripMenuItem(label) { Tag = ms };
            item.Click += (_, _) => { _lib.Settings.KeyDelayMs = ms; SaveCore(backup: false); };
            speed.DropDownItems.Add(item);
        }
        speed.DropDownOpening += (_, _) =>
        {
            foreach (ToolStripMenuItem i in speed.DropDownItems) i.Checked = (int)i.Tag! == _lib.Settings.KeyDelay;
        };
        menu.Items.Add(speed);
        menu.Items.Add("Open data &folder", null, (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", $"\"{AppInfo.DataDir}\""));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("E&xit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _iconOn, Text = AppInfo.Name, ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowManager();
        _tray.BalloonTipClicked += (_, _) => OnBalloonClicked();

        _backupTimer.Tick += (_, _) => ScheduledBackup();
        _backupTimer.Start();
        ScheduledBackup();
    }

    // ── Clipboard ──

    private void OnTextCopied(string text, string app)
    {
        if (_monitor.Paused || !_lib.Settings.ClipboardEnabled) return;
        if (_lib.Settings.ClipboardSkipSecrets && ClipboardHistory.LooksSecret(text)) return;
        _clips.Add(text, app, DateTime.UtcNow);
    }

    public string ApplyClipboardSettings()
    {
        var s = _lib.Settings;
        _clips.Max = Math.Max(5, s.ClipboardMax);
        _clipMonitor.Enabled = s.ClipboardEnabled;
        if (s.ClipboardPersist) SaveClips();
        else { try { File.Delete(ClipFile); } catch { } }

        var status = ApplyHotkey(Shortcuts.Clipboard);
        return string.IsNullOrEmpty(s.ClipboardHotkey) || status != "Works in any app."
            ? status + " Change it in Settings → Shortcuts."
            : $"Press {Shortcuts.Display(s.ClipboardHotkey)} in any app to open the picker. Change it in Settings → Shortcuts.";
    }

    private static readonly (string Id, int Win, string Off)[] Globals =
    {
        (Shortcuts.Clipboard, ClipboardMonitor.ClipboardHotkey, "open the picker from the tray menu"),
        (Shortcuts.Menu, ClipboardMonitor.MenuHotkey, "insert snippets from the tray menu"),
        (Shortcuts.Pause, ClipboardMonitor.PauseHotkey, "pause from the tray menu"),
        (Shortcuts.Manager, ClipboardMonitor.ManagerHotkey, "double-click the tray icon"),
        (Shortcuts.PlainPaste, ClipboardMonitor.PlainPasteHotkey, "use the clipboard picker"),
    };

    /// <summary>(Re)registers one global shortcut; returns a status line for the settings page.</summary>
    public string ApplyHotkey(string id)
    {
        var g = Globals.First(x => x.Id == id);
        var hk = Shortcuts.Get(_lib.Settings, id);
        if (string.IsNullOrEmpty(hk)) { _clipMonitor.SetHotkey(g.Win, ""); return $"Off: {g.Off}."; }
        if (!Shortcuts.HasModifier(hk)) { _clipMonitor.SetHotkey(g.Win, ""); return "Needs Ctrl, Alt or Shift so it doesn't block normal typing."; }
        return _clipMonitor.SetHotkey(g.Win, hk) ? "Works in any app." : $"{Shortcuts.Display(hk)} is taken by another app. Pick a different one.";
    }

    private void OnHotkey(int id)
    {
        if (id == ClipboardMonitor.MenuHotkey) ShowSnippetMenu();
        else if (id == ClipboardMonitor.ClipboardHotkey) ShowPicker();
        else if (id == ClipboardMonitor.PauseHotkey) TogglePause();
        else if (id == ClipboardMonitor.ManagerHotkey) ShowManager();
        else if (id == ClipboardMonitor.PlainPasteHotkey) PastePlain();
        else if (_snippetHotkeys.TryGetValue(id, out var sid)) InsertById(sid);
    }

    // ── Snippets on hotkeys, plain paste, usage ──

    private void InsertById(string id)
    {
        if (_monitor.Paused) return;
        var target = Focus.GetForegroundWindow();
        var (proc, title) = Focus.Describe(target);
        var s = Scope.Resolve(AllSnippets, _lib.Settings.Folders).FirstOrDefault(x => x.Id == id);
        if (s == null || !Scope.Allows(s.AppsMode, s.Apps, proc, title) || _excluded.Contains(proc)) return;
        _expander.Insert(s, target);
    }

    private void PastePlain()
    {
        try
        {
            if (!Clipboard.ContainsText()) return;
            var data = new DataObject();
            data.SetText(Clipboard.GetText());
            Clipboard.SetDataObject(data, copy: true, retryTimes: 5, retryDelay: 50);
            Thread.Sleep(30);
            TextSender.Paste();
        }
        catch { }
    }

    private void RecordUse(Snippet used)
    {
        var s = _lib.Snippets.FirstOrDefault(x => x.Id == used.Id);
        if (s == null) return; // team snippet: not counted
        s.Uses++;
        s.LastUsedUtc = DateTime.UtcNow;
        _usageSaveTimer.Stop(); _usageSaveTimer.Start(); // no backup for stats
    }

    // ── Team library ──

    public IReadOnlyList<Snippet> Shared => _shared;
    public string SharedStatus => _sharedStatus;

    /// <summary>Personal snippets plus team snippets whose abbreviation you haven't overridden.</summary>
    private IEnumerable<Snippet> AllSnippets
    {
        get
        {
            var mine = _lib.Snippets.Select(s => s.Abbreviation).ToHashSet(StringComparer.Ordinal);
            var all = _lib.Snippets.Concat(_shared.Where(s => !mine.Contains(s.Abbreviation)));
            if (!_lib.Settings.Autocorrect) return all;
            var taken = mine.Concat(_shared.Select(s => s.Abbreviation)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return all.Concat(_autocorrect.Where(s => !taken.Contains(s.Abbreviation))); // your snippets win
        }
    }

    /// <summary>Reads the team file if it changed. Returns true when the list changed.</summary>
    private bool LoadShared(bool force)
    {
        var path = Environment.ExpandEnvironmentVariables(_lib.Settings.SharedLibraryPath.Trim());
        if (path.Length == 0)
        {
            bool had = _shared.Count > 0;
            _shared = new(); _sharedStatus = ""; _sharedStamp = default;
            return had;
        }
        try
        {
            var stamp = File.GetLastWriteTimeUtc(path);
            if (!File.Exists(path)) { _sharedStatus = "Can't find the team library file."; return false; }
            if (!force && stamp == _sharedStamp) return false;
            List<Snippet> items;
            var raw = File.ReadAllText(path);
            items = raw.TrimStart().StartsWith('{') // a whole Abbrevo library (unencrypted) or a plain snippet list
                ? System.Text.Json.JsonSerializer.Deserialize<SnippetLibrary>(raw)?.Snippets ?? new()
                : SnippetIO.Import(path);
            foreach (var s in items) { s.Shared = true; s.Id = "team:" + s.Abbreviation + ":" + s.Folder; }
            _shared = items.Where(s => s.Abbreviation.Length > 0).ToList();
            _sharedStamp = stamp;
            _sharedStatus = $"{_shared.Count} team snippets, updated {stamp.ToLocalTime():g}.";
            return true;
        }
        catch (Exception ex) { _sharedStatus = "Can't read the team library: " + ex.Message; return false; }
    }

    public string ReloadShared()
    {
        LoadShared(force: true);
        ApplyLibrary();
        return _sharedStatus;
    }

    // ── Updates (opt-in; all network code is in Win/Updater.cs) ──

    /// <summary>Asks GitHub for the latest version; if newer, asks the user what to do. Returns a status line.</summary>
    public async Task<string> CheckForUpdatesAsync(bool manual)
    {
        if (Updater.DisabledByPolicy) return "Updates are managed by your administrator.";
        if (_updateBusy) return "Already checking…";
        _updateBusy = true;
        try
        {
            UpdateInfo? u;
            try { u = await Updater.CheckAsync(); }
            catch (Exception ex) { return "Couldn't reach GitHub: " + ex.Message; }
            _lib.Settings.LastUpdateCheckUtc = DateTime.UtcNow;
            SaveCore(backup: false);
            var current = Updater.Current;
            if (u == null) return "Couldn't read the latest release.";
            if (!u.IsNewerThan(current)) return $"You have the latest version ({current.ToString(3)}).";
            if (!manual && u.ToString() == _lib.Settings.SkippedVersion) return $"Version {u} is available (skipped).";
            if (manual) await OfferUpdate(u, current);
            else
            {
                // Don't interrupt typing with a dialog: a tray notice, the dialog when clicked.
                _pendingUpdate = u;
                _pendingSuggestion = null;
                _tray.ShowBalloonTip(10000, $"Abbrevo {u} is available", "Click here to see the update options.", ToolTipIcon.Info);
            }
            return $"Version {u} is available.";
        }
        finally { _updateBusy = false; }
    }

    private async Task OfferUpdate(UpdateInfo u, Version current)
    {
        bool canInstall = Updater.InstalledWithSetup && u.SetupUrl != null && u.SumsUrl != null;
        var install = new TaskDialogButton(canInstall ? "Update now" : "Open download page");
        var notes = new TaskDialogButton("What's new");
        var skip = new TaskDialogButton("Skip this version");
        var later = new TaskDialogButton("Later");
        var page = new TaskDialogPage
        {
            Caption = AppInfo.Name,
            Heading = $"Abbrevo {u} is available",
            Text = $"You have {current.ToString(3)}." + (canInstall
                ? "\n\nUpdate now downloads the installer from GitHub, checks it, then closes Abbrevo, updates it and starts it again. Your snippets and settings are kept."
                : "\n\nThis copy wasn't installed with the setup, so download the new version from the release page."),
            Icon = TaskDialogIcon.Information,
            Buttons = { install, notes, skip, later },
            DefaultButton = install,
        };
        var choice = TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen);
        if (choice == notes || (choice == install && !canInstall)) { OpenUrl(u.PageUrl.Length > 0 ? u.PageUrl : Updater.ReleasePage); return; }
        if (choice == skip) { _lib.Settings.SkippedVersion = u.ToString(); SaveCore(backup: false); return; }
        if (choice != install) return;

        _tray.ShowBalloonTip(3000, AppInfo.Name, $"Downloading Abbrevo {u}…", ToolTipIcon.Info);
        string file;
        try { file = await Updater.DownloadAsync(u, null); }
        catch (Exception ex) { MessageBox.Show("The update couldn't be downloaded:\n" + ex.Message + "\n\nNothing was changed.", AppInfo.Name); return; }

        if (MessageBox.Show($"Abbrevo {u} is downloaded and checked. Install it now?\n\nAbbrevo will close for a moment and start again.",
                AppInfo.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        try
        {
            _usageSaveTimer.Stop();
            SaveCore(backup: false);
            SaveClips();
            Updater.RunSetup(file);
        }
        catch (Exception ex) { MessageBox.Show("The installer didn't start: " + ex.Message, AppInfo.Name); }
    }

    private static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); } catch { }
    }

    // ── Word completion ──

    private void ShowCompletion(string? word)
    {
        if (word == null || !_lib.Settings.WordComplete || _monitor.Paused) { _completionPopup?.Hide(); return; }
        _completionPopup ??= new CompletionPopup();
        _completionPopup.ShowWord(word, Shortcuts.Display(Shortcuts.Get(_lib.Settings, Shortcuts.CompleteWord)));
    }

    private void SetAcceptKey(string spec)
    {
        _monitor.AcceptVk = 0;
        if (spec.Length == 0) return; // completion shows but can't be accepted: effectively off
        var parts = spec.Split('+');
        if (!Enum.TryParse<Keys>(parts[^1], true, out var key)) return;
        _monitor.AcceptCtrl = parts.Contains("Ctrl");
        _monitor.AcceptAlt = parts.Contains("Alt");
        _monitor.AcceptShift = parts.Contains("Shift");
        _monitor.AcceptVk = (int)key;
    }

    // ── Suggestions ──

    private void SuggestSnippet(string phrase)
    {
        if (!_lib.Settings.SuggestSnippets) return;
        _pendingSuggestion = phrase;
        _pendingUpdate = null;
        var shown = phrase.Length > 60 ? phrase[..60] + "…" : phrase;
        _tray.ShowBalloonTip(8000, "Make this a snippet?", $"You've typed \"{shown}\" {PhraseTracker.Threshold} times. Click to save it as a snippet.", ToolTipIcon.Info);
    }

    private async void OnBalloonClicked()
    {
        if (_pendingUpdate is { } up) { _pendingUpdate = null; await OfferUpdate(up, Updater.Current); return; }
        if (_pendingSuggestion is not { } p) return;
        _pendingSuggestion = null;
        ShowManager();
        _manager?.NewSnippetFromText(p);
    }

    // ── Snippet menu ──

    private void ShowSnippetMenu()
    {
        if (_menuOpen || _monitor.Paused) return;
        var target = Focus.GetForegroundWindow();
        var (proc, title) = Focus.Describe(target);
        if (proc.Equals(System.Diagnostics.Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase)) target = IntPtr.Zero;
        var list = Scope.Resolve(AllSnippets, _lib.Settings.Folders)
            .Where(s => target == IntPtr.Zero || Scope.Allows(s.AppsMode, s.Apps, proc, title)).ToList();
        _menuOpen = true;
        try
        {
            using var menu = new SnippetMenu();
            menu.SetSnippets(list);
            Focus.PlaceNear(menu, Focus.CaretOrMouse());
            if (menu.ShowDialog() == DialogResult.OK && menu.Chosen != null && target != IntPtr.Zero)
                _expander.Insert(menu.Chosen, target);
            else if (menu.Chosen != null) Clipboard.SetText(menu.Chosen.Text);
        }
        finally { _menuOpen = false; }
    }

    private void EnsureUniqueIds()
    {
        var seen = new HashSet<string>();
        foreach (var s in _lib.Snippets)
            if (string.IsNullOrEmpty(s.Id) || !seen.Add(s.Id)) { s.Id = Guid.NewGuid().ToString("N"); seen.Add(s.Id); }
    }

    private void ShowPicker()
    {
        if (!_lib.Settings.ClipboardEnabled && _clips.Items.Count == 0) { ShowManager(); _manager?.ShowClipboardTab(); return; }
        _picker ??= new ClipboardPicker(_clips, () => _lib.Settings);
        _picker.Popup();
    }

    private void LoadClips()
    {
        if (!_lib.Settings.ClipboardPersist || !File.Exists(ClipFile)) return;
        try { _clips.Load(_store.Unprotect(File.ReadAllBytes(ClipFile))); } catch { /* unreadable (other account/password/corrupt): start empty */ }
    }

    private void SaveClips()
    {
        if (!_lib.Settings.ClipboardPersist) return;
        try
        {
            Directory.CreateDirectory(AppInfo.DataDir);
            var tmp = ClipFile + ".tmp";
            var data = _store.Protect(_clips.Serialize(), _lib.Settings.Encryption == Encryption.MasterPassword ? Encryption.MasterPassword : Encryption.WindowsAccount);
            if (data == null) return;
            File.WriteAllBytes(tmp, data); // always encrypted: master password if set, else Windows account
            File.Move(tmp, ClipFile, overwrite: true);
        }
        catch { }
    }

    // ── Backups ──

    private void ScheduledBackup()
    {
        if (BackupService.IsDue(_lib.Settings.BackupMode, _lib.Settings.LastBackupUtc, DateTime.UtcNow)) TryBackup(silent: true);
    }

    public string? BackupNow() => TryBackup(silent: false);

    private string? TryBackup(bool silent)
    {
        try
        {
            if (!File.Exists(_store.Path)) _store.Save(_lib);
            string dir = AppInfo.BackupDir(_lib.Settings);
            string file = BackupService.Create(_store.Path, dir, DateTime.Now);
            BackupService.Prune(dir, _lib.Settings.BackupKeep);
            _lib.Settings.LastBackupUtc = DateTime.UtcNow;
            _store.Save(_lib);
            _backupErrorShown = false;
            return file;
        }
        catch (Exception ex)
        {
            if (!silent) MessageBox.Show("Backup failed: " + ex.Message, AppInfo.Name);
            else if (!_backupErrorShown)
            {
                _backupErrorShown = true; // tell once, don't nag on every change
                _tray.ShowBalloonTip(5000, AppInfo.Name, "Automatic backup failed: " + ex.Message, ToolTipIcon.Warning);
            }
            return null;
        }
    }

    public void Restore(string path)
    {
        SnippetLibrary restored;
        try { restored = _store.LoadFrom(path); }
        catch (Exception ex)
        {
            if (ex is not OperationCanceledException)
                MessageBox.Show($"Can't read this backup:\n{ex.Message}\n\nBackups protected by a Windows account can only be restored by that account; master-password backups need the password they were made with.", AppInfo.Name);
            return;
        }
        if (MessageBox.Show($"Replace your {_lib.Snippets.Count} snippets with the {restored.Snippets.Count} in this backup?\n\n" +
                            "Your current snippets are backed up first.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        if (TryBackup(silent: false) == null &&
            MessageBox.Show("Could not back up the current snippets. Restore anyway?", AppInfo.Name, MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;

        var keep = _lib.Settings;
        restored.Settings.BackupMode = keep.BackupMode;
        restored.Settings.BackupFolder = keep.BackupFolder;
        restored.Settings.BackupKeep = keep.BackupKeep;
        restored.Settings.LastBackupUtc = keep.LastBackupUtc;
        restored.Settings.Encryption = keep.Encryption; // a restore never changes how the file is protected
        _lib.Snippets = restored.Snippets;
        _lib.Settings = restored.Settings;
        SaveCore(backup: false);
        ApplyClipboardSettings();
        _manager?.Close(); // reopen so every field shows the restored data
        ShowManager();
    }

    // ── Library ──

    private void ApplyLibrary()
    {
        var resolved = Scope.Resolve(AllSnippets, _lib.Settings.Folders);
        _matcher.Configure(resolved, _lib.Settings.EndChars);
        _knownTexts = _lib.Snippets.Select(s => s.Text.Trim()).ToHashSet();
        _monitor.Phrases = _lib.Settings.SuggestSnippets ? _phrases : null;
        _monitor.Completer = _lib.Settings.WordComplete ? _completer : null;
        if (!_lib.Settings.WordComplete) { _completer.Forget(); ShowCompletion(null); }
        SetAcceptKey(Shortcuts.Get(_lib.Settings, Shortcuts.CompleteWord));
        if (!_lib.Settings.SuggestSnippets) _phrases.Forget();
        RegisterSnippetHotkeys(resolved);
        _monitor.SetExcludedApps(_lib.Settings.ExcludedApps);
        _excluded = new HashSet<string>(_lib.Settings.ExcludedApps.Select(n => n.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
    }

    private readonly List<string> _hotkeyProblems = new();
    public IReadOnlyList<string> SnippetHotkeyProblems => _hotkeyProblems;

    private void RegisterSnippetHotkeys(List<Snippet> resolved)
    {
        foreach (var id in _snippetHotkeys.Keys) _clipMonitor.SetHotkey(id, "");
        _snippetHotkeys.Clear();
        _hotkeyProblems.Clear();
        var globals = Globals.Select(g => Shortcuts.Get(_lib.Settings, g.Id)).Where(x => x.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int next = ClipboardMonitor.FirstSnippetHotkey;
        foreach (var s in resolved.Where(s => s.Hotkey.Length > 0).GroupBy(s => Shortcuts.Normalize(s.Hotkey), StringComparer.OrdinalIgnoreCase))
        {
            var first = s.First();
            if (s.Count() > 1) _hotkeyProblems.Add($"{Shortcuts.Display(s.Key)} is set on {s.Count()} snippets; only {first.Abbreviation} gets it.");
            if (globals.Contains(s.Key)) { _hotkeyProblems.Add($"{Shortcuts.Display(s.Key)} on {first.Abbreviation} clashes with an Abbrevo shortcut."); continue; }
            if (!Shortcuts.HasModifier(s.Key) || next > 0xBFFF) continue;
            if (_clipMonitor.SetHotkey(next, s.Key)) _snippetHotkeys[next++] = first.Id;
            else _hotkeyProblems.Add($"{Shortcuts.Display(s.Key)} on {first.Abbreviation} is taken by another app.");
        }
    }

    public void Save() => SaveCore(backup: true);

    // ── Encryption ──

    public Encryption Encryption => _lib.Settings.Encryption;

    /// <summary>Switches protection. Leaving master-password mode asks for the password first. Returns false if cancelled.</summary>
    public bool SetEncryption(Encryption mode, IWin32Window owner)
    {
        var current = _lib.Settings.Encryption;
        if (mode == current) return true;
        if (current == Encryption.MasterPassword && _store.Key != null &&
            !PasswordDialog.Confirm(owner, "Enter your current master password to turn it off.", _store.Key.Matches))
            return false;
        if (mode == Encryption.MasterPassword)
        {
            var pw = PasswordDialog.AskNew(owner, "Choose a master password");
            if (pw == null) return false;
            Cursor.Current = Cursors.WaitCursor;
            _store.Key = PasswordKey.Create(pw);
        }
        _lib.Settings.Encryption = mode;
        SaveCore(backup: true); // the next backup is protected the new way
        SaveClips();
        if (mode != Encryption.MasterPassword) _store.Key = null;
        return true;
    }

    public bool ChangePassword(IWin32Window owner)
    {
        if (_lib.Settings.Encryption != Encryption.MasterPassword || _store.Key == null) return false;
        if (!PasswordDialog.Confirm(owner, "Enter your current master password.", _store.Key.Matches)) return false;
        var pw = PasswordDialog.AskNew(owner, "Choose a new master password");
        if (pw == null) return false;
        Cursor.Current = Cursors.WaitCursor;
        _store.Key = PasswordKey.Create(pw);
        SaveCore(backup: true);
        SaveClips();
        return true;
    }

    private void SaveCore(bool backup)
    {
        try
        {
            _store.Save(_lib);
            if (backup && _lib.Settings.BackupMode == BackupMode.OnChange) TryBackup(silent: true);
        }
        catch (Exception ex) { MessageBox.Show("Could not save snippets: " + ex.Message, AppInfo.Name); }
        ApplyLibrary();
    }

    private void TogglePause()
    {
        _monitor.Paused = !_monitor.Paused;
        if (_monitor.Paused) ShowCompletion(null);
        _matcher.Reset();
        _pauseItem.Checked = _monitor.Paused;
        _tray.Icon = _monitor.Paused ? _iconOff : _iconOn;
        _tray.Text = _monitor.Paused ? AppInfo.Name + " (paused)" : AppInfo.Name;
    }

    private void ShowManager()
    {
        if (_manager is { IsDisposed: false })
        {
            if (_manager.WindowState == FormWindowState.Minimized) _manager.WindowState = FormWindowState.Normal;
            _manager.Activate();
            return;
        }
        _manager = new ManagerForm(this);
        _manager.Show();
    }

    protected override void ExitThreadCore()
    {
        _clipSaveTimer.Stop();
        SaveClips();
        if (_usageSaveTimer.Enabled) { _usageSaveTimer.Stop(); try { _store.Save(_lib); } catch { } }
        _sharedTimer.Dispose();
        _updateTimer.Dispose();
        _backupTimer.Dispose();
        _monitor.Dispose();
        _clipMonitor.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _manager?.Close();
        _picker?.Dispose();
        _completionPopup?.Dispose();
        base.ExitThreadCore();
    }
}
