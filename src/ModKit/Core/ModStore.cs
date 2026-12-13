using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace ModKit.Core;

public sealed class ModStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    static readonly StringComparison Cmp = StringComparison.OrdinalIgnoreCase;
    static readonly StringComparer Cmpr = StringComparer.OrdinalIgnoreCase;
    static readonly char Sep = Path.DirectorySeparatorChar;

    readonly string root;

    public ModStore(string gameRoot) => root = Path.GetFullPath(gameRoot).TrimEnd(Sep);

    public string GameRoot => root;
    public string StateDir => Path.Combine(root, ".modkit");
    string StatePath => Path.Combine(StateDir, "state.json");
    string StagingDir(string mod) => Path.Combine(StateDir, "staging", mod);
    string Staged(string mod, string dest) => Path.Combine(StagingDir(mod), dest);
    public string StagedPath(string mod, string dest) => Staged(mod, dest);
    string OriginalPath(string rel) => Path.Combine(StateDir, "originals", rel);
    string Abs(string rel) => Path.Combine(root, rel);

    public GameState GetState() => Load();

    /// <summary>Oyun klasorune yazilabiliyor mu? (Program Files gibi yerlerde yonetici izni gerekebilir.)</summary>
    public static bool CanWrite(string gameRoot)
    {
        try
        {
            var probe = Path.Combine(gameRoot, ".modkit_yazma_testi_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(probe);
            Directory.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    GameState Load()
    {
        if (!File.Exists(StatePath)) return new();
        try
        {
            var st = JsonSerializer.Deserialize<GameState>(Retry(() => File.ReadAllText(StatePath)), Json) ?? new();
            st.Deployed = new(st.Deployed, Cmpr);
            return st;
        }
        catch (JsonException)
        {
            // state.json elle bozulmus/duzenlenmis: yedegini al, bos durumla devam et (uygulama cokmesin)
            try { File.Copy(StatePath, StatePath + ".bozuk", overwrite: true); } catch (IOException) { }
            return new();
        }
    }

    void Save(GameState st)
    {
        Directory.CreateDirectory(StateDir);
        var tmp = StatePath + ".tmp";
        var json = JsonSerializer.Serialize(st, Json);
        Retry(() => { File.WriteAllText(tmp, json); File.Move(tmp, StatePath, overwrite: true); return 0; });
    }

    /// <summary>
    /// Arka plan taramasi state.json'u okurken yazma (ya da tersi) "dosya kullanimda" hatasi verebilir;
    /// cakisma milisaniyeler surer, birkac kez tekrar denemek yeter.
    /// </summary>
    static T Retry<T>(Func<T> io)
    {
        for (int i = 0; ; i++)
        {
            try { return io(); }
            catch (IOException) when (i < 8) { System.Threading.Thread.Sleep(25 * (i + 1)); }
        }
    }

    static ModEntry Find(GameState st, string name) =>
        st.Mods.FirstOrDefault(m => m.Name.Equals(name, Cmp))
        ?? throw new InvalidOperationException(L.F("'{0}' kurulu değil.", name));

    public IReadOnlyList<ModEntry> List() => Load().Mods;

    public static InstallPlan Plan(string root, GameProfile profile, string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var plan = LayoutAnalyzer.Analyze(root, profile,
            zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).Select(e => e.FullName));
        NestThunderstorePackage(zip, plan);
        return plan;
    }

    /// <summary>
    /// Thunderstore paketlerinin manifest.json, icon.png ve dll'leri hepsi BepInEx/plugins kokune duserse
    /// her yeni mod oncekinin manifest'ini ezer (sahte cakisma). r2modman gibi her paketi kendi klasorune koyariz;
    /// BepInEx alt klasorlerdeki eklentileri de yukler.
    /// </summary>
    static void NestThunderstorePackage(ZipArchive zip, InstallPlan plan)
    {
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.Equals("manifest.json", Cmp));
        if (entry == null) return;
        string? name;
        try
        {
            using var s = entry.Open();
            using var doc = JsonDocument.Parse(s);
            if (!doc.RootElement.TryGetProperty("version_number", out _)) return;
            name = doc.RootElement.TryGetProperty("name", out var n) ? n.GetString() : null;
        }
        catch (JsonException) { return; }
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.StartsWith('.')) return;

        const string plugins = "BepInEx/plugins/";
        for (int i = 0; i < plan.Files.Count; i++)
        {
            var dest = plan.Files[i].Dest.Replace('\\', '/');
            if (dest.StartsWith(plugins, Cmp) && dest.IndexOf('/', plugins.Length) < 0)
                plan.Files[i] = plan.Files[i] with { Dest = plugins + name + "/" + dest[plugins.Length..] };
        }
    }

    public void Add(string zipPath, string name, InstallPlan plan)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.StartsWith('.'))
            throw new ArgumentException(L.T("Mod adında geçersiz karakter var."));
        if (plan.Unsafe.Count > 0)
            throw new InvalidOperationException(L.F("Güvensiz zip yolu engellendi: {0}", plan.Unsafe[0]));
        if (plan.Files.Count == 0)
            throw new InvalidOperationException(L.T("Zip'te kurulacak dosya yok."));

        var st = Load();
        if (st.Mods.Any(m => m.Name.Equals(name, Cmp)))
            throw new InvalidOperationException(L.F("'{0}' zaten kurulu. Önce kaldır.", name));

        var stage = StagingDir(name);
        var stageFull = Path.GetFullPath(stage) + Sep;

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in plan.Files) map[f.Entry] = f.Dest.Replace('\\', '/').Trim('/');

        foreach (var dest in map.Values)
        {
            if (dest.Split('/')[0].Equals(".modkit", Cmp))
                throw new InvalidOperationException(L.F("Mod, yönetici klasörüne yazmaya çalışıyor: {0}", dest));
            if (!Path.GetFullPath(Path.Combine(stage, dest)).StartsWith(stageFull, Cmp))
                throw new InvalidOperationException(L.F("Güvensiz hedef yol engellendi: {0}", dest));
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

    public DeployResult ImportExternalMod(string name, IEnumerable<string> relativeFiles, bool forceCopy = false)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.StartsWith('.'))
            throw new ArgumentException(L.T("Mod adında geçersiz karakter var."));

        var st = Load();
        var uniqueName = name;
        int suffix = 2;
        while (st.Mods.Any(m => m.Name.Equals(uniqueName, Cmp)))
            uniqueName = $"{name}_{suffix++}";

        var relList = relativeFiles
            .Select(f => f.Replace('\\', '/').Trim('/'))
            .Where(f => !string.IsNullOrWhiteSpace(f) && !f.Split('/')[0].Equals(".modkit", Cmp))
            .Distinct(Cmpr)
            .ToList();

        if (relList.Count == 0)
            throw new InvalidOperationException(L.T("İçe aktarılacak dosya bulunamadı."));

        var stage = StagingDir(uniqueName);
        var moved = new List<string>();
        try
        {
            foreach (var rel in relList)
            {
                var src = Abs(rel);
                if (!File.Exists(src)) continue;
                var dst = Path.GetFullPath(Path.Combine(stage, rel));
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Move(src, dst, overwrite: true);
                moved.Add(rel);
            }
        }
        finally
        {
            // Yarida bir dosya kilitli olsa bile depoya tasinanlar kayda gecsin; yoksa oyun klasorunden kaybolurlar.
            if (moved.Count > 0)
            {
                st.Mods.Add(new ModEntry { Name = uniqueName, Files = moved });
                Save(st);
            }
        }

        if (moved.Count == 0)
            throw new InvalidOperationException(L.T("Dosyalar oyun klasöründe bulunamadı."));
        return Deploy(forceCopy);
    }

    public int DeleteExternalFiles(IEnumerable<string> relativeFiles)
    {
        int removed = 0;
        foreach (var rel in relativeFiles)
        {
            var abs = Abs(rel.Replace('\\', '/').Trim('/'));
            if (File.Exists(abs))
            {
                File.Delete(abs);
                removed++;
            }
        }
        return removed;
    }

    // ---------- Mod profilleri ----------
    public const string DefaultProfile = "Varsayılan";

    /// <summary>Aktif profilin secimini (acik modlar) profil listesine yazar.</summary>
    static void Snapshot(GameState st) =>
        st.Profiles[st.ActiveProfile] = st.Mods.Where(m => m.Enabled).Select(m => m.Name).ToList();

    public (string Active, List<(string Name, int Enabled)> Profiles) GetProfiles()
    {
        var st = Load();
        Snapshot(st);
        return (st.ActiveProfile, st.Profiles.Select(kv => (kv.Key, kv.Value.Count)).ToList());
    }

    public void CreateProfile(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Length > 40) throw new ArgumentException(L.T("Profil adı 1-40 karakter olmalı."));
        var st = Load();
        Snapshot(st);
        if (st.Profiles.Keys.Any(k => k.Equals(name, Cmp))) throw new InvalidOperationException(L.F("'{0}' adında bir profil zaten var.", name));
        st.Profiles[name] = []; // yeni profil bos baslar: tum modlar kapali
        Save(st);
    }

    public DeployResult SwitchProfile(string name, bool forceCopy = false)
    {
        var st = Load();
        if (name == st.ActiveProfile) return new DeployResult();
        if (!st.Profiles.TryGetValue(name, out var on)) throw new InvalidOperationException(L.F("'{0}' profili bulunamadı.", name));
        Snapshot(st);
        var set = new HashSet<string>(on, Cmpr);
        foreach (var m in st.Mods) m.Enabled = set.Contains(m.Name);
        st.ActiveProfile = name;
        Save(st);
        return Deploy(forceCopy);
    }

    public void DeleteProfile(string name)
    {
        var st = Load();
        if (name == st.ActiveProfile) throw new InvalidOperationException(L.T("Kullanımdaki profil silinemez; önce başka profile geç."));
        st.Profiles.Remove(name);
        Save(st);
    }

    public DeployResult Remove(string name, bool forceCopy = false)
    {
        var st = Load();
        st.Mods.Remove(Find(st, name));
        foreach (var list in st.Profiles.Values) list.RemoveAll(n => n.Equals(name, Cmp));
        Save(st);
        var res = Deploy(forceCopy);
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

    public DeployResult SetPriority(string name, int position, bool forceCopy = false)
    {
        var st = Load();
        var m = Find(st, name);
        st.Mods.Remove(m);
        st.Mods.Insert(Math.Clamp(position - 1, 0, st.Mods.Count), m);
        Save(st);
        return Deploy(forceCopy);
    }

    public List<ConflictItem> Conflicts()
    {
        var d = new Dictionary<string, List<string>>(Cmpr);
        foreach (var m in Load().Mods.Where(m => m.Enabled))
            foreach (var f in m.Files)
            {
                if (!d.TryGetValue(f, out var l)) d[f] = l = [];
                l.Add(m.Name);
            }
        return d.Where(kv => kv.Value.Count > 1).OrderBy(kv => kv.Key, Cmpr)
                .Select(kv => new ConflictItem { Dest = kv.Key, Mods = kv.Value }).ToList();
    }

    public DeployResult Deploy(bool forceCopy = false)
    {
        var st = Load();
        var res = new DeployResult();

        var winners = new Dictionary<string, string>(Cmpr);
        var count = new Dictionary<string, int>(Cmpr);
        foreach (var m in st.Mods.Where(m => m.Enabled))
            foreach (var f in m.Files) { winners[f] = m.Name; count[f] = count.GetValueOrDefault(f) + 1; }
        res.Conflicts = count.Where(kv => kv.Value > 1).Select(kv => kv.Key).OrderBy(x => x, Cmpr).ToList();

        // Yarida hata olursa (orn. oyun acik, dosya kilitli) o ana kadar tasinan orijinaller ve
        // dagitilan dosyalar yine de kaydedilmeli; yoksa Geri Al onlari bulamaz.
        try
        {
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
            if (!wanted) RestoreOriginal(st, dest);
        }

        foreach (var (dest, mod) in winners)
        {
            if (st.Deployed.ContainsKey(dest)) continue;
            var src = Staged(mod, dest);
            if (!File.Exists(src)) { res.Warnings.Add(L.F("Staging dosyası yok: {0}/{1}", mod, dest)); continue; }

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
                    res.Warnings.Add(L.F("Dışarıdan değiştirilmiş dosyanın üzerine yazıldı: {0}", dest));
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
        }
        finally { Save(st); }
        return res;
    }

    public int Purge()
    {
        var st = Load();
        int n = 0;
        try
        {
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
        }
        finally { Save(st); } // yarida kalsa da yapilan geri almalar kaydedilsin
        return n;
    }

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
