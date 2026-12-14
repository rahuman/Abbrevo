namespace Abbrevo.UI;

internal static class AppIcon
{
    /// <summary>Icons are embedded in the exe (assets/*.ico); nothing is loaded from disk.</summary>
    public static Icon Create(bool paused, int size = 0)
    {
        string name = paused ? "abbrevo-paused.ico" : "abbrevo.ico";
        using var s = typeof(AppIcon).Assembly.GetManifestResourceStream(name)!;
        if (size <= 0) size = SystemInformation.SmallIconSize.Width;
        return new Icon(s, size, size);
    }
}
