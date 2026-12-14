using Abbrevo.Core;
using Xunit;

public class ClipboardTests
{
    private static readonly DateTime T = new(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NewestFirstAndDeduplicated()
    {
        var h = new ClipboardHistory();
        h.Add("a", "x", T); h.Add("b", "x", T); h.Add("a", "y", T);
        Assert.Equal(new[] { "a", "b" }, h.Items.Select(e => e.Text));
        Assert.Equal("y", h.Items[0].App);
    }

    [Fact]
    public void CapKeepsPinned()
    {
        var h = new ClipboardHistory { Max = 2 };
        h.Add("old", "", T);
        h.TogglePin(h.Items[0]);
        h.Add("1", "", T); h.Add("2", "", T); h.Add("3", "", T);
        Assert.Equal(new[] { "3", "2", "old" }, h.Items.Select(e => e.Text));
    }

    [Fact]
    public void PinSurvivesRecopy()
    {
        var h = new ClipboardHistory();
        h.Add("a", "", T); h.TogglePin(h.Items[0]); h.Add("b", "", T); h.Add("a", "", T);
        Assert.True(h.Items[0].Pinned);
    }

    [Fact]
    public void IgnoresBlankAndHuge()
    {
        var h = new ClipboardHistory();
        Assert.False(h.Add("   ", "", T));
        Assert.False(h.Add(new string('x', ClipboardHistory.MaxTextLength + 1), "", T));
    }

    [Fact]
    public void ClearKeepsPinnedWhenAsked()
    {
        var h = new ClipboardHistory();
        h.Add("a", "", T); h.Add("b", "", T); h.TogglePin(h.Items[0]);
        h.Clear(keepPinned: true);
        Assert.Equal("b", Assert.Single(h.Items).Text);
        h.Clear(keepPinned: false);
        Assert.Empty(h.Items);
    }

    [Fact]
    public void SearchAndRoundTrip()
    {
        var h = new ClipboardHistory();
        h.Add("Hello world", "", T); h.Add("other", "", T);
        Assert.Single(h.Search("WORLD"));
        var h2 = new ClipboardHistory();
        h2.Load(h.Serialize());
        Assert.Equal(h.Items.Select(e => e.Text), h2.Items.Select(e => e.Text));
    }

    [Theory]
    [InlineData("Tr0ub4dor&3x", true)]
    [InlineData("sk-abc123", true)]
    [InlineData("ghp_ABCdef123", true)]
    [InlineData("hello world", false)]
    [InlineData("https://Example.com/Path1?a=b", false)]
    [InlineData("name@example.com", false)]
    [InlineData("password", false)]
    [InlineData("2026-12-14", false)]
    public void SecretHeuristic(string text, bool secret) => Assert.Equal(secret, ClipboardHistory.LooksSecret(text));
}
