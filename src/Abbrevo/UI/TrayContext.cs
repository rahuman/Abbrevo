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
        menu.Items.Add("Open data &folder", null, (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", $"\"{AppInfo.DataDir}\""));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("E&xit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _iconOn, Text = AppInfo.Name, ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowManager();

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
    }

    // ── Snippet menu ──

    private void ShowSnippetMenu()
    {
        if (_menuOpen || _monitor.Paused) return;
        var target = Focus.GetForegroundWindow();
        var (proc, title) = Focus.Describe(target);
        if (proc.Equals(System.Diagnostics.Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase)) target = IntPtr.Zero;
        var list = Scope.Resolve(_lib.Snippets, _lib.Settings.Folders)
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
        try { _clips.Load(Dpapi.Unprotect(File.ReadAllBytes(ClipFile))); } catch { /* unreadable (other account/corrupt): start empty */ }
    }

    private void SaveClips()
    {
        if (!_lib.Settings.ClipboardPersist) return;
        try
        {
            Directory.CreateDirectory(AppInfo.DataDir);
            var tmp = ClipFile + ".tmp";
            File.WriteAllBytes(tmp, Dpapi.Protect(_clips.Serialize())); // always encrypted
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
            MessageBox.Show($"Can't read this backup:\n{ex.Message}\n\nEncrypted backups can only be restored by the same Windows account.", AppInfo.Name);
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
        restored.Settings.Encrypt = keep.Encrypt;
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
        _matcher.Configure(Scope.Resolve(_lib.Snippets, _lib.Settings.Folders), _lib.Settings.EndChars);
        _monitor.SetExcludedApps(_lib.Settings.ExcludedApps);
        _excluded = new HashSet<string>(_lib.Settings.ExcludedApps.Select(n => n.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
    }

    public void Save() => SaveCore(backup: true);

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
        _backupTimer.Dispose();
        _monitor.Dispose();
        _clipMonitor.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _manager?.Close();
        _picker?.Dispose();
        base.ExitThreadCore();
    }
}
