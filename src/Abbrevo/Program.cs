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

        SnippetLibrary lib;
        try
        {
            bool isNew = !File.Exists(store.Path);
            lib = store.Load();
            if (isNew) store.Save(lib);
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
