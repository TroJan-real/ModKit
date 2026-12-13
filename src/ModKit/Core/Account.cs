using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ModKit.Core;

public record AccountUser(string Name, string Role);

public class AccountException(string message) : Exception(message);

/// <summary>
/// ModKit sitesindeki hesap. Sifre hic saklanmaz: giriste sunucudan alinan oturum tokeni
/// Windows DPAPI ile (sadece bu Windows kullanicisinin acabilecegi sekilde) sifrelenip %APPDATA%\ModKit\account.dat'a yazilir.
/// </summary>
public static class Account
{
    public const string DefaultSite = "https://modkit.trojansplugins.workers.dev";
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ModKit.account.v1");
    static readonly HttpClient Http = CreateClient();

    /// <summary>Test icin MODKIT_SITE ile yerel sunucu verilebilir; https disinda sadece localhost kabul edilir (sifre duz metinle gitmesin).</summary>
    public static string Site { get; } = SafeSite(Environment.GetEnvironmentVariable("MODKIT_SITE"));

    public static string StorePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModKit", "account.dat");

    /// <summary>Kayitli kullanici (agsiz da gosterilebilsin diye adi da saklanir). Yoksa null.</summary>
    public static AccountUser? Current => Load()?.User;

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ModKit/{UpdateChecker.Current}");
        return c;
    }

    public static string SafeSite(string? value)
    {
        if (Uri.TryCreate(value?.TrimEnd('/'), UriKind.Absolute, out var u)
            && (u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback)))
            return u.GetLeftPart(UriPartial.Authority);
        return DefaultSite;
    }

    public static string RegisterUrl => Site + "/giris?tab=register";
    public static string ProfileUrl(string name) => Site + "/profil?u=" + Uri.EscapeDataString(name);
    public static string ModsUrl(string? game) => Site + "/mods" + (string.IsNullOrEmpty(game) ? "" : "?game=" + Uri.EscapeDataString(game));

    record Stored(AccountUser User, string Token);

    /// <summary>Girisliyse siteye gidecek istege oturum anahtarini ekler (yetiskin modlar gibi uyelere acik icerik icin).</summary>
    internal static void Authorize(HttpRequestMessage req)
    {
        if (Load() is { } s) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token);
    }

    static Stored? Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return null;
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(StorePath), Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<Stored>(plain);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
        {
            return null; // baska kullanicidan kopyalanmis ya da bozuk dosya: girissiz say
        }
    }

    static void Save(Stored s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        var data = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(s), Entropy, DataProtectionScope.CurrentUser);
        var tmp = StorePath + ".tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, StorePath, overwrite: true);
    }

    static void Clear()
    {
        try { File.Delete(StorePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    static AccountUser ReadUser(JsonElement u) =>
        new(u.GetProperty("name").GetString() ?? "?", u.TryGetProperty("role", out var r) ? r.GetString() ?? "user" : "user");

    /// <summary>Sunucunun hata kodunu uygulamanin dilinde mesaja cevirir.</summary>
    static string ErrorMessage(HttpStatusCode status, string body)
    {
        string? code = null, msg = null;
        try
        {
            using var d = JsonDocument.Parse(body);
            code = d.RootElement.TryGetProperty("error", out var c) ? c.GetString() : null;
            msg = d.RootElement.TryGetProperty("message", out var m) ? m.GetString() : null;
        }
        catch (JsonException) { }
        return code switch
        {
            "bad_login" => L.T("Kullanıcı adı veya şifre yanlış."),
            "rate_limited" => L.T("Çok fazla deneme. Biraz sonra tekrar dene."),
            "banned" => L.T("Bu hesap askıya alınmış."),
            _ when msg != null && L.Code == "tr" => msg,
            _ => L.F("Sunucu hatası ({0}).", (int)status),
        };
    }

    public static async Task<AccountUser> LoginAsync(string login, string password)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password)) throw new AccountException(L.T("Kullanıcı adı ve şifre gerekli."));
        HttpResponseMessage resp;
        try
        {
            resp = await Http.PostAsJsonAsync(Site + "/api/token", new { login = login.Trim(), password, label = $"ModKit {UpdateChecker.Current}" }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new AccountException(L.T("Siteye ulaşılamadı. İnternet bağlantını kontrol et."));
        }
        using (resp)
        {
            var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) throw new AccountException(ErrorMessage(resp.StatusCode, body));
            using var d = JsonDocument.Parse(body);
            var user = ReadUser(d.RootElement.GetProperty("user"));
            var token = d.RootElement.GetProperty("token").GetString() ?? throw new AccountException(L.F("Sunucu hatası ({0}).", (int)resp.StatusCode));
            Save(new Stored(user, token));
            return user;
        }
    }

    /// <summary>Tokenin hala gecerli olup olmadigina bakar. Sunucu reddederse kayit silinir; ag yoksa kayitli kullanici doner.</summary>
    public static async Task<AccountUser?> RefreshAsync()
    {
        var s = Load();
        if (s == null) return null;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, Site + "/api/me");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token);
            using var resp = await Http.SendAsync(req).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return s.User;
            using var d = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            if (d.RootElement.GetProperty("user").ValueKind != JsonValueKind.Object) { Clear(); return null; }
            var user = ReadUser(d.RootElement.GetProperty("user"));
            if (user != s.User) Save(s with { User = user });
            return user;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return s.User;
        }
    }

    /// <summary>Sunucudaki oturumu da kapatir (ag yoksa sadece yerel kaydi siler).</summary>
    public static async Task LogoutAsync()
    {
        var s = Load();
        Clear();
        if (s == null) return;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Site + "/api/logout");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token);
            using var _ = await Http.SendAsync(req).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
    }
}
