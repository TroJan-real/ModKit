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

    /// <summary>Kurulum dosyasini %TEMP%'e indirir, yolunu dondurur. Baglanti koparsa kaldigi yerden devam eder
    /// (bazi aglar GitHub indirmelerini birkac MB'ta kesiyor).</summary>
    public static async Task<string> DownloadSetupAsync(UpdateInfo info, IProgress<int>? progress) =>
        await DownloadResumableAsync(info.SetupUrl!, Path.Combine(Path.GetTempPath(), $"ModKit-Setup-{info.Version}.exe"), progress).ConfigureAwait(false);

    public static async Task<string> DownloadResumableAsync(string url, string path, IProgress<int>? progress, int maxStalls = 5)
    {
        var tmp = path + ".part";
        long done = 0, total = 0;
        int last = -1, stalls = 0;
        await using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            while (true)
            {
                var before = done;
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    if (done > 0) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(done, null);
                    using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                    resp.EnsureSuccessStatusCode();
                    if (done > 0 && resp.StatusCode != System.Net.HttpStatusCode.PartialContent)
                    {   // sunucu devam etmeyi desteklemiyor: bastan yaz
                        done = 0; dst.SetLength(0); dst.Position = 0;
                    }
                    if (total == 0) total = resp.Content.Headers.ContentRange?.Length ?? done + (resp.Content.Headers.ContentLength ?? 0);
                    await using var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    var buf = new byte[81920];
                    int n;
                    while ((n = await src.ReadAsync(buf).ConfigureAwait(false)) > 0)
                    {
                        await dst.WriteAsync(buf.AsMemory(0, n)).ConfigureAwait(false);
                        done += n;
                        var pct = total > 0 ? (int)(done * 100 / total) : 0;
                        if (pct != last) { last = pct; progress?.Report(pct); }
                    }
                    if (total == 0 || done >= total) break;
                    throw new IOException("Indirme yarida kaldi.");
                }
                catch (Exception ex) when (ex is IOException or TaskCanceledException || ex is HttpRequestException { StatusCode: null })
                {
                    // ilerleme oldukca sinirsiz, ilerlemeden ust uste maxStalls kez koparsa vazgec
                    stalls = done > before ? 0 : stalls + 1;
                    if (stalls >= maxStalls) throw;
                    await Task.Delay(1000).ConfigureAwait(false);
                }
            }
        }
        File.Move(tmp, path, overwrite: true);
        return path;
    }
}
