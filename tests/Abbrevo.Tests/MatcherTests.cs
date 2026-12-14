using Abbrevo.Core;
using Xunit;

public class MatcherTests
{
    private static Matcher Make(params Snippet[] s) { var m = new Matcher(); m.Configure(s, new AppSettings().EndChars); return m; }
    private static MatchResult? Type(Matcher m, string keys) { MatchResult? r = null; foreach (var c in keys) { r = m.Feed(c); if (r != null) return r; } return r; }

    [Fact]
    public void ExpandsOnEndingChar()
    {
        var m = Make(new Snippet { Abbreviation = "brb", Text = "be right back" });
        var r = Type(m, "ok brb ");
        Assert.NotNull(r);
        Assert.Equal(3, r!.Value.Backspaces);
        Assert.Equal(' ', r.Value.EndChar);
    }

    [Fact]
    public void RequiresWordBoundary() => Assert.Null(Type(Make(new Snippet { Abbreviation = "brb" }), "xbrb "));

    [Fact]
    public void SymbolPrefixedAbbrevIgnoresBoundary()
    {
        var r = Type(Make(new Snippet { Abbreviation = ";sig", Instant = true }), "abc;sig");
        Assert.NotNull(r);
        Assert.Equal(3, r!.Value.Backspaces); // last char is suppressed
        Assert.Null(r.Value.EndChar);
    }

    [Fact]
    public void BackspaceEditsBuffer()
    {
        var m = Make(new Snippet { Abbreviation = "brb" });
        Type(m, "brx"); m.Backspace();
        Assert.NotNull(Type(m, "b "));
    }

    [Fact]
    public void ResetClearsBuffer()
    {
        var m = Make(new Snippet { Abbreviation = "brb" });
        Type(m, "br"); m.Reset();
        Assert.Null(Type(m, "b "));
    }

    [Fact]
    public void CaseSensitivity()
    {
        Assert.Null(Type(Make(new Snippet { Abbreviation = "brb" }), "BRB "));
        Assert.NotNull(Type(Make(new Snippet { Abbreviation = "brb", CaseSensitive = false }), "BRB "));
    }

    [Fact]
    public void LongestMatchWins()
    {
        var r = Type(Make(new Snippet { Abbreviation = "b" }, new Snippet { Abbreviation = ".b" }), "x .b ");
        Assert.Equal(".b", r!.Value.Snippet.Abbreviation);
    }

    [Fact]
    public void DisabledSnippetsIgnored() => Assert.Null(Type(Make(new Snippet { Abbreviation = "brb", Enabled = false }), "brb "));
}
