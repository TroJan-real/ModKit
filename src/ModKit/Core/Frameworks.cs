using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace ModKit.Core;

// ---------- Veri modelleri (profiles/frameworks/*.json) ----------
public class FrameworkSource
{
    public string Type { get; set; } = "github";      // github | url | manual
    public string? Repo { get; set; }
    public string? TagRegex { get; set; }
    public bool Prerelease { get; set; }
    public string? Asset { get; set; }                // regex; {arch} = x64|x86
    public string? Url { get; set; }
    public string? Note { get; set; }
    public string[] When { get; set; } = [];          // oyun klasorunde olmasi/olmamasi gereken dosyalar ("!" = olmamali)
}

public class FrameworkInstall
{
    public string To { get; set; } = "root";          // root | shippingDir | temp | <goreli klasor>
    public string[] Only { get; set; } = [];          // sadece bu dosya adlari
    public bool StripRoot { get; set; }
    public string? Run { get; set; }                  // To=temp icin: calistirilacak kurulum exe'si (glob)
    public string? RunArgs { get; set; }
}

public class FrameworkDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Verified { get; set; }
    public string? Notes { get; set; }
    public string[] Detect { get; set; } = [];
    public List<FrameworkSource> Sources { get; set; } = [];
    public FrameworkInstall Install { get; set; } = new();
}

public class GameFrameworkRef
{
    public string Id { get; set; } = "";
    public bool Optional { get; set; }
    public string? Note { get; set; }
}

public class GameFrameworkEntry
{
    public string Name { get; set; } = "";
    public string? SteamAppId { get; set; }
    public string? Note { get; set; }
    public List<GameFrameworkRef> Frameworks { get; set; } = [];
}

class FrameworksFile { public int Version { get; set; } public List<FrameworkDef> Frameworks { get; set; } = []; }
class GameFrameworksFile { public int Version { get; set; } public List<GameFrameworkEntry> Games { get; set; } = []; }

public class FrameworkNeed
{
    public FrameworkDef Def { get; init; } = new();
    public bool Optional { get; init; }
    public string? Note { get; init; }
    public bool Installed { get; set; }
    public bool Selected { get; set; }
}

class InstalledFramework
{
    public string Id { get; set; } = "";
    public string Version { get; set; } = "";
    public DateTime InstalledAt { get; set; } = DateTime.Now;
    public List<string> Files { get; set; } = [];
}

// ---------- Yonetici ----------
public sealed class FrameworkManager
{
    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("ModKit/0.6 (+https://github.com)");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    readonly Dictionary<string, FrameworkDef> _defs = new(StringComparer.OrdinalIgnoreCase);
    readonly List<GameFrameworkEntry> _games = [];
    readonly string? _libraryRepo;   // "kullanici/depo" - kendi kutuphanemiz

    public FrameworkManager(string profilesDir, string? libraryRepo)
    {
        _libraryRepo = string.IsNullOrWhiteSpace(libraryRepo) ? null : libraryRepo.Trim().Trim('/');
        var dir = Path.Combine(profilesDir, "frameworks");
        LoadFile(Path.Combine(dir, "frameworks.json"), Path.Combine(CacheDir, "frameworks.json"), raw =>
        {
            var f = JsonSerializer.Deserialize<FrameworksFile>(raw, Json);
            foreach (var d in f?.Frameworks ?? []) if (d.Id.Length > 0) _defs[d.Id] = d;
        });
        LoadFile(Path.Combine(dir, "game-frameworks.json"), Path.Combine(CacheDir, "game-frameworks.json"), raw =>
        {
            var g = JsonSerializer.Deserialize<GameFrameworksFile>(raw, Json);
            _games.AddRange(g?.Games ?? []);
        });
    }

    static string CacheDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModKit", "frameworks-cache");

    // Once kutuphane deposundaki guncel liste (onbellekte), yoksa uygulamayla gelen liste.
    static void LoadFile(string bundled, string cached, Action<string> apply)
    {
        foreach (var path in new[] { cached, bundled })
        {
            try
            {
                if (!File.Exists(path)) continue;
                apply(File.ReadAllText(path));
                return;
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Kutuphane deposundaki guncel frameworks.json / game-frameworks.json dosyalarini onbellege indirir (bir sonraki acilista kullanilir).</summary>
    public async Task<bool> RefreshFromLibraryAsync(CancellationToken ct = default)
    {
        if (_libraryRepo == null) return false;
        try
        {
            Directory.CreateDirectory(CacheDir);
            foreach (var name in new[] { "frameworks.json", "game-frameworks.json" })
            {
                var url = $"https://raw.githubusercontent.com/{_libraryRepo}/main/frameworks/{name}";
                var text = await Http.GetStringAsync(url, ct);
                JsonDocument.Parse(text).Dispose(); // bozuk dosyayi onbellege yazma
                await File.WriteAllTextAsync(Path.Combine(CacheDir, name), text, ct);
            }
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException) { return false; }
    }

    public FrameworkDef? Get(string id) => _defs.TryGetValue(id, out var d) ? d : null;

    // ---------- Oyun -> gerekli kutuphaneler ----------
    public List<FrameworkNeed> NeedsFor(string gameName, string? steamAppId, string gameRoot)
    {
        var entry = _games.FirstOrDefault(g => !string.IsNullOrEmpty(steamAppId) && g.SteamAppId == steamAppId)
                    ?? _games.FirstOrDefault(g => g.Name.Equals(gameName, StringComparison.OrdinalIgnoreCase));
        var refs = entry?.Frameworks ?? Suggest(gameRoot);

        var list = new List<FrameworkNeed>();
        foreach (var r in refs)
        {
            if (!_defs.TryGetValue(r.Id, out var def)) continue;
            bool installed = IsInstalled(def, gameRoot);
            list.Add(new FrameworkNeed { Def = def, Optional = r.Optional, Note = r.Note, Installed = installed, Selected = !r.Optional && !installed });
        }
        return list;
    }

    public string? NoteFor(string gameName, string? steamAppId) =>
        (_games.FirstOrDefault(g => !string.IsNullOrEmpty(steamAppId) && g.SteamAppId == steamAppId)
         ?? _games.FirstOrDefault(g => g.Name.Equals(gameName, StringComparison.OrdinalIgnoreCase)))?.Note;

    // Katalogda olmayan oyunlar icin motor tespiti (opsiyonel oneri).
    static List<GameFrameworkRef> Suggest(string root)
    {
        var l = new List<GameFrameworkRef>();
        try
        {
            if (Directory.EnumerateFiles(root, "re_chunk_000.pak", SearchOption.TopDirectoryOnly).Any())
                l.Add(new() { Id = "reframework", Optional = true, Note = L.T("RE Engine oyunu algilandi.") });
            else if (Directory.EnumerateDirectories(root, "*_Data").Any() && File.Exists(Path.Combine(root, "UnityPlayer.dll")))
                l.Add(new() { Id = "bepinex-auto", Optional = true, Note = L.T("Unity oyunu algilandi.") });
            else if (FindShippingDir(root) != null)
                l.Add(new() { Id = "ue4ss", Optional = true, Note = L.T("Unreal Engine oyunu algilandi; sadece script modlari icin.") });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return l;
    }

    // ---------- Kurulu mu? ----------
    string RecordPath(string root) => Path.Combine(root, ".modkit", "frameworks.json");

    List<InstalledFramework> LoadRecords(string root)
    {
        try
        {
            if (File.Exists(RecordPath(root)))
                return JsonSerializer.Deserialize<List<InstalledFramework>>(File.ReadAllText(RecordPath(root)), Json) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return [];
    }

    void SaveRecords(string root, List<InstalledFramework> recs)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(RecordPath(root))!);
        File.WriteAllText(RecordPath(root), JsonSerializer.Serialize(recs, Json));
    }

    public bool IsInstalled(FrameworkDef def, string root)
    {
        if (LoadRecords(root).Any(r => r.Id == def.Id)) return true;
        if (def.Detect.Length == 0) return false;
        var baseDir = ResolveTargetDir(def.Install, root);
        // "detect" yollari hem oyun kokune hem hedef klasore gore aranir; hepsi var olmali
        return def.Detect.All(d => PathExists(root, d) || (baseDir != null && PathExists(baseDir, d)));
    }

    static bool PathExists(string root, string rel)
    {
        var p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(p) || Directory.Exists(p);
    }

    // ---------- Hedef klasor ----------
    static string? FindShippingDir(string root)
    {
        try
        {
            var exe = Directory.EnumerateFiles(root, "*-Shipping.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true })
                .Concat(Directory.EnumerateFiles(root, "*-WinGDK-Shipping.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true }))
                .FirstOrDefault();
            return exe == null ? null : Path.GetDirectoryName(exe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    static string? ResolveTargetDir(FrameworkInstall inst, string root) => inst.To switch
    {
        "root" => root,
        "shippingDir" => FindShippingDir(root) ?? root,
        "temp" => null,
        var rel => Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)))
    };

    // ---------- Mimari (x64 / x86) ----------
    public static string DetectArch(string gameRoot, string? exePath)
    {
        try
        {
            var exe = exePath != null && File.Exists(exePath) ? exePath : null;
            if (exe == null)
                exe = Directory.EnumerateFiles(gameRoot, "*.exe", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (exe == null) return "x64";
            using var fs = File.OpenRead(exe);
            using var br = new BinaryReader(fs);
            fs.Seek(0x3C, SeekOrigin.Begin);
            int pe = br.ReadInt32();
            fs.Seek(pe + 4, SeekOrigin.Begin);
            return br.ReadUInt16() == 0x014c ? "x86" : "x64";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException) { return "x64"; }
    }

    static bool WhenOk(string[] when, string root)
    {
        foreach (var w in when)
        {
            bool neg = w.StartsWith('!');
            var pat = neg ? w[1..] : w;
            bool exists = GlobExists(root, pat);
            if (exists == neg) return false;
        }
        return true;
    }

    static bool GlobExists(string root, string pattern)
    {
        var parts = pattern.Split('/');
        IEnumerable<string> dirs = [root];
        for (int i = 0; i < parts.Length - 1; i++)
            dirs = dirs.SelectMany(d => SafeDirs(d, parts[i]));
        return dirs.Any(d => SafeFiles(d, parts[^1]).Any());
    }

    static IEnumerable<string> SafeDirs(string d, string pat)
    {
        try { return Directory.EnumerateDirectories(d, pat).ToList(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    static IEnumerable<string> SafeFiles(string d, string pat)
    {
        try { return Directory.EnumerateFileSystemEntries(d, pat).ToList(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    // ---------- Kaynak cozumleme ----------
    record Resolved(string Url, string Version, string FileName);

    async Task<Resolved?> ResolveAsync(FrameworkDef def, string root, string arch, Action<string> log, CancellationToken ct)
    {
        // 1) Kendi kutuphanemiz: release etiketi "frameworks", dosya adi <id>.zip
        if (_libraryRepo != null)
        {
            var url = $"https://github.com/{_libraryRepo}/releases/download/frameworks/{def.Id}.zip";
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                using var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                if (res.IsSuccessStatusCode) { log(L.T("Kütüphane deposundan bulundu.")); return new Resolved(url, L.T("kütüphane"), def.Id + ".zip"); }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
        }

        // 2) Resmi GitHub sürümü
        var matching = def.Sources.Where(s => WhenOk(s.When, root)).ToList();
        if (matching.Count == 0)
            log(L.T("Oyun klasöründe bu kütüphane için uygun motor dosyası bulunamadı (ör. *_Data/Managed/Assembly-CSharp.dll veya GameAssembly.dll yok). Oyun klasörünü doğru seçtiğinden emin ol."));
        foreach (var src in matching)
        {
            if (src.Type == "url" && src.Url != null)
            {
                var direct = src.Url.Replace("{arch}", arch);
                return new Resolved(direct, "?", Path.GetFileName(new Uri(direct).LocalPath));
            }

            if (src.Type != "github" || src.Repo == null || src.Asset == null) continue;
            try
            {
                var json = await Http.GetStringAsync($"https://api.github.com/repos/{src.Repo}/releases?per_page=30", ct);
                using var doc = JsonDocument.Parse(json);
                var assetRx = new Regex(src.Asset.Replace("{arch}", arch), RegexOptions.IgnoreCase);
                var tagRx = src.TagRegex != null ? new Regex(src.TagRegex, RegexOptions.IgnoreCase) : null;
                foreach (var rel in doc.RootElement.EnumerateArray())
                {
                    if (rel.GetProperty("draft").GetBoolean()) continue;
                    if (rel.GetProperty("prerelease").GetBoolean() && !src.Prerelease) continue;
                    var tag = rel.GetProperty("tag_name").GetString() ?? "";
                    if (tagRx != null && !tagRx.IsMatch(tag)) continue;
                    foreach (var a in rel.GetProperty("assets").EnumerateArray())
                    {
                        var name = a.GetProperty("name").GetString() ?? "";
                        if (assetRx.IsMatch(name))
                            return new Resolved(a.GetProperty("browser_download_url").GetString()!, tag, name);
                    }
                }
                log(L.F("{0}: uygun dosya bulunamadı (desen: {1}).", src.Repo, src.Asset));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                log(L.F("{0}: sürüm bilgisi alınamadı ({1}).", src.Repo, ex.Message));
            }
        }
        return null;
    }

    /// <summary>Elle indirilmesi gereken kaynaklarin sayfa adresi (otomatik bulunamadiysa gosterilir).</summary>
    public static string? ManualUrl(FrameworkDef def) => def.Sources.FirstOrDefault(s => s.Type == "manual")?.Url;

    // ---------- Kurulum ----------
    public async Task<(bool Ok, string Message)> InstallAsync(FrameworkDef def, string gameRoot, string? exePath,
        IProgress<double> progress, Action<string> log, CancellationToken ct = default)
    {
        var arch = DetectArch(gameRoot, exePath);
        log(L.F("{0}: kaynak aranıyor ({1})...", def.Name, arch));
        string? lastLog = null;
        void Track(string m) { lastLog = m; log(m); }
        var res = await ResolveAsync(def, gameRoot, arch, Track, ct);
        if (res == null)
        {
            var manual = ManualUrl(def);
            return (false, manual != null
                ? L.F("Otomatik indirilemedi. Dosyayı kutuphane deposunun 'frameworks' release'ine {0}.zip adıyla yükle (kaynak: {1}).", def.Id, manual)
                : L.T("Uygun sürüm bulunamadı. ") + (lastLog ?? L.T("İnternet bağlantını ya da kütüphane ayarını kontrol et.")));
        }

        var tmp = Path.Combine(Path.GetTempPath(), "modkit-fw-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var archive = Path.Combine(tmp, res.FileName);
            log(L.F("İndiriliyor: {0} ({1})", res.FileName, res.Version));
            // ConfigureAwait(false): indirme dongusu arayuz is parcacigina donmesin (her parca icin donup pencereyi takiyordu)
            using (var resp = await Http.GetAsync(res.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? -1;
                await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var dst = File.Create(archive);
                var buf = new byte[81920]; long read = 0; int n, lastPct = -1;
                while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    read += n;
                    int pct = total > 0 ? (int)(read * 100 / total) : -1;
                    if (pct != lastPct) { lastPct = pct; progress.Report(read * 0.8 / total); } // yuzde degisince bildir
                }
            }

            log(L.T("Açılıyor ve yerleştiriliyor..."));
            var written = await Task.Run(() => Extract(def, archive, tmp, gameRoot, arch, log), ct);
            progress.Report(1.0);

            if (written == null) return (false, L.T("Arşiv içinde kurulacak dosya bulunamadı."));

            var recs = LoadRecords(gameRoot);
            recs.RemoveAll(r => r.Id == def.Id);
            recs.Add(new InstalledFramework { Id = def.Id, Version = res.Version, Files = written });
            SaveRecords(gameRoot, recs);
            return (true, L.F("{0} {1} kuruldu ({2} dosya).", def.Name, res.Version, written.Count));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException or ArchiveException)
        {
            return (false, ex is UnauthorizedAccessException ? L.T("Oyun klasörüne yazılamadı. ModKit'i yönetici olarak çalıştırmayı dene.") : ex.Message);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    List<string>? Extract(FrameworkDef def, string archivePath, string tmp, string gameRoot, string arch, Action<string> log)
    {
        var inst = def.Install;
        var targetDir = ResolveTargetDir(inst, gameRoot);
        bool toTemp = targetDir == null;
        var dest = toTemp ? Path.Combine(tmp, "x") : targetDir!;
        Directory.CreateDirectory(dest);

        using var arc = ArchiveFactory.OpenArchive(archivePath);
        var entries = arc.Entries.Where(e => !e.IsDirectory && e.Key != null).ToList();
        if (entries.Count == 0) return null;

        string StripPrefix(string key)
        {
            key = key.Replace('\\', '/');
            if (!inst.StripRoot) return key;
            var i = key.IndexOf('/');
            return i > 0 ? key[(i + 1)..] : key;
        }

        var written = new List<string>();
        var backupDir = Path.Combine(gameRoot, ".modkit", "fw-backup", def.Id);
        var destFull = Path.GetFullPath(dest).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        foreach (var e in entries)
        {
            var rel = StripPrefix(e.Key!);
            if (rel.Length == 0) continue;
            if (inst.Only.Length > 0 && !inst.Only.Any(o => Path.GetFileName(rel).Equals(o, StringComparison.OrdinalIgnoreCase))) continue;
            if (inst.Only.Length > 0) rel = Path.GetFileName(rel);

            var full = Path.GetFullPath(Path.Combine(dest, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(destFull, StringComparison.OrdinalIgnoreCase)) continue; // zip-slip korumasi

            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            if (!toTemp && File.Exists(full))
            {
                var bk = Path.Combine(backupDir, Path.GetRelativePath(gameRoot, full));
                Directory.CreateDirectory(Path.GetDirectoryName(bk)!);
                if (!File.Exists(bk)) File.Copy(full, bk);
            }
            e.WriteToFile(full, new ExtractionOptions { Overwrite = true });
            if (!toTemp) written.Add(Path.GetRelativePath(gameRoot, full).Replace('\\', '/'));
        }

        if (toTemp && inst.Run != null)
        {
            var exe = FindByGlob(dest, inst.Run);
            if (exe == null) { log(L.T("Kurulum programı arşivde bulunamadı.")); return null; }
            var args = (inst.RunArgs ?? "").Replace("{gameRoot}", gameRoot);
            log(L.T("Kurulum programı çalıştırılıyor..."));
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args)
            { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false, CreateNoWindow = true })!;
            if (!p.WaitForExit(120_000)) { try { p.Kill(); } catch (InvalidOperationException) { } return null; }
            if (p.ExitCode != 0) { log(L.F("Kurulum programı hata kodu döndürdü: {0}", p.ExitCode)); return null; }
            written.Add(L.T("(kurulum programı ile kuruldu)"));
        }
        return written.Count > 0 ? written : null;
    }

    static string? FindByGlob(string root, string pattern)
    {
        var rx = new Regex("^" + Regex.Escape(pattern.Replace('\\', '/')).Replace("\\*", "[^/]*") + "$", RegexOptions.IgnoreCase);
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .FirstOrDefault(f => rx.IsMatch(Path.GetRelativePath(root, f).Replace('\\', '/')));
    }

    // ---------- Kaldirma ----------
    public bool Uninstall(string id, string gameRoot)
    {
        var recs = LoadRecords(gameRoot);
        var r = recs.FirstOrDefault(x => x.Id == id);
        if (r == null) return false;
        var backupDir = Path.Combine(gameRoot, ".modkit", "fw-backup", id);
        foreach (var rel in r.Files.Where(f => !f.StartsWith('(')))
        {
            var full = Path.Combine(gameRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                if (File.Exists(full)) File.Delete(full);
                var bk = Path.Combine(backupDir, rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(bk)) File.Copy(bk, full, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        recs.Remove(r);
        SaveRecords(gameRoot, recs);
        return true;
    }
}
