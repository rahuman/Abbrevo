namespace Abbrevo;

internal static class AppInfo
{
    public const string Name = "Abbrevo";

    private static readonly string ExeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    /// <summary>
    /// Portable mode: a file named "portable" (or portable.txt) next to Abbrevo.exe keeps all data in a Data folder
    /// beside it (e.g. on a USB stick) instead of the Windows profile.
    /// </summary>
    public static bool Portable { get; } =
        File.Exists(Path.Combine(ExeDir, "portable")) || File.Exists(Path.Combine(ExeDir, "portable.txt"));

    public static string DataDir { get; } = Portable
        ? Path.Combine(ExeDir, "Data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);

    public static string BackupDir(Core.AppSettings s) =>
        string.IsNullOrWhiteSpace(s.BackupFolder)
            ? Portable ? Path.Combine(ExeDir, "Backups") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Name + " Backups")
            : Environment.ExpandEnvironmentVariables(s.BackupFolder.Trim());

    /// <summary>Names used by pre-release builds, newest first.</summary>
    public static readonly string[] LegacyNames = { "KeyQuill", "TextExpander" };

    /// <summary>Moves a pre-release data folder over once.</summary>
    public static void MigrateLegacyData()
    {
        try
        {
            if (Portable || Directory.Exists(DataDir)) return;
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var legacy = LegacyNames.Select(n => Path.Combine(appData, n)).FirstOrDefault(Directory.Exists);
            if (legacy != null) Directory.Move(legacy, DataDir);
        }
        catch { /* fall back to a fresh library */ }
    }
}
