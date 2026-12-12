using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace ModKit.Core;

public record UpdateInfo(Version Version, string PageUrl, string? SetupUrl, string Notes);

/// <summary>GitHub'daki son release'i okur; kurulu surumden yeniyse bilgisini dondurur.</summary>
public static class UpdateChecker
{
    public const string Repo = "TroJan-real/ModKit";
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("ModKit-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static Version Current
    {
        get { var v = typeof(UpdateChecker).Assembly.GetName().Version ?? new Version(0, 0, 0); return new Version(v.Major, v.Minor, Math.Max(v.Build, 0)); }
    }

    /// <summary>Yeni surum yoksa, depo erisilemezse ya da ag yoksa null.</summary>
    public static async Task<UpdateInfo?> CheckAsync()
    {
        try
        {
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest").ConfigureAwait(false);
            return Parse(json, Current);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    public static UpdateInfo? Parse(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) return null;
        if (r.TryGetProperty("prerelease", out var p) && p.GetBoolean()) return null;
        var tag = r.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? "";
        if (!Version.TryParse(tag, out var ver)) return null;
        ver = new Version(ver.Major, ver.Minor, Math.Max(ver.Build, 0));
        if (ver <= current) return null;

        string? setup = null;
        if (r.TryGetProperty("assets", out var assets))
            foreach (var a in assets.EnumerateArray())
                if (a.GetProperty("name").GetString() is { } n && n.StartsWith("ModKit-Setup", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    setup = a.GetProperty("browser_download_url").GetString();

        return new UpdateInfo(ver, r.GetProperty("html_url").GetString() ?? $"https://github.com/{Repo}/releases",
            setup, r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
    }

    /// <summary>Kurulum dosyasini %TEMP%'e indirir, yolunu dondurur.</summary>
    public static async Task<string> DownloadSetupAsync(UpdateInfo info, IProgress<int>? progress)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ModKit-Setup-{info.Version}.exe");
        using var resp = await Http.GetAsync(info.SetupUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? 0;
        var tmp = path + ".part";
        await using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
        await using (var dst = File.Create(tmp))
        {
            var buf = new byte[81920];
            long done = 0; int last = -1, n;
            while ((n = await src.ReadAsync(buf).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n)).ConfigureAwait(false);
                done += n;
                var pct = total > 0 ? (int)(done * 100 / total) : 0;
                if (pct != last) { last = pct; progress?.Report(pct); }
            }
        }
        File.Move(tmp, path, overwrite: true);
        return path;
    }
}
