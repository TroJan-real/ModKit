using System.Linq;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace ModKit.Core;

/// <summary>
/// Oyun logolari ve mod gorselleri icin disk + bellek onbellegi.
/// Internet yoksa veya gorsel bulunamazsa null doner; arayuz monogram/exe ikonuna duser.
/// </summary>
public static class ArtCache
{
    static readonly HttpClient Http = CreateClient();
    static readonly SemaphoreSlim Gate = new(4);
    static readonly ConcurrentDictionary<string, BitmapImage?> Mem = new(StringComparer.OrdinalIgnoreCase);

    public static string CacheRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModKit", "cache");

    static string LegacyArtDir => Path.Combine(CacheRoot, "art");
    static readonly ArtPack Pack = new(Path.Combine(CacheRoot, "images.pack"), LegacyArtDir);

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("ModKit/0.5");
        return c;
    }

    /// <summary>Diskteki gorsel onbelleginin boyutu (bayt).</summary>
    public static long DiskSize()
    {
        try { return Directory.Exists(CacheRoot) ? new DirectoryInfo(CacheRoot).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Diskteki onbellegi siler; gorseller gerektikce yeniden indirilir. Ekranda acik olanlar bellekte kalir.</summary>
    public static void ClearDisk()
    {
        Pack.Clear();
        Mem.Clear();
        lock (PosterLock) PosterMissing.Clear();
    }

    public static string[] SteamHeaderUrls(string appId) =>
    [
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/header.jpg",
        $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg"
    ];

    public static Task<BitmapImage?> GetGameLogoAsync(string? steamAppId)
    {
        if (string.IsNullOrWhiteSpace(steamAppId) || !steamAppId.All(char.IsDigit))
            return Task.FromResult<BitmapImage?>(null);
        return GetAsync("game_" + steamAppId, SteamHeaderUrls(steamAppId));
    }

    public static BitmapImage? PeekGameLogo(string? steamAppId) =>
        !string.IsNullOrWhiteSpace(steamAppId) && Mem.TryGetValue("game_" + steamAppId, out var img) ? img : null;

    public static Task<BitmapImage?> GetWorkshopPreviewAsync(string itemId, string? previewUrl)
    {
        if (string.IsNullOrWhiteSpace(previewUrl)) return Task.FromResult<BitmapImage?>(null);
        return GetAsync("ws_" + itemId, previewUrl);
    }

    // ---- Poster (dikey kapak) onbellegi: en fazla PosterCapacity adet cozulmus gorsel bellekte tutulur ----
    const int PosterCapacity = 160;
    const int PosterDecodeWidth = 360;
    static readonly object PosterLock = new();
    static readonly LinkedList<(string Key, BitmapImage Img)> PosterOrder = new();
    static readonly Dictionary<string, LinkedListNode<(string Key, BitmapImage Img)>> PosterIndex = new(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> PosterMissing = new(StringComparer.OrdinalIgnoreCase);

    public static string[] SteamPosterUrls(string appId) =>
    [
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg",
        $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg",
        .. SteamHeaderUrls(appId)
    ];

    static BitmapImage? PosterGet(string key)
    {
        lock (PosterLock)
        {
            if (!PosterIndex.TryGetValue(key, out var node)) return null;
            PosterOrder.Remove(node);
            PosterOrder.AddFirst(node);
            return node.Value.Img;
        }
    }

    static void PosterPut(string key, BitmapImage img)
    {
        lock (PosterLock)
        {
            if (PosterIndex.TryGetValue(key, out var old))
            {
                PosterOrder.Remove(old);
                PosterIndex.Remove(key);
            }
            PosterIndex[key] = PosterOrder.AddFirst((key, img));
            while (PosterOrder.Count > PosterCapacity)
            {
                var last = PosterOrder.Last!;
                PosterOrder.RemoveLast();
                PosterIndex.Remove(last.Value.Key);
            }
        }
    }

    public static BitmapImage? PeekPoster(string? steamAppId) =>
        string.IsNullOrWhiteSpace(steamAppId) ? null : PosterGet("poster_" + steamAppId);

    static BitmapImage? DecodeBytes(byte[] bytes, int width)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.DecodePixelWidth = width;
            bi.StreamSource = ms;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Indirilen gorseli kucultup JPEG olarak yeniden kodlar (diskte oyun basina ~30 KB).</summary>
    static byte[]? Reencode(byte[] data)
    {
        var bi = DecodeBytes(data, PosterDecodeWidth);
        if (bi == null) return null;
        try
        {
            var enc = new JpegBitmapEncoder { QualityLevel = 85 };
            enc.Frames.Add(BitmapFrame.Create(bi));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    public static async Task<BitmapImage?> GetPosterAsync(string? steamAppId)
    {
        if (string.IsNullOrWhiteSpace(steamAppId) || !steamAppId.All(char.IsDigit)) return null;
        var key = "poster_" + steamAppId;

        var hit = PosterGet(key);
        if (hit != null) return hit;
        lock (PosterLock) { if (PosterMissing.Contains(key)) return null; }

        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            hit = PosterGet(key);
            if (hit != null) return hit;

            byte[]? bytes = await Task.Run(() => Pack.Read(key)).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0)
            {
                foreach (var url in SteamPosterUrls(steamAppId))
                {
                    try
                    {
                        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
                        using var resp = await Http.GetAsync(uri).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode) continue;
                        var data = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        if (data.Length < 200 || data.Length > 8 * 1024 * 1024) continue;
                        var small = Reencode(data);
                        if (small == null) continue;
                        bytes = small;
                        Pack.Write(key, small);
                        break;
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { }
                }
            }

            var img = bytes != null && bytes.Length > 0 ? DecodeBytes(bytes, PosterDecodeWidth) : null;
            if (img == null)
            {
                lock (PosterLock) { PosterMissing.Add(key); }
                return null;
            }
            PosterPut(key, img);
            return img;
        }
        finally
        {
            Gate.Release();
        }
    }

    public static async Task<BitmapImage?> GetAsync(string key, params string[] urls)
    {
        if (Mem.TryGetValue(key, out var cached)) return cached;

        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Mem.TryGetValue(key, out cached)) return cached;

            var safe = string.Concat(key.Select(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-' ? ch : '_'));

            byte[]? bytes = await Task.Run(() => Pack.Read(safe)).ConfigureAwait(false);

            if (bytes == null || bytes.Length == 0)
            {
                foreach (var url in urls)
                {
                    try
                    {
                        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
                        using var resp = await Http.GetAsync(uri).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode) continue;
                        var data = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        if (data.Length < 200 || data.Length > 8 * 1024 * 1024) continue;
                        bytes = data;
                        Pack.Write(safe, data);
                        break;
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { }
                }
            }

            BitmapImage? img = null;
            if (bytes != null && bytes.Length > 0)
            {
                try
                {
                    using var ms = new MemoryStream(bytes);
                    var bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.DecodePixelWidth = 460;
                    bi.StreamSource = ms;
                    bi.EndInit();
                    bi.Freeze();
                    img = bi;
                }
                catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException or ArgumentException)
                {
                    Pack.Remove(safe);
                }
            }

            Mem[key] = img;
            return img;
        }
        finally
        {
            Gate.Release();
        }
    }
}

/// <summary>
/// Tum gorselleri tek dosyada tutan basit kalici depo (images.pack). Yuzlerce kucuk .img dosyasi yerine
/// tek dosya: [anahtar uzunlugu][anahtar][veri uzunlugu][veri] kayitlari art arda eklenir, bellekte dizin tutulur.
/// Bozuk/yarim kalan son kayit acilista atilir. Eski "art" klasoru varsa icerigi bir kez aktarilip silinir.
/// </summary>
internal sealed class ArtPack
{
    const int MaxKeyBytes = 512;
    const int MaxDataBytes = 16 * 1024 * 1024;

    readonly string _path;
    readonly string _legacyDir;
    readonly object _lock = new();
    readonly Dictionary<string, (long Offset, int Length)> _index = new(StringComparer.OrdinalIgnoreCase);
    bool _loaded;

    public ArtPack(string path, string legacyDir)
    {
        _path = path;
        _legacyDir = legacyDir;
    }

    public byte[]? Read(string key)
    {
        lock (_lock)
        {
            EnsureLoaded();
            if (!_index.TryGetValue(key, out var e)) return null;
            try
            {
                using var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                fs.Seek(e.Offset, SeekOrigin.Begin);
                var buf = new byte[e.Length];
                fs.ReadExactly(buf, 0, buf.Length);
                return buf;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    public void Write(string key, byte[] data)
    {
        lock (_lock)
        {
            EnsureLoaded();
            Append(key, data);
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _index.Clear();
            _loaded = true;
            try { if (File.Exists(_path)) File.Delete(_path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Bozuk gorseli unut: bos bir kayit (mezar tasi) eklenir, bir sonraki istekte yeniden indirilir.</summary>
    public void Remove(string key)
    {
        lock (_lock)
        {
            EnsureLoaded();
            _index.Remove(key);
            Append(key, [], tombstone: true); // bos kayit = silindi; kalici olarak yeniden indirilir
        }
    }

    void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            if (File.Exists(_path)) LoadIndex();
            ImportLegacy();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    void LoadIndex()
    {
        long goodLength = 0;
        using (var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var br = new BinaryReader(fs))
        {
            try
            {
                while (fs.Position < fs.Length)
                {
                    int keyLen = br.ReadInt32();
                    if (keyLen <= 0 || keyLen > MaxKeyBytes) break;
                    var key = System.Text.Encoding.UTF8.GetString(br.ReadBytes(keyLen));
                    int dataLen = br.ReadInt32();
                    if (dataLen < 0 || dataLen > MaxDataBytes) break;
                    long offset = fs.Position;
                    if (offset + dataLen > fs.Length) break;
                    fs.Seek(dataLen, SeekOrigin.Current);
                    if (dataLen == 0) _index.Remove(key);
                    else _index[key] = (offset, dataLen);
                    goodLength = fs.Position;
                }
            }
            catch (EndOfStreamException) { }
        }

        // Yarim kalan kuyrugu kes ki yeni kayitlar saglam yerden baslasin.
        try
        {
            var len = new FileInfo(_path).Length;
            if (goodLength < len)
            {
                using var fs = new FileStream(_path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                fs.SetLength(goodLength);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    void Append(string key, byte[] data, bool tombstone = false)
    {
        if (data.Length > MaxDataBytes || (data.Length == 0 && !tombstone)) return;
        var keyBytes = System.Text.Encoding.UTF8.GetBytes(key);
        if (keyBytes.Length == 0 || keyBytes.Length > MaxKeyBytes) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using var fs = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            long start = fs.Position;
            using var bw = new BinaryWriter(fs);
            bw.Write(keyBytes.Length);
            bw.Write(keyBytes);
            bw.Write(data.Length);
            bw.Flush();
            long offset = start + 4 + keyBytes.Length + 4;
            bw.Write(data);
            bw.Flush();
            if (data.Length == 0) _index.Remove(key);
            else _index[key] = (offset, data.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    void ImportLegacy()
    {
        if (!Directory.Exists(_legacyDir)) return;
        try
        {
            foreach (var f in Directory.EnumerateFiles(_legacyDir, "*.img"))
            {
                var key = Path.GetFileNameWithoutExtension(f);
                if (_index.ContainsKey(key)) continue;
                var bytes = File.ReadAllBytes(f);
                Append(key, bytes);
            }
            Directory.Delete(_legacyDir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
