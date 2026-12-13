using System.IO;
using System.IO.Pipes;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ModKit.Core;

public record SiteLink(long ModId, long FileId);
public record SiteModFile(long Id, string Name, string Version, long Size, string Sha256);
public record SiteMod(long Id, string Title, string Game, string Author, SiteModFile File);

/// <summary>
/// Sitedeki "ModKit ile kur" dugmesi: modkit://install?mod=12&amp;file=34.
/// Baglantidan sadece iki sayi alinir; dosya her zaman Account.Site'dan iner ve SHA-256'si dogrulanir.
/// Kotu niyetli bir sayfa da modkit:// acabilecegi icin kurulum her seferinde kullaniciya sorulur.
/// </summary>
public static class SiteMods
{
    public const string Scheme = "modkit";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    // Kullanicinin SID'i (string.GetHashCode her surecte farkli oldugu icin kullanilamaz)
    static string PipeName => "ModKit-link-" + (System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName);

    public static SiteLink? Parse(string? arg)
    {
        if (string.IsNullOrWhiteSpace(arg) || arg.Length > 200) return null;
        if (!Uri.TryCreate(arg.Trim(), UriKind.Absolute, out var u) || u.Scheme != Scheme || u.Host != "install") return null;
        long mod = 0, file = 0;
        foreach (var part in u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2 || !long.TryParse(kv[1], System.Globalization.NumberStyles.None, null, out var n) || n <= 0) return null;
            if (kv[0] == "mod") mod = n; else if (kv[0] == "file") file = n; else return null;
        }
        return mod > 0 && file > 0 ? new SiteLink(mod, file) : null;
    }

    public static async Task<SiteMod> GetAsync(SiteLink link)
    {
        string json;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{Account.Site}/api/mods/{link.ModId}");
            Account.Authorize(req);
            using var resp = await Http.SendAsync(req).ConfigureAwait(false);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) throw new AccountException(L.T("Bu mod bulunamadı ya da kaldırılmış."));
            if (resp.StatusCode == System.Net.HttpStatusCode.Forbidden) throw new AccountException(AdultMessage());
            resp.EnsureSuccessStatusCode();
            json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { throw new AccountException(L.T("Siteye ulaşılamadı. İnternet bağlantını kontrol et.")); }
        using var d = JsonDocument.Parse(json);
        var m = d.RootElement.GetProperty("mod");
        foreach (var f in d.RootElement.GetProperty("files").EnumerateArray())
            if (f.GetProperty("id").GetInt64() == link.FileId)
                return new SiteMod(link.ModId, m.GetProperty("title").GetString() ?? "", m.GetProperty("game").GetString() ?? "", m.GetProperty("author").GetString() ?? "",
                    new SiteModFile(link.FileId, f.GetProperty("name").GetString() ?? "mod.zip", f.GetProperty("version").GetString() ?? "", f.GetProperty("size").GetInt64(), f.GetProperty("sha256").GetString() ?? ""));
        throw new AccountException(L.T("Bu mod bulunamadı ya da kaldırılmış."));
    }

    /// <summary>Dosyayi %TEMP%\ModKit\downloads altina indirir, ozeti tutmazsa siler ve hata verir.</summary>
    public static async Task<string> DownloadAsync(SiteMod mod, IProgress<int>? progress)
    {
        var dir = Path.Combine(Path.GetTempPath(), "ModKit", "downloads", mod.File.Id.ToString());
        Directory.CreateDirectory(dir);
        var name = SafeName(mod.File.Name);
        var path = Path.Combine(dir, name);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{Account.Site}/api/files/{mod.File.Id}/download");
            Account.Authorize(req);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (resp.StatusCode == System.Net.HttpStatusCode.Forbidden) throw new AccountException(AdultMessage());
            resp.EnsureSuccessStatusCode();
            using var sha = SHA256.Create();
            await using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
            await using (var dst = File.Create(path))
            {
                var buf = new byte[81920];
                long done = 0; int last = -1, n;
                while ((n = await src.ReadAsync(buf).ConfigureAwait(false)) > 0)
                {
                    sha.TransformBlock(buf, 0, n, null, 0);
                    await dst.WriteAsync(buf.AsMemory(0, n)).ConfigureAwait(false);
                    done += n;
                    if (done > mod.File.Size) throw new InvalidDataException(L.T("İndirilen dosya sitedekiyle aynı değil; kurulmadı."));
                    var pct = mod.File.Size > 0 ? (int)(done * 100 / mod.File.Size) : 0;
                    if (pct != last) { last = pct; progress?.Report(pct); }
                }
            }
            sha.TransformFinalBlock([], 0, 0);
            if (!Convert.ToHexString(sha.Hash!).Equals(mod.File.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L.T("İndirilen dosya sitedekiyle aynı değil; kurulmadı."));
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException)
        {
            try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw new AccountException(ex is InvalidDataException ? ex.Message : L.T("Mod indirilemedi. İnternet bağlantını kontrol et."));
        }
    }

    static string AdultMessage() => Account.Current == null
        ? L.T("Bu mod yetişkin içerik içeriyor. Ayarlar → Hesap'tan giriş yap ve sitede profil ayarlarından yetişkin içeriği aç.")
        : L.T("Bu mod yetişkin içerik içeriyor. Sitede profil ayarlarından yetişkin içeriği açman gerekiyor.");

    public static string SafeName(string name)
    {
        var n = Path.GetFileName(name.Replace('\\', '/').Split('/').Last());
        foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
        n = n.Trim(' ', '.');
        return n.Length == 0 ? "mod.zip" : n.Length > 100 ? n[^100..] : n;
    }

    // ---------- tek kopya: ikinci acilan ModKit baglantiyi acik olana iletir ----------

    /// <summary>Acik bir ModKit varsa baglantiyi ona gonderir; gonderildiyse true.</summary>
    public static bool TrySendToRunning(string link)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            c.Connect(400);
            var data = Encoding.UTF8.GetBytes(link);
            c.Write(data, 0, Math.Min(data.Length, 200));
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Baska kopyalardan gelen baglantilari dinler (sadece ayni Windows kullanicisi baglanabilir).</summary>
    public static void Listen(Action<SiteLink> onLink, CancellationToken stop)
    {
        _ = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    await using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await s.WaitForConnectionAsync(stop).ConfigureAwait(false);
                    var buf = new byte[256];
                    int total = 0, n;
                    while (total < buf.Length && (n = await s.ReadAsync(buf.AsMemory(total), stop).ConfigureAwait(false)) > 0) total += n;
                    if (Parse(Encoding.UTF8.GetString(buf, 0, total)) is { } link) onLink(link);
                }
                catch (OperationCanceledException) { return; }
                catch (IOException) { await Task.Delay(500, stop).ContinueWith(_ => { }).ConfigureAwait(false); }
            }
        });
    }
}
