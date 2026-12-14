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
