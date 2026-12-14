using System.Globalization;
using Abbrevo.Core;
using Xunit;

public class VariableTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 5, 0);
    private static VariableEngine.Result X(string t, string clip = "CLIP") => VariableEngine.Expand(t, () => clip, Now, CultureInfo.InvariantCulture);

    [Fact] public void DateFormat() => Assert.Equal("2026-12-13", X("{date:yyyy-MM-dd}").Text);
    [Fact] public void TimeFormat() => Assert.Equal("09:05", X("{time:HH:mm}").Text);
    [Fact] public void Clipboard() => Assert.Equal("[CLIP]", X("[{clipboard}]").Text);
    [Fact] public void EnterTab() => Assert.Equal("a\n\tb", X("a{enter}{tab}b").Text);
    [Fact] public void UnknownKeptLiteral() => Assert.Equal("{nope} x", X("{nope} x").Text);
    [Fact] public void EscapedBrace() => Assert.Equal("{date}", X("{{date}").Text);
    [Fact] public void UnclosedBrace() => Assert.Equal("a {b", X("a {b").Text);

    [Fact]
    public void CursorCountsFromEnd()
    {
        var r = X("Hi {cursor}!\r\nBye");
        Assert.Equal("Hi !\nBye", r.Text);
        Assert.Equal(5, r.CursorLeft); // "!", newline, "B","y","e"
    }

    [Fact] public void NoCursorMeansZero() => Assert.Equal(0, X("abc").CursorLeft);
    [Fact] public void SurrogatePairCountsOnce() => Assert.Equal(1, X("{cursor}😀").CursorLeft);
    [Fact] public void ClipboardFailureIsEmpty() => Assert.Equal("", VariableEngine.Expand("{clipboard}", () => throw new Exception(), Now).Text);
}
