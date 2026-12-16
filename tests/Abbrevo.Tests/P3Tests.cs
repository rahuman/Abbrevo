using System.Globalization;
using Abbrevo.Core;
using Xunit;

namespace Abbrevo.Tests;

public class P3Tests
{
    private static string Exp(string t) => VariableEngine.Expand(t, () => "", DateTime.Now, CultureInfo.InvariantCulture).Text;

    [Theory]
    [InlineData("{calc:12*3+1}", "37")]
    [InlineData("{calc:(2+3)*4}", "20")]
    [InlineData("{calc:2^3^2}", "512")]
    [InlineData("{calc:-5+2}", "-3")]
    [InlineData("{calc:100/3|0.00}", "33.33")]
    [InlineData("{calc:1,000 * 2}", "2000")]
    [InlineData("{calc:10/4}", "2.5")]
    [InlineData("{calc:1/0}", "{calc:1/0}")]
    [InlineData("{calc:2+}", "{calc:2+}")]
    [InlineData("{calc:Process.Start}", "{calc:Process.Start}")]
    public void Calculates(string t, string expected) => Assert.Equal(expected, Exp(t));

    [Fact]
    public void RandomStaysInRange()
    {
        for (int i = 0; i < 200; i++)
        {
            int v = int.Parse(Exp("{random:1-6}"));
            Assert.InRange(v, 1, 6);
            Assert.Contains(Exp("{random:a|b|c}"), new[] { "a", "b", "c" });
        }
        Assert.Equal("{random:x}", Exp("{random:x}"));
    }
}

public class LaunchTests
{
    [Fact]
    public void RunTokensBecomeActions()
    {
        var t = VariableEngine.Expand("Open {open:https://example.com} and {run:notepad.exe|x.txt}", () => "", DateTime.Now).Text;
        Assert.Equal(new[] { "https://example.com", "notepad.exe|x.txt" }, Keystrokes.RunTargets(t));
        Assert.Equal("Open  and ", Keystrokes.Strip(t));
        Assert.True(Keystrokes.HasActions(t));
    }
}

public class CompletionTests
{
    private static void Type(WordCompleter w, string s) { foreach (var c in s) w.Feed(c); }

    [Fact]
    public void CompletesWordsSeenTwice()
    {
        var w = new WordCompleter();
        Type(w, "environment ");
        Type(w, "envi");
        Assert.Null(w.Suggestion);          // seen once only
        w.Reset();
        Type(w, "environment ");
        Type(w, "envi");
        Assert.Equal("ronment", w.Suggestion);
        Type(w, "x");
        Assert.Null(w.Suggestion);
        w.Feed('\b');
        Assert.Equal("ronment", w.Suggestion);
        Type(w, "ronme");
        Assert.Null(w.Suggestion);          // fewer than 3 letters left
    }

    [Fact]
    public void AutocorrectListIsSane()
    {
        var list = Autocorrect.Snippets();
        Assert.True(list.Count > 100);
        Assert.Equal(list.Count, list.Select(s => s.Abbreviation).Distinct().Count());
        Assert.All(list, s => Assert.True(s.AdaptCase && s.Shared && !s.Abbreviation.Contains(' ')));
        Assert.Contains(list, s => s.Abbreviation == "teh" && s.Text == "the");
    }
}

public class MasterPasswordTests
{
    [Fact]
    public void RoundTripsAndRejectsWrongPassword()
    {
        var k = PasswordKey.Create("correct horse", rounds: 20_000);
        var blob = k.Encrypt(System.Text.Encoding.UTF8.GetBytes("secret"));
        Assert.NotNull(PasswordKey.TryUnlock(blob, "correct horse", out var plain));
        Assert.Equal("secret", System.Text.Encoding.UTF8.GetString(plain));
        Assert.Null(PasswordKey.TryUnlock(blob, "wrong", out _));
        blob[^1] ^= 1; // tampered
        Assert.Null(PasswordKey.TryUnlock(blob, "correct horse", out _));
    }

    [Fact]
    public void StoreSwitchesModesWithoutLosingData()
    {
        var dir = Path.Combine(Path.GetTempPath(), "abbrevo-pw-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "snippets.json");
        // fake "Windows account" protection so the test runs anywhere
        static byte[] Flip(byte[] b) => b.Select(x => (byte)(x ^ 0x5A)).ToArray();
        var store = new SnippetStore(file, Flip, Flip);
        var lib = SnippetLibrary.CreateDefault();
        lib.Settings.Encryption = Encryption.WindowsAccount;
        store.Save(lib);

        store.Key = PasswordKey.Create("pa55word!", rounds: 20_000);
        lib.Settings.Encryption = Encryption.MasterPassword;
        store.Save(lib);
        Assert.True(SnippetStore.IsPasswordFile(file));
        Assert.DoesNotContain("brb", File.ReadAllText(file));
        Assert.False(File.Exists(file + ".bak")); // less-protected previous copy removed

        var reopen = new SnippetStore(file, Flip, Flip);
        int asked = 0;
        reopen.AskPassword = (_, wrong) => ++asked == 1 ? "nope" : asked == 2 ? "pa55word!" : null;
        var back = reopen.Load();
        Assert.Equal(2, asked);
        Assert.Equal(lib.Snippets.Count, back.Snippets.Count);
        Assert.NotNull(reopen.Key);

        back.Settings.Encryption = Encryption.None;
        reopen.Save(back);
        Assert.Contains("brb", File.ReadAllText(file));

        var cancel = new SnippetStore(file) { AskPassword = (_, _) => null };
        store.Save(lib); // password again (store still has the key)
        Assert.Throws<OperationCanceledException>(() => cancel.Load());
        Directory.Delete(dir, true);
    }

    [Fact]
    public void OldEncryptFlagUpgrades()
    {
        var dir = Path.Combine(Path.GetTempPath(), "abbrevo-up-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "snippets.json");
        File.WriteAllText(file, "{\"Settings\":{\"Encrypt\":true},\"Snippets\":[]}");
        Assert.Equal(Encryption.WindowsAccount, new SnippetStore(file).Load().Settings.Encryption);
        Directory.Delete(dir, true);
    }
}

public class UpdateTests
{
    private const string Json = """
    {"tag_name":"v0.8.0","html_url":"https://github.com/rahuman/Abbrevo/releases/tag/v0.8.0","draft":false,"prerelease":false,
     "assets":[{"name":"Abbrevo-0.8.0-setup.exe","browser_download_url":"https://github.com/rahuman/Abbrevo/releases/download/v0.8.0/Abbrevo-0.8.0-setup.exe","size":123},
               {"name":"SHA256SUMS.txt","browser_download_url":"https://github.com/rahuman/Abbrevo/releases/download/v0.8.0/SHA256SUMS.txt","size":9}]}
    """;

    [Fact]
    public void ParsesLatestRelease()
    {
        var u = UpdateInfo.Parse(Json)!;
        Assert.Equal(new Version(0, 8, 0), u.Version);
        Assert.Equal("Abbrevo-0.8.0-setup.exe", u.SetupName);
        Assert.NotNull(u.SumsUrl);
        Assert.True(u.IsNewerThan(new Version(0, 7, 1, 0)));
        Assert.False(u.IsNewerThan(new Version(0, 8, 0, 0)));
        Assert.Null(UpdateInfo.Parse(Json.Replace("\"prerelease\":false", "\"prerelease\":true")));
        Assert.Null(UpdateInfo.Parse("not json"));
    }

    [Fact]
    public void FindsHash()
    {
        var h = new string('a', 64);
        Assert.Equal(h, UpdateInfo.HashFor($"{new string('b', 64)}  other.zip\n{h.ToUpperInvariant()}  Abbrevo-0.8.0-setup.exe\n", "Abbrevo-0.8.0-setup.exe"));
        Assert.Null(UpdateInfo.HashFor("xyz  Abbrevo-0.8.0-setup.exe", "Abbrevo-0.8.0-setup.exe"));
    }

    [Fact]
    public void WeeklyAndTags()
    {
        var now = DateTime.UtcNow;
        Assert.True(UpdateInfo.IsDue(null, now));
        Assert.False(UpdateInfo.IsDue(now.AddDays(-2), now));
        Assert.False(UpdateInfo.TryVersion("v1.0.0-beta", out _));
    }

public class TypingSpeedTests
{
    [Fact]
    public void DelayIsClamped()
    {
        var s = new AppSettings();
        Assert.Equal(4, s.KeyDelay);
        s.KeyDelayMs = 500; Assert.Equal(AppSettings.MaxKeyDelayMs, s.KeyDelay);
        s.KeyDelayMs = -3; Assert.Equal(0, s.KeyDelay);
        Assert.All(AppSettings.KeyDelayPresets, p => Assert.InRange(p, 0, AppSettings.MaxKeyDelayMs));
    }
}
}
