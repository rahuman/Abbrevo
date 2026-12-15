using System.Globalization;
using System.Text.Json;

namespace Abbrevo.Core;

/// <summary>What the latest GitHub release offers. Parsing only: the download code lives in Win/Updater.cs.</summary>
public sealed record UpdateInfo(Version Version, string Tag, string PageUrl, string? SetupUrl, string? SetupName, long SetupSize, string? SumsUrl)
{
    /// <summary>Reads GitHub's "latest release" JSON. Null if it isn't a usable release.</summary>
    public static UpdateInfo? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) return null;
            if (r.TryGetProperty("prerelease", out var p) && p.GetBoolean()) return null;
            var tag = r.GetProperty("tag_name").GetString() ?? "";
            if (!TryVersion(tag, out var v)) return null;
            string page = r.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            string? setupUrl = null, setupName = null, sums = null;
            long size = 0;
            if (r.TryGetProperty("assets", out var assets))
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString() ?? "";
                    var url = a.GetProperty("browser_download_url").GetString() ?? "";
                    if (name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase)) { setupName = name; setupUrl = url; size = a.TryGetProperty("size", out var s) ? s.GetInt64() : 0; }
                    else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) sums = url;
                }
            return new UpdateInfo(v, tag, page, setupUrl, setupName, size, sums);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    /// <summary>"v1.2.3" or "1.2" → Version. Pre-release suffixes ("-beta") are not accepted.</summary>
    public static bool TryVersion(string tag, out Version v)
    {
        var t = tag.Trim().TrimStart('v', 'V');
        if (Version.TryParse(t, out var parsed) && !t.Contains('-')) { v = Normalize(parsed); return true; }
        v = new Version(0, 0);
        return false;
    }

    public static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    public bool IsNewerThan(Version current) => Version > Normalize(current);

    /// <summary>Finds the SHA-256 for a file in a "hash  name" list (sha256sum format). Lower-case hex, or null.</summary>
    public static string? HashFor(string sums, string fileName)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].Trim().TrimStart('*').Equals(fileName, StringComparison.OrdinalIgnoreCase)
                && parts[0].Length == 64 && parts[0].All(Uri.IsHexDigit))
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    /// <summary>Weekly automatic check (manual checks are always allowed).</summary>
    public static bool IsDue(DateTime? lastUtc, DateTime nowUtc) => lastUtc == null || nowUtc - lastUtc.Value >= TimeSpan.FromDays(7);

    public override string ToString() => Version.ToString(3);
}
