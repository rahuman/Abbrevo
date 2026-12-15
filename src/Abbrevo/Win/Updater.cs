using System.Net.Http;
using System.Security.Cryptography;
using Abbrevo.Core;
using Microsoft.Win32;

namespace Abbrevo.Win;

/// <summary>
/// The ONLY code in Abbrevo that uses the network (CI fails a build that uses it anywhere else).
/// It runs only when the user turned on update checks or pressed "Check now", and talks only to GitHub over HTTPS:
/// it asks for the latest release's version, and after the user agrees, downloads the setup and SHA256SUMS.txt.
/// Nothing about the user, their snippets or their typing is sent. The request names only a generic client.
/// </summary>
internal static class Updater
{
    private const string LatestApi = "https://api.github.com/repos/rahuman/Abbrevo/releases/latest";
    private const string ReleasesPage = "https://github.com/rahuman/Abbrevo/releases/latest";
    private const long MaxDownload = 300L * 1024 * 1024;
    private static readonly string[] AllowedHosts = { "api.github.com", "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com" };

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 5 }) { Timeout = TimeSpan.FromSeconds(60) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Abbrevo-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static string ReleasePage => ReleasesPage;

    /// <summary>An administrator can turn update checks off for everyone (HKLM\Software\Policies\Abbrevo, DisableUpdates = 1).</summary>
    public static bool DisabledByPolicy
    {
        get
        {
            try { using var k = Registry.LocalMachine.OpenSubKey(@"Software\Policies\Abbrevo"); return k?.GetValue("DisableUpdates") is int i && i != 0; }
            catch { return false; }
        }
    }

    /// <summary>Installed with the setup (so the setup can replace it), not run from a zip.</summary>
    public static bool InstalledWithSetup =>
        File.Exists(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", "unins000.exe")) && !AppInfo.Portable;

    public static Version Current => UpdateInfo.Normalize(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0));

    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        using var resp = await Http.GetAsync(LatestApi, ct).ConfigureAwait(false);
        Ensure(resp);
        if (!resp.IsSuccessStatusCode) return null;
        return UpdateInfo.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Downloads the setup and checks it against the release's SHA256SUMS.txt. Returns the file path.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo u, IProgress<int>? progress, CancellationToken ct = default)
    {
        if (u.SetupUrl == null || u.SetupName == null || u.SumsUrl == null) throw new InvalidOperationException("This release has no installer to download.");
        if (u.SetupName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new InvalidOperationException("Unexpected file name.");
        var sums = await GetText(u.SumsUrl, ct).ConfigureAwait(false);
        var expected = UpdateInfo.HashFor(sums, u.SetupName) ?? throw new InvalidOperationException("The release has no checksum for the installer.");

        var dir = Path.Combine(Path.GetTempPath(), "Abbrevo-update");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, u.SetupName);
        using (var resp = await Http.GetAsync(Checked(u.SetupUrl), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            Ensure(resp);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? u.SetupSize;
            if (total > MaxDownload) throw new InvalidOperationException("The download is unexpectedly large.");
            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = File.Create(file);
            var buf = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                done += n;
                if (done > MaxDownload) throw new InvalidOperationException("The download is unexpectedly large.");
                await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                if (total > 0) progress?.Report((int)(done * 100 / total));
            }
        }
        string actual;
        await using (var fs = File.OpenRead(file)) actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false)).ToLowerInvariant();
        if (actual != expected)
        {
            File.Delete(file);
            throw new InvalidOperationException("The downloaded installer doesn't match its checksum, so it was deleted.");
        }
        return file;
    }

    /// <summary>Runs the setup as an in-place upgrade. It closes Abbrevo, updates it and starts it again.</summary>
    public static void RunSetup(string file) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, "/SP- /SILENT /NOCANCEL /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS") { UseShellExecute = true })?.Dispose();

    private static async Task<string> GetText(string url, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(Checked(url), ct).ConfigureAwait(false);
        Ensure(resp);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    private static Uri Checked(string url)
    {
        var u = new Uri(url);
        if (u.Scheme != Uri.UriSchemeHttps || !AllowedHosts.Contains(u.Host, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing to download from " + u.Host);
        return u;
    }

    // After redirects, the final address must still be HTTPS on GitHub.
    private static void Ensure(HttpResponseMessage resp)
    {
        var final = resp.RequestMessage?.RequestUri;
        if (final == null || final.Scheme != Uri.UriSchemeHttps || !AllowedHosts.Contains(final.Host, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Update request was redirected away from GitHub.");
    }
}
