using Abbrevo.Core;
using Abbrevo.Win;

namespace Abbrevo.UI;

internal sealed class TrayContext : ApplicationContext
{
    private readonly SnippetStore _store;
    private readonly SnippetLibrary _lib;
    private readonly Matcher _matcher = new();
    private readonly InputMonitor _monitor;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly Icon _iconOn = AppIcon.Create(false), _iconOff = AppIcon.Create(true);
    private ManagerForm? _manager;
    private readonly System.Windows.Forms.Timer _backupTimer = new() { Interval = 30 * 60 * 1000 };
    private bool _backupErrorShown;

    public TrayContext(SnippetStore store, SnippetLibrary lib)
    {
        _store = store;
        _lib = lib;

        var expander = new ExpansionService(SynchronizationContext.Current!, () => _lib.Settings, _matcher);
        _monitor = new InputMonitor(_matcher, expander.OnMatch);
        expander.Monitor = _monitor;
        ApplyLibrary();
        _monitor.Start();

        _pauseItem = new ToolStripMenuItem("&Pause", null, (_, _) => TogglePause());
        var menu = new ContextMenuStrip();
        menu.Items.Add("&Snippets…", null, (_, _) => ShowManager());
        menu.Items.Add(_pauseItem);
        menu.Items.Add("Open data &folder", null, (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", $"\"{Path.GetDirectoryName(_store.Path)}\""));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("E&xit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _iconOn, Text = AppInfo.Name, ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowManager();

        _backupTimer.Tick += (_, _) => ScheduledBackup();
        _backupTimer.Start();
        ScheduledBackup();
    }

    private void ScheduledBackup()
    {
        if (BackupService.IsDue(_lib.Settings.BackupMode, _lib.Settings.LastBackupUtc, DateTime.UtcNow)) TryBackup(silent: true);
    }

    /// <summary>Copies the saved library file to the backup folder. Returns the new file path, or null on failure.</summary>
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

    /// <summary>Replaces snippets and settings with a backup's (keeping the current backup settings). Backs up the current state first.</summary>
    private bool Restore(string path)
    {
        SnippetLibrary restored;
        try { restored = _store.LoadFrom(path); }
        catch (Exception ex)
        {
            MessageBox.Show($"Can't read this backup:\n{ex.Message}\n\nEncrypted backups can only be restored by the same Windows account.", AppInfo.Name);
            return false;
        }
        if (MessageBox.Show($"Replace your {_lib.Snippets.Count} snippets with the {restored.Snippets.Count} in this backup?\n\n" +
                            "Your current snippets are backed up first.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return false;
        if (TryBackup(silent: false) == null &&
            MessageBox.Show("Could not back up the current snippets. Restore anyway?", AppInfo.Name, MessageBoxButtons.YesNo) != DialogResult.Yes)
            return false;

        var keep = _lib.Settings;
        restored.Settings.BackupMode = keep.BackupMode;
        restored.Settings.BackupFolder = keep.BackupFolder;
        restored.Settings.BackupKeep = keep.BackupKeep;
        restored.Settings.LastBackupUtc = keep.LastBackupUtc;
        restored.Settings.Encrypt = keep.Encrypt;
        _lib.Snippets = restored.Snippets;
        _lib.Settings = restored.Settings;
        Save(backup: false);
        return true;
    }

    private void ApplyLibrary()
    {
        _matcher.Configure(_lib.Snippets, _lib.Settings.EndChars);
        _monitor.SetExcludedApps(_lib.Settings.ExcludedApps);
    }

    private void Save() => Save(backup: true);

    private void Save(bool backup)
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
        if (_manager is { IsDisposed: false }) { _manager.Activate(); return; }
        _manager = new ManagerForm(_lib, Save, () => TryBackup(silent: false), path =>
        {
            if (!Restore(path)) return;
            _manager?.Close(); // reopen so every field shows the restored data
            ShowManager();
        });
        _manager.Show();
    }

    protected override void ExitThreadCore()
    {
        _backupTimer.Dispose();
        _monitor.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _manager?.Close();
        base.ExitThreadCore();
    }
}
