namespace Abbrevo.Core;

/// <summary>
/// Copies the library file, exactly as stored (so encrypted libraries stay encrypted), into a backup folder
/// as abbrevo-backup-yyyyMMdd-HHmmss.json, and prunes old copies.
/// </summary>
public static class BackupService
{
    public const string Prefix = "abbrevo-backup-";

    public static bool IsDue(BackupMode mode, DateTime? lastUtc, DateTime nowUtc) => mode switch
    {
        BackupMode.Daily => lastUtc == null || nowUtc - lastUtc.Value >= TimeSpan.FromDays(1),
        BackupMode.Weekly => lastUtc == null || nowUtc - lastUtc.Value >= TimeSpan.FromDays(7),
        _ => false,
    };

    public static string Create(string sourceFile, string folder, DateTime nowLocal)
    {
        Directory.CreateDirectory(folder);
        string name = Prefix + nowLocal.ToString("yyyyMMdd-HHmmss");
        string dest = Path.Combine(folder, name + ".json");
        for (int i = 2; File.Exists(dest); i++) dest = Path.Combine(folder, $"{name}-{i}.json");
        File.Copy(sourceFile, dest);
        return dest;
    }

    /// <summary>Deletes all but the newest <paramref name="keep"/> backups. Only touches files this app created.</summary>
    public static int Prune(string folder, int keep)
    {
        if (keep <= 0 || !Directory.Exists(folder)) return 0;
        var old = new DirectoryInfo(folder).GetFiles(Prefix + "*.json")
            .OrderByDescending(f => f.Name, StringComparer.Ordinal) // timestamped names sort chronologically
            .Skip(keep).ToList();
        foreach (var f in old) f.Delete();
        return old.Count;
    }
}
