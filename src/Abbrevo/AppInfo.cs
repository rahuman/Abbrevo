namespace Abbrevo;

internal static class AppInfo
{
    public const string Name = "Abbrevo";

    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);

    public static string BackupDir(Core.AppSettings s) =>
        string.IsNullOrWhiteSpace(s.BackupFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Name + " Backups")
            : Environment.ExpandEnvironmentVariables(s.BackupFolder.Trim());

    /// <summary>Names used by pre-release builds, newest first.</summary>
    public static readonly string[] LegacyNames = { "KeyQuill", "TextExpander" };

    /// <summary>Moves a pre-release data folder over once.</summary>
    public static void MigrateLegacyData()
    {
        try
        {
            if (Directory.Exists(DataDir)) return;
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var legacy = LegacyNames.Select(n => Path.Combine(appData, n)).FirstOrDefault(Directory.Exists);
            if (legacy != null) Directory.Move(legacy, DataDir);
        }
        catch { /* fall back to a fresh library */ }
    }
}
