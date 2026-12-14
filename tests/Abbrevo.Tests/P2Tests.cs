using System.Globalization;
using Abbrevo.Core;
using Xunit;

namespace Abbrevo.Tests;

public class P2Tests
{
    private static string Exp(string t) => VariableEngine.Expand(t, () => "", new DateTime(2026, 12, 14), CultureInfo.InvariantCulture).Text;

    [Fact]
    public void KeysAndDelaysBecomeParts()
    {
        var parts = Keystrokes.Split(Exp("Hi{key:ctrl+s}{delay:2s}{key:Down 3}x"));
        Assert.Equal(new[] { Keystrokes.PartKind.Text, Keystrokes.PartKind.Key, Keystrokes.PartKind.Delay, Keystrokes.PartKind.Key, Keystrokes.PartKind.Text }, parts.Select(p => p.Kind));
        Assert.Equal("Ctrl+S", parts[1].Value);
        Assert.Equal("2000", parts[2].Value);
        Assert.Equal(("Down", 3), (parts[3].Value, parts[3].Repeat));
        Assert.Equal("Hix", Keystrokes.Strip(Exp("Hi{key:Tab}x")));
    }

    [Fact]
    public void CursorIgnoresKeyMarkers()
    {
        var r = VariableEngine.Expand("a{cursor}b{key:Tab}c", () => "", DateTime.Now);
        Assert.Equal(2, r.CursorLeft);
    }

    [Fact]
    public void InlinesNestedSnippetsAndStopsLoops()
    {
        var map = new Dictionary<string, string> { ["sig"] = "Regards, {snippet:name}", ["name"] = "Faz", ["loop"] = "x{snippet:loop}" };
        string? Find(string a) => map.TryGetValue(a, out var t) ? t : null;
        Assert.Equal("Hi. Regards, Faz", SnippetInliner.Inline("Hi. {snippet:sig}", Find));
        Assert.Equal("xx{snippet:loop}", SnippetInliner.Inline("x{snippet:loop}", Find));
        Assert.Equal("{snippet:none}", SnippetInliner.Inline("{snippet:none}", Find));
    }

    [Fact]
    public void FindsDuplicatesAndUnused()
    {
        var now = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
        var a = new Snippet { Abbreviation = "a", Text = "same", CreatedUtc = now.AddYears(-1) };
        var b = new Snippet { Abbreviation = "b", Text = "same", CreatedUtc = now };
        var c = new Snippet { Abbreviation = "a", Text = "other", LastUsedUtc = now };
        var d = new Snippet { Abbreviation = "d", Text = "unique" };
        var dup = SnippetStats.Duplicates(new[] { a, b, c, d });
        Assert.Equal(3, dup.Count);
        Assert.DoesNotContain(d, dup);
        Assert.True(SnippetStats.IsUnused(a, now));
        Assert.False(SnippetStats.IsUnused(b, now)); // new
        Assert.False(SnippetStats.IsUnused(c, now)); // used recently
    }

    [Theory]
    [InlineData("https://example.com/x", "link")]
    [InlineData("someone@example.org", "email")]
    [InlineData(@"C:\Users\me\file.txt", "path")]
    [InlineData(@"\\server\share", "path")]
    [InlineData("1,234.50", "number")]
    [InlineData("hello world", "")]
    public void TagsClips(string text, string kind) => Assert.Equal(kind, ClipKind.Of(text));

    [Fact]
    public void SuggestsRepeatedPhrasesOnce()
    {
        var t = new PhraseTracker();
        string? last = null;
        for (int round = 0; round < 4; round++)
            foreach (var ch in "Thanks for getting back to me so quickly.")
            {
                var r = t.Feed(ch);
                if (r != null) { Assert.Null(last); last = r; }
            }
        Assert.Equal("Thanks for getting back to me so quickly.", last);
        foreach (var ch in "too short.") Assert.Null(t.Feed(ch));
    }

    [Fact]
    public void TrashAndHistory()
    {
        var lib = new SnippetLibrary();
        var s = new Snippet { Abbreviation = "x", Text = "one" };
        lib.Snippets.Add(s);
        SnippetLibrary.RecordVersion(s, "x", "two", "", DateTime.UtcNow);
        s.Text = "two";
        SnippetLibrary.RecordVersion(s, "x", "two", "", DateTime.UtcNow); // unchanged: no version
        Assert.Single(s.History);
        Assert.Equal("one", s.History[0].Text);

        var now = DateTime.UtcNow;
        lib.MoveToTrash(s, now.AddDays(-31));
        Assert.Empty(lib.Snippets);
        lib.RestoreFromTrash(lib.Trash[0]);
        Assert.Single(lib.Snippets);
        lib.MoveToTrash(s, now.AddDays(-31));
        lib.PurgeTrash(now);
        Assert.Empty(lib.Trash);
    }

    [Fact]
    public void SharedFlagIsNotSaved()
    {
        var json = SnippetIO.ToJson(new[] { new Snippet { Abbreviation = "t", Shared = true } });
        Assert.DoesNotContain("Shared", json);
    }
}

public class ClipSearchTests
{
    [Fact]
    public void FiltersByKind()
    {
        var h = new ClipboardHistory();
        h.Add("https://a.example/x", "", DateTime.UtcNow);
        h.Add("hello link", "", DateTime.UtcNow);
        h.Add("me@example.com", "", DateTime.UtcNow);
        Assert.Single(h.Search("link:"));
        Assert.Single(h.Search("email:example"));
        Assert.Single(h.Search("hello"));
    }
}
