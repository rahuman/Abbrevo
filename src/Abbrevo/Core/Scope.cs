namespace Abbrevo.Core;

/// <summary>Decides whether a snippet is active in the current app (process name or window title).</summary>
public static class Scope
{
    public static IEnumerable<string> Entries(string apps) =>
        apps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(a => a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a[..^4] : a)
            .Where(a => a.Length > 0);

    /// <summary>An entry matches the process name exactly, or appears in the window title (case-insensitive).</summary>
    public static bool Matches(string apps, string process, string title) =>
        Entries(apps).Any(e => e.Equals(process, StringComparison.OrdinalIgnoreCase)
                            || (title.Length > 0 && title.Contains(e, StringComparison.OrdinalIgnoreCase)));

    public static bool Allows(AppsMode mode, string apps, string process, string title) => mode switch
    {
        AppsMode.Only => Matches(apps, process, title),
        AppsMode.Except => !Matches(apps, process, title),
        _ => true,
    };

    /// <summary>
    /// Copies of the enabled snippets in enabled folders, with folder app rules resolved into each copy.
    /// A folder is off if it or any parent folder is off.
    /// </summary>
    public static List<Snippet> Resolve(IEnumerable<Snippet> snippets, IEnumerable<FolderOptions> folders)
    {
        var map = folders.GroupBy(f => Norm(f.Name)).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var result = new List<Snippet>();
        foreach (var s in snippets)
        {
            if (!s.Enabled) continue;
            var chain = Chain(Norm(s.Folder)).Select(n => map.GetValueOrDefault(n)).Where(f => f != null).ToList();
            if (chain.Any(f => !f!.Enabled)) continue;
            var c = s.Clone();
            if (c.AppsMode == AppsMode.Inherit)
            {
                var rule = chain.LastOrDefault(f => f!.AppsMode is AppsMode.Only or AppsMode.Except); // nearest folder rule
                c.AppsMode = rule?.AppsMode ?? AppsMode.All;
                c.Apps = rule?.Apps ?? "";
            }
            result.Add(c);
        }
        return result;
    }

    public static string Norm(string folder) => string.Join('/', folder.Split('/', '\\').Select(p => p.Trim()).Where(p => p.Length > 0));

    /// <summary>"A/B/C" → "A", "A/B", "A/B/C" (outermost first).</summary>
    public static IEnumerable<string> Chain(string folder)
    {
        if (folder.Length == 0) yield break;
        var parts = folder.Split('/');
        for (int i = 1; i <= parts.Length; i++) yield return string.Join('/', parts.Take(i));
    }
}
