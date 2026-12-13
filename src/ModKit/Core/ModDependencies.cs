using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace ModKit.Core;

/// <summary>Acik bir modun ihtiyac duydugu ama acik olmayan mod. Disabled: kurulu ama kapali.</summary>
public record MissingDependency(string Mod, string Name, string? Url, bool Disabled)
{
    public string Label => Disabled ? L.F("{0}  (kurulu ama kapalı)", Name) : Name;
    public System.Windows.Visibility UrlVisibility => Url == null ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
}

/// <summary>
/// Mod gereksinimlerini modlarin kendi bilgi dosyalarindan okur:
/// Thunderstore manifest.json ("dependencies"), RimWorld About/About.xml ("modDependencies"),
/// Bethesda .esp/.esm/.esl basligindaki master listesi.
/// </summary>
public static class ModDependencies
{
    static readonly StringComparer Cmp = StringComparer.OrdinalIgnoreCase;

    // Bir dosyanin sagladigi ve istedigi seyler. Kind: ts | rw | esp
    record Need(string Kind, string Key, string Name, string? Url);

    public static List<MissingDependency> FindMissing(ModStore store, string? steamAppId)
    {
        var st = store.GetState();
        var root = store.GameRoot;
        var providedOn = new HashSet<string>(Cmp);   // "kind:key"
        var providedOff = new HashSet<string>(Cmp);
        var needs = new List<(string Mod, Need Need)>();

        foreach (var m in st.Mods)
            foreach (var rel in m.Files)
            {
                var path = store.StagedPath(m.Name, rel);
                var (prov, req) = Read(path, rel);
                foreach (var p in prov) (m.Enabled ? providedOn : providedOff).Add(p);
                if (m.Enabled) needs.AddRange(req.Select(r => (m.Name, r)));
            }
        if (needs.Count == 0) return [];

        // Oyun klasorunde zaten olanlar (elle kurulmus modlar, oyunun kendi dosyalari)
        foreach (var p in ScanGameFolder(root, steamAppId, needs.Select(n => n.Need.Kind).ToHashSet()))
            providedOn.Add(p);

        var result = new List<MissingDependency>();
        var seen = new HashSet<string>(Cmp);
        foreach (var (mod, n) in needs)
        {
            var key = n.Kind + ":" + n.Key;
            if (providedOn.Contains(key) || IsBuiltIn(n, root, st) || !seen.Add(mod + "|" + key)) continue;
            result.Add(new MissingDependency(mod, n.Name, n.Url, providedOff.Contains(key)));
        }
        return result;
    }

    /// <summary>Oyunla gelen ya da altyapi olarak kurulan gereksinimler.</summary>
    static bool IsBuiltIn(Need n, string root, GameState st) => n.Kind switch
    {
        // BepInExPack: altyapi oyun klasorunde kuruluysa (ModKit altyapi kurulumu ya da elle) tamam
        "ts" => n.Key.StartsWith("BepInExPack", StringComparison.OrdinalIgnoreCase) &&
                (File.Exists(Path.Combine(root, "BepInEx", "core", "BepInEx.dll")) ||
                 File.Exists(Path.Combine(root, "BepInEx", "core", "BepInEx.Core.dll")) ||
                 st.Mods.Any(m => m.Enabled && m.Files.Any(f => f.EndsWith("BepInEx/core/BepInEx.dll", StringComparison.OrdinalIgnoreCase)))),
        // Oyunun kendisi ve DLC'leri
        "rw" => n.Key.StartsWith("ludeon.rimworld", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    static (List<string> Provides, List<Need> Requires) Read(string path, string rel)
    {
        var provides = new List<string>();
        var requires = new List<Need>();
        var file = Path.GetFileName(rel);
        try
        {
            if (file.Equals("manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
                var r = doc.RootElement;
                if (!r.TryGetProperty("version_number", out _)) return (provides, requires); // Thunderstore degil
                if (r.TryGetProperty("name", out var nm) && nm.GetString() is { } name) provides.Add("ts:" + name);
                if (r.TryGetProperty("dependencies", out var deps) && deps.ValueKind == JsonValueKind.Array)
                    foreach (var d in deps.EnumerateArray())
                        if (ParseThunderstore(d.GetString()) is { } need) requires.Add(need);
            }
            else if (file.Equals("About.xml", StringComparison.OrdinalIgnoreCase) && rel.Replace('\\', '/').Contains("/About/", StringComparison.OrdinalIgnoreCase))
            {
                var x = XDocument.Load(path).Root;
                if (x?.Element("packageId")?.Value.Trim() is { Length: > 0 } id) provides.Add("rw:" + id);
                foreach (var li in x?.Element("modDependencies")?.Elements("li") ?? [])
                {
                    var pid = li.Element("packageId")?.Value.Trim();
                    if (string.IsNullOrEmpty(pid)) continue;
                    var url = li.Element("steamWorkshopUrl")?.Value.Trim() ?? li.Element("downloadUrl")?.Value.Trim();
                    var display = li.Element("displayName")?.Value.Trim() is { Length: > 0 } dn ? dn : pid;
                    // steam:// adresi Steam istemcisinde acilir; adres yoksa Atolye'de ada gore ara
                    if (!(Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "steam"))
                        url = "https://steamcommunity.com/workshop/browse/?appid=294100&searchtext=" + Uri.EscapeDataString(display);
                    requires.Add(new Need("rw", pid, display, url));
                }
            }
            else if (IsPlugin(file))
            {
                provides.Add("esp:" + file);
                foreach (var master in Masters(path))
                    requires.Add(new Need("esp", master, master, "https://www.nexusmods.com/search/?gsearch=" + Uri.EscapeDataString(Path.GetFileNameWithoutExtension(master))));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or System.Xml.XmlException or InvalidOperationException) { }
        return (provides, requires);
    }

    /// <summary>"Yazar-ModAdi-1.2.3" -> gereksinim.</summary>
    static Need? ParseThunderstore(string? dep)
    {
        var parts = dep?.Split('-');
        if (parts == null || parts.Length < 3) return null;
        var name = string.Join("-", parts[1..^1]);
        return new Need("ts", name, name.Replace('_', ' '), $"https://thunderstore.io/package/{parts[0]}/{name}/");
    }

    static bool IsPlugin(string file) =>
        file.EndsWith(".esp", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) ||
        file.EndsWith(".esl", StringComparison.OrdinalIgnoreCase);

    /// <summary>TES4 (Oblivion ve sonrasi) plugin basligindaki MAST kayitlari.</summary>
    public static List<string> Masters(string path)
    {
        var list = new List<string>();
        using var fs = File.OpenRead(path);
        using var br = new BinaryReader(fs);
        if (fs.Length < 24 || Encoding.ASCII.GetString(br.ReadBytes(4)) != "TES4") return list;
        long size = br.ReadUInt32();
        fs.Position = 20;
        int header = Encoding.ASCII.GetString(br.ReadBytes(4)) == "HEDR" ? 20 : 24; // Oblivion basligi 4 bayt kisa
        fs.Position = header;
        long end = Math.Min(fs.Length, header + size);
        while (fs.Position + 6 <= end)
        {
            var type = Encoding.ASCII.GetString(br.ReadBytes(4));
            int len = br.ReadUInt16();
            var data = br.ReadBytes(len);
            if (type == "MAST") list.Add(Encoding.Latin1.GetString(data).TrimEnd('\0'));
        }
        return list;
    }

    /// <summary>Oyun klasorunde zaten bulunan modlar/eklentiler (yalnizca gereken turler taranir).</summary>
    static IEnumerable<string> ScanGameFolder(string root, string? steamAppId, HashSet<string> kinds)
    {
        var found = new List<string>();
        if (kinds.Contains("ts"))
        {
            var plugins = Path.Combine(root, "BepInEx", "plugins");
            foreach (var mf in SafeFiles(plugins, "manifest.json", 3))
                found.AddRange(Read(mf, "x/manifest.json").Provides);
        }
        if (kinds.Contains("rw"))
        {
            var dirs = new List<string> { Path.Combine(root, "Mods"), Path.Combine(root, "Data") };
            if (SteamWorkshop.FindContentDir(root, steamAppId) is { } ws) dirs.Add(ws);
            foreach (var d in dirs)
                foreach (var about in SafeFiles(d, "About.xml", 2))
                    found.AddRange(Read(about, "x/About/About.xml").Provides);
        }
        if (kinds.Contains("esp"))
        {
            foreach (var f in SafeFiles(Path.Combine(root, "Data"), "*.es?", 0))
                if (IsPlugin(f)) found.Add("esp:" + Path.GetFileName(f));
        }
        return found;
    }

    static IEnumerable<string> SafeFiles(string dir, string pattern, int depth)
    {
        if (!Directory.Exists(dir)) return [];
        try
        {
            return Directory.EnumerateFiles(dir, pattern, new EnumerationOptions
            { RecurseSubdirectories = depth > 0, MaxRecursionDepth = depth, IgnoreInaccessible = true }).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }
}
