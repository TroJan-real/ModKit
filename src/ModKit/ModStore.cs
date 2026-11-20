using System.IO.Compression;
using System.Text.Json;

namespace ModKit;

/// <summary>
/// Staging + dağıtım (deploy) modeli:
///  - Her mod kendi staging klasörüne açılır (.modkit/staging/&lt;mod&gt;), oyun köküne göre yapıyı birebir yansıtır.
///  - Deploy, etkin modları öncelik sırasına göre oyun klasörüne yansıtır (hardlink, olmazsa kopya).
///  - Çakışmada sıradaki son mod kazanır; kaybeden dosyalar staging'de bozulmadan durur.
///  - Oyundaki orijinal dosyalar ezilmeden önce yedeğe alınır; purge hepsini eski haline döndürür.
/// </summary>
public sealed class ModStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    static readonly StringComparison Cmp = StringComparison.OrdinalIgnoreCase;
    static readonly StringComparer Cmpr = StringComparer.OrdinalIgnoreCase;
    static readonly char Sep = Path.DirectorySeparatorChar;

    readonly string root;

    public ModStore(string gameRoot) => root = Path.GetFullPath(gameRoot).TrimEnd(Sep);

    string StateDir => Path.Combine(root, ".modkit");
    string StatePath => Path.Combine(StateDir, "state.json");
    string StagingDir(string mod) => Path.Combine(StateDir, "staging", mod);
    string Staged(string mod, string dest) => Path.Combine(StagingDir(mod), dest);
    string OriginalPath(string rel) => Path.Combine(StateDir, "originals", rel);
    string Abs(string rel) => Path.Combine(root, rel);

    // ---------- durum ----------
    GameState Load()
    {
        if (!File.Exists(StatePath)) return new();
        var st = JsonSerializer.Deserialize<GameState>(File.ReadAllText(StatePath), Json) ?? new();
        st.Deployed = new(st.Deployed, Cmpr); // Windows için büyük/küçük harf duyarsız
        return st;
    }

    void Save(GameState st)
    {
        Directory.CreateDirectory(StateDir);
        var tmp = StatePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(st, Json));
        File.Move(tmp, StatePath, overwrite: true);
    }

    static ModEntry Find(GameState st, string name) =>
        st.Mods.FirstOrDefault(m => m.Name.Equals(name, Cmp))
        ?? throw new InvalidOperationException($"'{name}' kurulu değil.");

    public IReadOnlyList<ModEntry> List() => Load().Mods;

    // ---------- plan ----------
    public static InstallPlan Plan(string root, GameProfile profile, string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        return LayoutAnalyzer.Analyze(root, profile,
            zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).Select(e => e.FullName));
    }

    // ---------- mod ekle / kaldır ----------
    /// <summary>Modu staging'e açar ve listenin sonuna (en yüksek öncelik) ekler. Oyuna dokunmaz.</summary>
    public void Add(string zipPath, string name, InstallPlan plan)
    {
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.StartsWith('.'))
            throw new ArgumentException("Mod adında geçersiz karakter var.");
        if (plan.Unsafe.Count > 0)
            throw new InvalidOperationException($"Güvensiz zip yolu engellendi: {plan.Unsafe[0]}");
        if (plan.Files.Count == 0)
            throw new InvalidOperationException("Zip'te kurulacak dosya yok.");

        var st = Load();
        if (st.Mods.Any(m => m.Name.Equals(name, Cmp)))
            throw new InvalidOperationException($"'{name}' zaten kurulu. Önce kaldır.");

        var stage = StagingDir(name);
        var stageFull = Path.GetFullPath(stage) + Sep;

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in plan.Files) map[f.Entry] = f.Dest.Replace('\\', '/').Trim('/');

        foreach (var dest in map.Values)
        {
            if (dest.Split('/')[0].Equals(".modkit", Cmp))
                throw new InvalidOperationException($"Mod, yönetici klasörüne yazmaya çalışıyor: {dest}");
            if (!Path.GetFullPath(Path.Combine(stage, dest)).StartsWith(stageFull, Cmp))
                throw new InvalidOperationException($"Güvensiz hedef yol engellendi: {dest}");
        }

        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            foreach (var e in zip.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;
                var key = e.FullName.Replace('\\', '/').TrimStart('/');
                if (!map.TryGetValue(key, out var dest)) continue;
                var target = Path.GetFullPath(Path.Combine(stage, dest));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                e.ExtractToFile(target, overwrite: true);
            }
        }
        catch
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            throw;
        }

        st.Mods.Add(new ModEntry { Name = name, Files = map.Values.Distinct(Cmpr).ToList() });
        Save(st);
    }

    public DeployResult Remove(string name, bool forceCopy = false)
    {
        var st = Load();
        st.Mods.Remove(Find(st, name));
        Save(st);
        var res = Deploy(forceCopy);                       // önce oyundan temizle
        var stage = StagingDir(name);
        if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
        return res;
    }

    public DeployResult SetEnabled(string name, bool enabled, bool forceCopy = false)
    {
        var st = Load();
        Find(st, name).Enabled = enabled;
        Save(st);
        return Deploy(forceCopy);
    }

    /// <summary>position: 1 = en düşük öncelik, büyük sayı = kazanır.</summary>
    public DeployResult SetPriority(string name, int position, bool forceCopy = false)
    {
        var st = Load();
        var m = Find(st, name);
        st.Mods.Remove(m);
        st.Mods.Insert(Math.Clamp(position - 1, 0, st.Mods.Count), m);
        Save(st);
        return Deploy(forceCopy);
    }

    public List<(string Dest, List<string> Mods)> Conflicts()
    {
        var d = new Dictionary<string, List<string>>(Cmpr);
        foreach (var m in Load().Mods.Where(m => m.Enabled))
            foreach (var f in m.Files)
            {
                if (!d.TryGetValue(f, out var l)) d[f] = l = [];
                l.Add(m.Name);
            }
        return d.Where(kv => kv.Value.Count > 1).OrderBy(kv => kv.Key, Cmpr)
                .Select(kv => (kv.Key, kv.Value)).ToList();
    }

    // ---------- deploy / purge ----------
    public DeployResult Deploy(bool forceCopy = false)
    {
        var st = Load();
        var res = new DeployResult();

        // Kim kazanıyor? (sıra = öncelik, sonraki üstüne yazar)
        var winners = new Dictionary<string, string>(Cmpr);
        var count = new Dictionary<string, int>(Cmpr);
        foreach (var m in st.Mods.Where(m => m.Enabled))
            foreach (var f in m.Files) { winners[f] = m.Name; count[f] = count.GetValueOrDefault(f) + 1; }
        res.Conflicts = count.Where(kv => kv.Value > 1).Select(kv => kv.Key).OrderBy(x => x, Cmpr).ToList();

        // 1) Artık geçerli olmayan dağıtımları kaldır
        foreach (var (dest, info) in st.Deployed.ToList())
        {
            var dst = Abs(dest);
            bool wanted = winners.TryGetValue(dest, out var w);
            bool keep = wanted && w == info.Mod && File.Exists(dst) &&
                        (info.Method == "hardlink" || SameLength(Staged(info.Mod, dest), dst));
            if (keep) continue;

            if (File.Exists(dst)) File.Delete(dst);
            st.Deployed.Remove(dest);
            res.Removed++;
            if (!wanted) RestoreOriginal(st, dest);   // kimse istemiyor: orijinali geri koy
        }

        // 2) Yeni dağıtımlar
        foreach (var (dest, mod) in winners)
        {
            if (st.Deployed.ContainsKey(dest)) continue;
            var src = Staged(mod, dest);
            if (!File.Exists(src)) { res.Warnings.Add($"Staging dosyası yok: {mod}/{dest}"); continue; }

            var dst = Abs(dest);
            if (File.Exists(dst))
            {
                if (!st.Originals.Contains(dest, Cmpr))
                {
                    var orig = OriginalPath(dest);
                    Directory.CreateDirectory(Path.GetDirectoryName(orig)!);
                    File.Move(dst, orig, overwrite: true);
                    st.Originals.Add(dest);
                }
                else
                {
                    res.Warnings.Add($"Dışarıdan değiştirilmiş dosyanın üzerine yazıldı: {dest}");
                    File.Delete(dst);
                }
            }

            TrackCreatedDirs(st, Path.GetDirectoryName(dst)!);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);

            string method;
            if (!forceCopy && FileLinker.TryHardLink(src, dst)) { method = "hardlink"; res.Linked++; }
            else { File.Copy(src, dst, overwrite: false); method = "copy"; res.Copied++; }
            st.Deployed[dest] = new DeployedFile { Mod = mod, Method = method };
        }

        PruneCreatedDirs(st);
        DeleteEmptyTree(Path.Combine(StateDir, "originals"));
        Save(st);
        return res;
    }

    /// <summary>Tüm mod dosyalarını oyundan çeker, orijinalleri geri koyar. Modlar staging'de kalır.</summary>
    public int Purge()
    {
        var st = Load();
        int n = 0;
        foreach (var (dest, _) in st.Deployed.ToList())
        {
            var dst = Abs(dest);
            if (File.Exists(dst)) File.Delete(dst);
            st.Deployed.Remove(dest);
            RestoreOriginal(st, dest);
            n++;
        }
        foreach (var o in st.Originals.ToList()) RestoreOriginal(st, o);
        PruneCreatedDirs(st);
        DeleteEmptyTree(Path.Combine(StateDir, "originals"));
        Save(st);
        return n;
    }

    // ---------- yardımcılar ----------
    void RestoreOriginal(GameState st, string dest)
    {
        var orig = OriginalPath(dest);
        if (File.Exists(orig))
        {
            var dst = Abs(dest);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Move(orig, dst, overwrite: true);
        }
        st.Originals.RemoveAll(o => o.Equals(dest, Cmp));
    }

    static bool SameLength(string a, string b) =>
        File.Exists(a) && File.Exists(b) && new FileInfo(a).Length == new FileInfo(b).Length;

    void TrackCreatedDirs(GameState st, string dir)
    {
        var d = Path.GetFullPath(dir).TrimEnd(Sep);
        while (!Directory.Exists(d) && d.Length > root.Length && d.StartsWith(root, Cmp))
        {
            var rel = Path.GetRelativePath(root, d).Replace('\\', '/');
            if (!st.CreatedDirs.Contains(rel, Cmpr)) st.CreatedDirs.Add(rel);
            d = Path.GetDirectoryName(d)!;
        }
    }

    void PruneCreatedDirs(GameState st)
    {
        foreach (var rel in st.CreatedDirs.OrderByDescending(x => x.Length).ToList())
        {
            var full = Abs(rel);
            if (!Directory.Exists(full)) { st.CreatedDirs.Remove(rel); continue; }
            if (!Directory.EnumerateFileSystemEntries(full).Any())
            {
                Directory.Delete(full);
                st.CreatedDirs.Remove(rel);
            }
        }
    }

    static void DeleteEmptyTree(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var d in Directory.EnumerateDirectories(dir)) DeleteEmptyTree(d);
        if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
    }
}
