using Abbrevo.Core;
using Xunit;

public class StoreTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), "te-" + Guid.NewGuid().ToString("N"), "snippets.json");
    private static byte[] Xor(byte[] b) => b.Select(x => (byte)(x ^ 0x5A)).ToArray(); // stand-in for DPAPI

    [Fact]
    public void MissingFileGivesDefaults() => Assert.NotEmpty(new SnippetStore(TempFile()).Load().Snippets);

    [Fact]
    public void RoundTripPlain()
    {
        var path = TempFile();
        var store = new SnippetStore(path);
        var lib = new SnippetLibrary { Snippets = { new Snippet { Abbreviation = "x", Text = "line1\nline2" } } };
        store.Save(lib); store.Save(lib); // second save exercises replace path
        var back = store.Load();
        Assert.Equal("line1\nline2", Assert.Single(back.Snippets).Text);
    }

    [Fact]
    public void EncryptedFileHasNoPlaintextAndNoPlainBackup()
    {
        var path = TempFile();
        var store = new SnippetStore(path, Xor, Xor);
        var lib = new SnippetLibrary { Snippets = { new Snippet { Abbreviation = "pw", Text = "SECRET-VALUE" } } };
        store.Save(lib);                // plaintext
        lib.Settings.Encryption = Encryption.WindowsAccount;
        store.Save(lib);                // now encrypted; plaintext .bak must be removed
        Assert.DoesNotContain("SECRET-VALUE", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".bak"));
        Assert.Equal("SECRET-VALUE", store.Load().Snippets[0].Text);
    }
}

public class BackupTests
{
    [Fact]
    public void DueRules()
    {
        var now = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
        Assert.True(BackupService.IsDue(BackupMode.Daily, null, now));
        Assert.False(BackupService.IsDue(BackupMode.Daily, now.AddHours(-23), now));
        Assert.True(BackupService.IsDue(BackupMode.Weekly, now.AddDays(-8), now));
        Assert.False(BackupService.IsDue(BackupMode.OnChange, null, now));
        Assert.False(BackupService.IsDue(BackupMode.Off, null, now));
    }

    [Fact]
    public void CreateRestoreAndPrune()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kq-" + Guid.NewGuid().ToString("N"));
        var store = new SnippetStore(Path.Combine(dir, "snippets.json"));
        store.Save(new SnippetLibrary { Snippets = { new Snippet { Abbreviation = "a", Text = "A" } } });
        var backups = Path.Combine(dir, "b");
        var t = new DateTime(2026, 1, 1, 10, 0, 0);
        for (int i = 0; i < 5; i++) BackupService.Create(store.Path, backups, t.AddMinutes(i));
        BackupService.Create(store.Path, backups, t); // same timestamp: must not overwrite
        File.WriteAllText(Path.Combine(backups, "unrelated.json"), "{}");
        Assert.Equal(6, Directory.GetFiles(backups, BackupService.Prefix + "*").Length);

        Assert.Equal(3, BackupService.Prune(backups, 3));
        Assert.True(File.Exists(Path.Combine(backups, "unrelated.json")));
        var newest = Directory.GetFiles(backups, BackupService.Prefix + "*").Max()!;
        Assert.Equal("A", store.LoadFrom(newest).Snippets[0].Text);
    }

    [Fact]
    public void LoadFromRejectsGarbage()
    {
        var f = Path.GetTempFileName();
        File.WriteAllText(f, "not json");
        Assert.ThrowsAny<Exception>(() => new SnippetStore(f).LoadFrom(f));
    }
}
