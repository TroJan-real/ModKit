using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media;

namespace ModKit.Core;

public class WorkshopItem : INotifyPropertyChanged
{
    string _title = "";
    ImageSource? _logo;

    public string Id { get; init; } = "";
    public string FolderPath { get; init; } = "";
    public long SizeBytes { get; init; }
    public string? PreviewUrl { get; set; }

    public string Title
    {
        get => _title;
        set { _title = value; Raise(nameof(Title)); }
    }

    public ImageSource? Logo
    {
        get => _logo;
        set { _logo = value; Raise(nameof(Logo)); Raise(nameof(LogoVisible)); Raise(nameof(PlaceholderVisible)); }
    }

    public System.Windows.Visibility LogoVisible => _logo != null ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    public System.Windows.Visibility PlaceholderVisible => _logo == null ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public string SizeLabel => SizeBytes >= 1024 * 1024
        ? $"{SizeBytes / (1024.0 * 1024.0):0.0} MB"
        : $"{Math.Max(1, SizeBytes / 1024)} KB";

    public event PropertyChangedEventHandler? PropertyChanged;
    void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>
/// Steam Atolyesi (Workshop) destegi: Steam'in indirdigi modlari yerelden bulur,
/// adlarini ve gorsellerini Steam'in herkese acik API'sinden ceker.
/// Abonelik/indirme islemini Steam yapar; ModKit sadece gosterir ve Steam'de acar.
/// </summary>
public static class SteamWorkshop
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    static string DetailsCachePath => Path.Combine(ArtCache.CacheRoot, "workshop-details.json");
    static string SupportCachePath => Path.Combine(ArtCache.CacheRoot, "workshop-support.json");

    record CachedDetail(string Title, string? PreviewUrl);

    /// <summary>gameRoot = ...\steamapps\common\Oyun ise ...\steamapps\workshop\content\appid klasorunu bulur.</summary>
    public static string? FindContentDir(string gameRoot, string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(gameRoot)) return null;
        try
        {
            var common = Directory.GetParent(Path.GetFullPath(gameRoot).TrimEnd('\\', '/'));
            if (common == null || !common.Name.Equals("common", StringComparison.OrdinalIgnoreCase)) return null;
            var steamApps = common.Parent;
            if (steamApps == null) return null;
            var dir = Path.Combine(steamApps.FullName, "workshop", "content", appId.Trim());
            return Directory.Exists(dir) ? dir : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static List<WorkshopItem> ScanLocal(string gameRoot, string? appId)
    {
        var result = new List<WorkshopItem>();
        var dir = FindContentDir(gameRoot, appId);
        if (dir == null) return result;

        IEnumerable<string> subs;
        try { subs = Directory.EnumerateDirectories(dir).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return result; }

        foreach (var sub in subs)
        {
            var id = Path.GetFileName(sub);
            if (id.Length == 0 || !id.All(char.IsDigit)) continue;

            long size = 0;
            try
            {
                size = Directory.EnumerateFiles(sub, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

            result.Add(new WorkshopItem { Id = id, FolderPath = sub, SizeBytes = size, Title = L.T("Atölye modu #") + id });
        }

        return result.OrderBy(x => x.Id.Length).ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>Basliklari/gorselleri Steam API'den doldurur. Internet yoksa yerel onbellek veya varsayilan ad kalir.</summary>
    public static async Task FillDetailsAsync(IReadOnlyList<WorkshopItem> items, Action<WorkshopItem> onUpdated)
    {
        if (items.Count == 0) return;

        var cache = LoadDetailsCache();
        var missing = new List<WorkshopItem>();

        foreach (var it in items)
        {
            if (cache.TryGetValue(it.Id, out var d))
            {
                it.Title = d.Title;
                it.PreviewUrl = d.PreviewUrl;
                onUpdated(it);
            }
            else missing.Add(it);
        }

        for (int i = 0; i < missing.Count; i += 50)
        {
            var batch = missing.Skip(i).Take(50).ToList();
            try
            {
                var form = new List<KeyValuePair<string, string>> { new("itemcount", batch.Count.ToString()) };
                for (int k = 0; k < batch.Count; k++)
                    form.Add(new($"publishedfileids[{k}]", batch[k].Id));

                using var resp = await Http.PostAsync(
                    "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/",
                    new FormUrlEncodedContent(form)).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) continue;

                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
                if (!doc.RootElement.TryGetProperty("response", out var r) ||
                    !r.TryGetProperty("publishedfiledetails", out var arr)) continue;

                foreach (var el in arr.EnumerateArray())
                {
                    var id = el.TryGetProperty("publishedfileid", out var idEl) ? idEl.GetString() : null;
                    var item = batch.FirstOrDefault(b => b.Id == id);
                    if (item == null) continue;

                    int result = el.TryGetProperty("result", out var resEl) && resEl.TryGetInt32(out var rv) ? rv : 0;
                    if (result != 1) continue;

                    var title = el.TryGetProperty("title", out var tEl) ? tEl.GetString() : null;
                    var preview = el.TryGetProperty("preview_url", out var pEl) ? pEl.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        item.Title = title!;
                        item.PreviewUrl = preview;
                        cache[item.Id] = new CachedDetail(title!, preview);
                        onUpdated(item);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { }
        }

        SaveDetailsCache(cache);
    }

    /// <summary>true/false: Steam magaza verisine gore Atolye var/yok. null: bilinmiyor (internet yok).</summary>
    public static async Task<bool?> HasWorkshopAsync(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId) || !appId.All(char.IsDigit)) return false;

        var support = LoadSupportCache();
        if (support.TryGetValue(appId, out var known)) return known;

        try
        {
            var url = $"https://store.steampowered.com/api/appdetails?appids={appId}&filters=categories";
            using var resp = await Http.GetAsync(url).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            if (!doc.RootElement.TryGetProperty(appId, out var app) ||
                !app.TryGetProperty("success", out var ok) || !ok.GetBoolean() ||
                !app.TryGetProperty("data", out var data))
                return null;

            bool has = false;
            if (data.TryGetProperty("categories", out var cats))
                has = cats.EnumerateArray().Any(c => c.TryGetProperty("id", out var id) && id.TryGetInt32(out var n) && n == 30);

            support[appId] = has;
            SaveSupportCache(support);
            return has;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public static void OpenWorkshopPage(string appId) =>
        OpenSteam($"steam://openurl/https://steamcommunity.com/app/{appId}/workshop/");

    public static void OpenItemPage(string itemId) =>
        OpenSteam($"steam://url/CommunityFilePage/{itemId}");

    static void OpenSteam(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    static Dictionary<string, CachedDetail> LoadDetailsCache()
    {
        try
        {
            if (File.Exists(DetailsCachePath))
                return JsonSerializer.Deserialize<Dictionary<string, CachedDetail>>(File.ReadAllText(DetailsCachePath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }

    static void SaveDetailsCache(Dictionary<string, CachedDetail> c)
    {
        try
        {
            Directory.CreateDirectory(ArtCache.CacheRoot);
            File.WriteAllText(DetailsCachePath, JsonSerializer.Serialize(c, JsonOpts));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static Dictionary<string, bool> LoadSupportCache()
    {
        try
        {
            if (File.Exists(SupportCachePath))
                return JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(SupportCachePath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }

    static void SaveSupportCache(Dictionary<string, bool> c)
    {
        try
        {
            Directory.CreateDirectory(ArtCache.CacheRoot);
            File.WriteAllText(SupportCachePath, JsonSerializer.Serialize(c, JsonOpts));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
