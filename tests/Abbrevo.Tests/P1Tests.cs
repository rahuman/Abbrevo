using System.Globalization;
using Abbrevo.Core;
using Xunit;

public class P1Tests
{
    private static Matcher Make(params Snippet[] s) { var m = new Matcher(); m.Configure(s, new AppSettings().EndChars); return m; }
    private static MatchResult? Type(Matcher m, string keys) { foreach (var c in keys) { var r = m.Feed(c); if (r != null) return r; } return null; }
    private static readonly DateTime Now = new(2026, 12, 14, 9, 5, 0); // a Monday
    private static string X(string t, Dictionary<string, string>? a = null) => VariableEngine.Expand(t, () => "", Now, CultureInfo.InvariantCulture, a).Text;

    [Fact]
    public void SharedAbbreviationReturnsAllCandidates()
    {
        var r = Type(Make(new Snippet { Abbreviation = "addr", Text = "home" }, new Snippet { Abbreviation = "addr", Text = "work" }), "addr ");
        Assert.Equal(2, r!.Value.Candidates.Length);
    }

    [Fact]
    public void InsideWordsOption()
    {
        Assert.Null(Type(Make(new Snippet { Abbreviation = "ing" }), "testing "));
        Assert.NotNull(Type(Make(new Snippet { Abbreviation = "ing", InsideWords = true }), "testing "));
    }

    [Fact]
    public void AppScopeOnlyAndExcept()
    {
        var m = Make(new Snippet { Abbreviation = "sig", AppsMode = AppsMode.Only, Apps = "outlook, Thunderbird.exe" });
        m.Process = "notepad"; Assert.Null(Type(m, "sig "));
        m.Process = "OUTLOOK"; Assert.NotNull(Type(m, "sig "));
        m.Process = "chrome"; m.Title = "Inbox - Thunderbird"; Assert.NotNull(Type(m, "sig "));
        var e = Make(new Snippet { Abbreviation = "sig", AppsMode = AppsMode.Except, Apps = "code" });
        e.Process = "code"; Assert.Null(Type(e, "sig "));
    }

    [Fact]
    public void FoldersDisableAndInheritScope()
    {
        var snippets = new[]
        {
            new Snippet { Abbreviation = "a", Folder = "Work/Email" },
            new Snippet { Abbreviation = "b", Folder = "Home" },
            new Snippet { Abbreviation = "c", Folder = "Work", AppsMode = AppsMode.All },
        };
        var folders = new[]
        {
            new FolderOptions { Name = "Home", Enabled = false },
            new FolderOptions { Name = "Work", AppsMode = AppsMode.Only, Apps = "outlook" },
        };
        var r = Scope.Resolve(snippets, folders);
        Assert.Equal(new[] { "a", "c" }, r.Select(s => s.Abbreviation));
        Assert.Equal(AppsMode.Only, r[0].AppsMode);  // inherited from Work
        Assert.Equal(AppsMode.All, r[1].AppsMode);   // own rule wins
    }

    [Theory]
    [InlineData("brb", "be right back")]
    [InlineData("Brb", "Be right back")]
    [InlineData("BRB", "BE RIGHT BACK")]
    public void CaseAdapt(string typed, string expected) => Assert.Equal(expected, CaseAdapter.Apply("be right back", typed, "brb", CultureInfo.InvariantCulture));

    [Fact]
    public void AdaptCaseMatchesAnyCase() => Assert.Equal("BRB", Type(Make(new Snippet { Abbreviation = "brb", AdaptCase = true }), "BRB ")!.Value.Typed);

    [Theory]
    [InlineData("{date+3d:yyyy-MM-dd}", "2026-12-17")]
    [InlineData("{date-1w:yyyy-MM-dd}", "2026-12-07")]
    [InlineData("{date+1m:yyyy-MM-dd}", "2027-01-14")]
    [InlineData("{date+1y-1d:yyyy-MM-dd}", "2027-12-13")]
    [InlineData("{time+2h:HH:mm}", "11:05")]
    [InlineData("{date@mon:yyyy-MM-dd}", "2026-12-21")]
    [InlineData("{date@fri:yyyy-MM-dd}", "2026-12-18")]
    [InlineData("{date@eom:yyyy-MM-dd}", "2026-12-31")]
    [InlineData("{date+1m@som:yyyy-MM-dd}", "2027-01-01")]
    public void DateMaths(string t, string expected) => Assert.Equal(expected, X(t));

    [Fact]
    public void FormFieldsExtractedOnceAndFilled()
    {
        const string t = "Dear {choice:Title=Mr/Ms} {input:Name},{enter}{check:PS=P.S. Call me}Bye {input:Name} on {pickdate:When=dd/MM}";
        var f = FormParser.Extract(t);
        Assert.Equal(new[] { "Title", "Name", "PS", "When" }, f.Select(x => x.Label));
        Assert.Equal(new[] { "Mr", "Ms" }, f[0].Options);
        Assert.Equal("P.S. Call me", f[2].Default);
        var a = new Dictionary<string, string> { ["Title"] = "Ms", ["Name"] = "Lee", ["PS"] = "", ["When"] = "01/02" };
        Assert.Equal("Dear Ms Lee,\nBye Lee on 01/02", X(t, a));
    }

    [Fact]
    public void FormDefaultsWithoutAnswers() => Assert.Equal("Hi there, Mr", X("Hi {input:Who=there}, {choice:T=Mr/Ms}"));

    [Fact]
    public void CsvRoundTripWithQuotesAndNewlines()
    {
        var s = new[] { new Snippet { Abbreviation = "a", Text = "line1\nhe said \"hi\", ok", Folder = "Work", Instant = true } };
        var back = SnippetIO.FromCsv(SnippetIO.ToCsv(s));
        Assert.Equal(s[0].Text, back[0].Text);
        Assert.Equal("Work", back[0].Folder);
        Assert.True(back[0].Instant);
    }

    [Fact]
    public void TxtImport()
    {
        var l = SnippetIO.FromTxt("# comment\nbrb\tbe right back\nsig = Regards,\\nMe\n\nbad line");
        Assert.Equal(2, l.Count);
        Assert.Equal("Regards,\nMe", l[1].Text);
    }

    [Fact]
    public void HtmlIsEscaped() => Assert.DoesNotContain("<script>", SnippetIO.ToHtml(new[] { new Snippet { Abbreviation = "x", Text = "<script>" } }, "t"));
}
