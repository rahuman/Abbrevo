using Abbrevo.Core;
using Abbrevo.UI;
using Abbrevo.Win;

namespace Abbrevo;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, @"Local\Abbrevo-7f3c1e2a", out bool first);
        if (!first) return; // already running

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        AppInfo.MigrateLegacyData();
        var store = new SnippetStore(Path.Combine(AppInfo.DataDir, "snippets.json"), Dpapi.Protect, Dpapi.Unprotect);
        int tries = 0;
        bool startFresh = false;
        store.AskPassword = (path, wrong) =>
        {
            bool main = string.Equals(Path.GetFullPath(path), Path.GetFullPath(store.Path), StringComparison.OrdinalIgnoreCase);
            if (wrong && ++tries >= 10) return null; // slow down guessing: restart the app to try again
            using var d = new PasswordDialog(main ? "Unlock Abbrevo" : "Unlock this backup",
                main ? "Your snippets are protected with a master password." : $"{Path.GetFileName(path)} was protected with a master password.",
                set: false, wrong, offerStartFresh: main && store.Key == null);
            var ok = d.ShowDialog() == DialogResult.OK;
            startFresh = d.StartFresh;
            return ok ? d.Password : null;
        };

        SnippetLibrary lib;
        try
        {
            bool isNew = !File.Exists(store.Path);
            lib = store.Load();
            if (isNew) store.Save(lib);
        }
        catch (OperationCanceledException)
        {
            if (!startFresh) return; // closed the unlock window: quit without touching anything
            File.Move(store.Path, Path.Combine(AppInfo.DataDir, $"snippets.locked-{DateTime.Now:yyyyMMdd-HHmmss}.json"));
            lib = SnippetLibrary.CreateDefault();
            store.Save(lib);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not read {store.Path}:\n{ex.Message}\n\nThe file was left untouched.", AppInfo.Name);
            return;
        }

        // A WinForms sync context must exist before TrayContext captures it.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        Application.Run(new TrayContext(store, lib));
    }
}
