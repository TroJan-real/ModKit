using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ModKit.Core;

public record PlannedFile(string Entry, string Dest);

public class InstallPlan
{
    public int Strip { get; set; }
    public string Base { get; set; } = "";
    public double Confidence { get; set; }
    public bool NeedsChoice { get; set; }
    public List<PlannedFile> Files { get; } = [];
    public List<string> Skipped { get; } = [];
    public List<string> Unsafe { get; } = [];
    public List<string> Notes { get; } = [];
}

public static class LayoutAnalyzer
{
    const double MaxPerFile = 5;
    static readonly StringComparison Oic = StringComparison.OrdinalIgnoreCase;

    static readonly HashSet<string> DocExt = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".url", ".pdf", ".rtf", ".jpg", ".jpeg", ".png", ".gif", ".html" };

    static readonly Regex OptionName = new(
        @"option|variant|alternat|optional|choose|choice|opsiyon|se[cç]enek|version|addon|patch",
        RegexOptions.IgnoreCase);

    public static InstallPlan Analyze(string root, GameProfile profile, IEnumerable<string> entryNames)
    {
        var plan = new InstallPlan();
        var game = new GameView(root);

        var files = new List<(string Entry, string[] Segs)>();
        foreach (var raw in entryNames)
        {
            var e = raw.Replace('\\', '/').TrimStart('/');
            if (e == "" || e.EndsWith('/')) continue;
            var segs = e.Split('/');
            if (segs.Contains("..") || e.Contains(':')) { plan.Unsafe.Add(e); continue; }
            if (IsJunk(e)) { plan.Skipped.Add(e); continue; }
            files.Add((e, segs));
        }
        if (files.Count == 0)
        {
            plan.Notes.Add(L.T("Zip'te kurulabilir dosya yok."));
            plan.NeedsChoice = true;
            return plan;
        }

        if (files.Any(f => f.Entry.EndsWith("fomod/ModuleConfig.xml", Oic)))
        {
            plan.NeedsChoice = true;
            plan.Notes.Add(L.T("FOMOD (seçenekli kurulum) var; seçenekleri otomatik seçemem."));
        }

        if (files.Any(f => !(f.Segs.Length == 1 && IsDoc(f.Segs[0]))))
            files.RemoveAll(f =>
            {
                if (f.Segs.Length == 1 && IsDoc(f.Segs[0])) { plan.Skipped.Add(f.Entry); return true; }
                return false;
            });

        // Karisik zip: bir ust klasor mod altyapisi (BepInEx klasoru, winhttp.dll, doorstop_config.ini) iceriyorsa
        // o klasorun icerigi oyun kokune kurulur, kalan dosyalar normal planlanir.
        var overlay = new List<PlannedFile>();
        {
            static bool IsRootMarker(string[] rel) => rel.Length > 0 &&
                (rel[0].Equals("BepInEx", StringComparison.OrdinalIgnoreCase) ||
                 rel[0].Equals("winhttp.dll", StringComparison.OrdinalIgnoreCase) ||
                 rel[0].Equals("doorstop_config.ini", StringComparison.OrdinalIgnoreCase));
            var overlayDirs = files.Where(x => x.Segs.Length > 1)
                                   .GroupBy(x => x.Segs[0], StringComparer.OrdinalIgnoreCase)
                                   .Where(grp => grp.Any(x => IsRootMarker(x.Segs.Skip(1).ToArray())))
                                   .Select(grp => grp.Key).ToList();
            if (overlayDirs.Count > 0 &&
                files.Any(x => !overlayDirs.Contains(x.Segs[0], StringComparer.OrdinalIgnoreCase)))
            {
                foreach (var dir in overlayDirs)
                {
                    foreach (var item in files.Where(y => y.Segs.Length > 1 && y.Segs[0].Equals(dir, StringComparison.OrdinalIgnoreCase)))
                        overlay.Add(new PlannedFile(item.Entry, string.Join('/', item.Segs.Skip(1))));
                    plan.Notes.Add(L.F("\"{0}\" klasörü mod altyapısı (BepInEx) içeriyor, oyun köküne kurulacak.", dir));
                }
                files.RemoveAll(x => x.Segs.Length > 1 && overlayDirs.Contains(x.Segs[0], StringComparer.OrdinalIgnoreCase));
            }
        }

        // Exe'nin yanina giden dosyalar: proxy DLL'ler (UE4SS dwmapi.dll, ASI yukleyici dinput8.dll, ReShade/ENB d3d11.dll...)
        // ve ue4ss klasoru. Bulunduklari klasor oyunun exe klasorune eslenir (Unreal: <Proje>/Binaries/Win64).
        string? exeDir = null;
        {
            var anchors = files.Select(f => ExeAnchor(f.Segs)).OfType<string[]>()
                               .DistinctBy(a => string.Join('/', a), StringComparer.OrdinalIgnoreCase).OrderBy(a => a.Length).ToList();
            if (anchors.Count > 0)
            {
                exeDir = ExeDir(root, profile);
                var anchored = files.Where(f => anchors.Any(a => Under(f.Segs, a))).ToList();
                foreach (var (entry, segs) in anchored)
                {
                    var rest = segs[anchors.First(a => Under(segs, a)).Length..];
                    var rule = rest.Length == 1 && !ProxyDlls.Contains(rest[0]) ? FindRule(profile, rest[0]) : null;
                    if (rest.Length == 1 && rule == null && IsDoc(rest[0])) { plan.Skipped.Add(entry); continue; }
                    overlay.Add(new(entry, rule != null ? Join(ResolveRel(root, rule.Target), rest[0]) : Join(exeDir, string.Join('/', rest))));
                }
                files.RemoveAll(anchored.Contains);
                plan.Notes.Add(L.F("Mod yükleyici / DLL dosyaları oyunun exe klasörüne kurulacak: {0}", exeDir == "" ? L.T("(oyun kökü)") : exeDir));
            }
        }

        // UE4SS script modu (<Ad>/Scripts/main.lua ya da <Ad>/dlls/main.dll): <exe klasoru>/ue4ss/Mods/<Ad>/
        {
            var roots = files.Select(f => f.Segs.Length >= 3 && (f.Segs[^2].Equals("Scripts", Oic) && f.Segs[^1].Equals("main.lua", Oic)
                                                               || f.Segs[^2].Equals("dlls", Oic) && f.Segs[^1].Equals("main.dll", Oic))
                                          ? f.Segs[..^2] : null).OfType<string[]>()
                             .DistinctBy(a => string.Join('/', a), StringComparer.OrdinalIgnoreCase).ToList();
            if (roots.Count > 0)
            {
                exeDir ??= ExeDir(root, profile);
                var modsDir = !Directory.Exists(Path.Combine(root, exeDir, "ue4ss")) && Directory.Exists(Path.Combine(root, exeDir, "Mods"))
                    ? Join(exeDir, "Mods") : Join(exeDir, "ue4ss/Mods"); // UE4SS 3.x: ue4ss/Mods, eskiler: Mods
                var moved = files.Where(f => roots.Any(r => Under(f.Segs, r))).ToList();
                foreach (var (entry, segs) in moved)
                {
                    var r = roots.First(x => Under(segs, x));
                    overlay.Add(new(entry, Join(modsDir, string.Join('/', segs[(r.Length - 1)..]))));
                }
                files.RemoveAll(moved.Contains);
                plan.Notes.Add(L.F("UE4SS script modu: {0}", string.Join(", ", roots.Select(r => Join(modsDir, r[^1])).Take(6))));
            }
        }

        if (files.Count == 0)
        {   // her sey bilinen yerlere gitti
            plan.Files.AddRange(overlay);
            plan.Confidence = 1;
            return plan;
        }

        var mf = ResolveRel(root, profile.ModFolder);
        if (TryPlanPackages(plan, files, overlay, mf)) return plan;

        int maxStrip = 0;
        while (maxStrip < 3 && files.All(f => f.Segs.Length > maxStrip + 1)
               && files.Select(f => f.Segs[maxStrip]).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            maxStrip++;

        var bases = new List<string> { "" };
        if (mf != "") bases.Add(mf);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int s = 0; s <= maxStrip; s++)
            foreach (var n in files.Where(f => f.Segs.Length > s + 1).Select(f => f.Segs[s])
                                   .Distinct(StringComparer.OrdinalIgnoreCase).Take(8))
            {
                if (!seen.Add(n)) continue;
                foreach (var parent in game.FindParents(n))
                    if (bases.Count < 24 && !bases.Contains(parent, StringComparer.OrdinalIgnoreCase))
                        bases.Add(parent);
            }

        var cands = new List<(int Strip, string Base, double Score, int Scored)>();
        for (int s = 0; s <= maxStrip; s++)
            foreach (var b in bases)
            {
                double score = 0; int scored = 0;
                foreach (var f in files)
                {
                    var segs = f.Segs.Skip(s).ToArray();
                    if (segs.Length == 1 && IsDoc(segs[0]) && FindRule(profile, segs[0]) == null) continue;
                    scored++;
                    score += ScoreFile(game, profile, segs, b, mf);
                }
                cands.Add((s, b, score, scored));
            }

        var best = cands.OrderByDescending(c => c.Score)
                        .ThenByDescending(c => c.Base.Equals(mf, Oic))
                        .ThenBy(c => c.Strip)
                        .ThenBy(c => c.Base.Length)
                        .First();

        plan.Strip = best.Strip;
        plan.Base = best.Base;
        plan.Confidence = best.Scored == 0 ? 0 : Math.Min(1, best.Score / (best.Scored * MaxPerFile));

        foreach (var f in files)
        {
            var segs = f.Segs.Skip(best.Strip).ToArray();
            if (segs.Length == 1)
            {
                var rule = FindRule(profile, segs[0]);
                if (rule != null) { plan.Files.Add(new(f.Entry, Join(ResolveRel(root, rule.Target), segs[0]))); continue; }
                if (IsDoc(segs[0])) { plan.Skipped.Add(f.Entry); continue; }
            }
            plan.Files.Add(new(f.Entry, Join(best.Base, string.Join('/', segs))));
        }

        plan.Files.AddRange(overlay);

        if (plan.Files.Count == 0)
        {
            plan.NeedsChoice = true;
            plan.Notes.Add(L.T("Kurulacak dosya kalmadı (sadece doküman?)."));
            return plan;
        }

        if (best.Strip > 0)
            plan.Notes.Add(L.F("Wrapper klasör atlandı: {0}", string.Join('/', files[0].Segs.Take(best.Strip))));
        plan.Notes.Add(L.F("Hedef klasör: {0}", (best.Base == "" ? L.T("(oyun kökü)") : best.Base)));

        var tops = files.Select(f => f.Segs.Skip(best.Strip).ToArray())
                        .Where(sg => sg.Length > 1).Select(sg => sg[0])
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool anyKnown = tops.Any(t => game.DirExists(Join(best.Base, t)));
        if (!anyKnown && tops.Count >= 2 && tops.Any(t => OptionName.IsMatch(t)))
        {
            plan.NeedsChoice = true;
            plan.Notes.Add(L.F("Seçenek klasörleri gibi görünüyor, hepsini kurmak karışıklık yaratır: {0}", string.Join(", ", tops.Take(6))));
        }
        else if (plan.Confidence < 0.15)
            plan.Notes.Add(L.T("Güven düşük: oyunda eşleşen klasör bulunamadı, profildeki mod klasörü varsayıldı."));

        if (files.Any(f => f.Segs.Length <= 2 &&
                           (f.Entry.EndsWith(".exe", Oic) || f.Entry.EndsWith(".msi", Oic))))
            plan.Notes.Add(L.T("Zip içinde .exe/.msi var; bu mod değil, bir installer olabilir. Kontrol et."));

        return plan;
    }

    /// <summary>
    /// Zip'teki klasor kendi basina bir mod paketiyse (RimWorld About/About.xml, SMAPI manifest.json) paket klasoru
    /// oldugu gibi mod klasorune kurulur: Paket/About/... -> Mods/Paket/About/...
    /// Klasor eslestirmesine birakilirsa RimWorld modlari oyunun Data/Core klasorune (About, Defs, Textures orada da var) duser.
    /// </summary>
    static bool TryPlanPackages(InstallPlan plan, List<(string Entry, string[] Segs)> files, List<PlannedFile> overlay, string mf)
    {
        if (mf == "") return false;
        var roots = new List<string[]>();
        foreach (var (_, segs) in files)
            for (int i = 1; i < segs.Length; i++)
            {
                bool about = i == segs.Length - 2 && segs[i].Equals("About", Oic) && segs[i + 1].Equals("About.xml", Oic);
                bool manifest = i == segs.Length - 1 && segs[i].Equals("manifest.json", Oic);
                if (about || manifest) { roots.Add(segs[..i]); break; }
            }
        if (roots.Count == 0) return false;

        // ic ice paketlerde en distaki gecerli
        roots = roots.Where(r => !roots.Any(o => o.Length < r.Length && Under(r, o)))
                     .DistinctBy(r => string.Join('/', r), StringComparer.OrdinalIgnoreCase).ToList();
        if (!files.All(f => roots.Any(r => Under(f.Segs, r)))) return false;

        foreach (var (entry, segs) in files)
        {
            var r = roots.First(x => Under(segs, x));
            plan.Files.Add(new(entry, Join(mf, string.Join('/', segs.Skip(r.Length - 1)))));
        }
        plan.Files.AddRange(overlay);
        plan.Base = mf;
        plan.Strip = roots.Min(r => r.Length) - 1;
        plan.Confidence = 1;
        plan.Notes.Add(L.F("Mod paketi olarak kurulacak: {0}", string.Join(", ", roots.Select(r => Join(mf, r[^1])).Take(6))));
        return true;
    }

    /// <summary>
    /// Profildeki Unreal yolu (Content/..., Binaries/...) oyun kokunde yoksa, onu iceren proje klasorunun altina tasir:
    /// Content/Paks/~mods -> [Proje]/Content/Paks/~mods. Diger yollar oldugu gibi kalir.
    /// </summary>
    public static string ResolveRel(string root, string rel)
    {
        rel = Norm(rel);
        var first = rel.Split('/')[0];
        if (!(first.Equals("Content", Oic) || first.Equals("Binaries", Oic)) || Directory.Exists(Path.Combine(root, first)))
            return rel;
        try
        {
            var hits = Directory.EnumerateDirectories(root)
                .Where(d => !Path.GetFileName(d).Equals("Engine", Oic) && Directory.Exists(Path.Combine(d, first)))
                .Take(2).ToList();
            if (hits.Count == 1) return Join(Path.GetFileName(hits[0]), rel);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return rel;
    }

    static double ScoreFile(GameView game, GameProfile p, string[] segs, string baseRel, string modFolder)
    {
        if (segs.Length == 1)
        {
            if (FindRule(p, segs[0]) != null) return 3;
            return game.HasExt(baseRel, Path.GetExtension(segs[0])) ? 0.25 : 0;
        }
        var d1 = Join(baseRel, segs[0]);
        if (game.DirExists(d1))
        {
            double s = 3;
            if (segs.Length > 2 && game.DirExists(Join(d1, segs[1]))) s += 2;
            return s;
        }
        // mod klasoru oyunda henuz yoksa da gecerli hedef sayilir (dagitim olusturur, purge siler)
        return game.DirExists(baseRel) || (baseRel != "" && baseRel.Equals(modFolder, Oic)) ? 0.5 : 0;
    }

    static ExtRule? FindRule(GameProfile p, string fileName)
    {
        var ext = Path.GetExtension(fileName);
        return ext == "" ? null : p.Rules.FirstOrDefault(r => r.Ext.Any(x => x.Equals(ext, Oic)));
    }

    static bool IsDoc(string name) => DocExt.Contains(Path.GetExtension(name));

    static bool IsJunk(string e) =>
        e.StartsWith("__MACOSX/", Oic) ||
        e.EndsWith(".DS_Store", Oic) || e.EndsWith("Thumbs.db", Oic) || e.EndsWith("desktop.ini", Oic);

    static bool Under(string[] segs, string[] r) =>
        segs.Length > r.Length && r.Select((x, k) => x.Equals(segs[k], Oic)).All(b => b);

    // Oyunun exe'si yanina konan "proxy" DLL'ler: oyun bunlari sistem DLL'i sanip yukler, mod yukleyicileri boyle calisir.
    static readonly HashSet<string> ProxyDlls = new(StringComparer.OrdinalIgnoreCase)
    {
        "dwmapi.dll", "winhttp.dll", "version.dll", "dinput8.dll", "dxgi.dll", "d3d9.dll", "d3d11.dll", "d3d12.dll",
        "xinput1_3.dll", "xinput1_4.dll", "winmm.dll", "dsound.dll"
    };

    /// <summary>Dosya exe klasorune ait bir yukleyicinin parcasiysa, zip'te exe klasorune denk gelen yol (en fazla bir sarmalayici klasor).</summary>
    static string[]? ExeAnchor(string[] segs)
    {
        if (segs.Length <= 2 && ProxyDlls.Contains(segs[^1])) return segs[..^1];
        for (int i = 0; i <= 1 && i + 1 < segs.Length; i++)
            if (segs[i].Equals("ue4ss", Oic) && (segs[i + 1].Equals("UE4SS.dll", Oic) || segs[i + 1].Equals("UE4SS-settings.ini", Oic)))
                return segs[..i];
        return null;
    }

    /// <summary>Oyun exe'sinin klasoru (koke gore). Unreal'da *-Shipping.exe <Proje>/Binaries/Win64 icindedir; bulunamazsa kok.</summary>
    static string ExeDir(string root, GameProfile p)
    {
        foreach (var exe in p.Exe.Select(Path.GetFileName).OfType<string>().Where(n => n != "").OrderBy(n => n.Contains("Shipping", Oic) ? 0 : 1))
            if (FindFile(root, exe) is { } hit)
            {
                var d = Norm(Path.GetRelativePath(root, Path.GetDirectoryName(hit)!));
                return d == "." ? "" : d;
            }
        var bw = ResolveRel(root, "Binaries/Win64");
        return Directory.Exists(Path.Combine(root, bw)) ? bw : "";
    }

    static string? FindFile(string root, string name)
    {
        // ponytail: en fazla 4 seviye / 400 klasor; oyun verisi (Content, Engine...) atlanir
        var queue = new Queue<(string Dir, int Depth)>([(root, 0)]);
        int seen = 0;
        while (queue.Count > 0 && seen++ < 400)
        {
            var (dir, depth) = queue.Dequeue();
            try
            {
                var f = Path.Combine(dir, name);
                if (File.Exists(f)) return f;
                if (depth < 4)
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        var n = Path.GetFileName(sub);
                        if (!n.StartsWith('.') && !n.Equals("Content", Oic) && !n.Equals("Engine", Oic) && !n.Equals("Saved", Oic))
                            queue.Enqueue((sub, depth + 1));
                    }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    static string Norm(string s) => s.Replace('\\', '/').Trim('/');
    static string Join(string a, string b) => a == "" ? b : a.TrimEnd('/') + "/" + b;

    sealed class GameView(string root)
    {
        readonly Dictionary<string, bool> dirs = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, HashSet<string>> exts = new(StringComparer.OrdinalIgnoreCase);

        string Abs(string rel) => Path.Combine(root, rel);

        public bool DirExists(string rel)
        {
            rel = Norm(rel);
            if (rel == "") return true;
            if (!dirs.TryGetValue(rel, out var v)) dirs[rel] = v = Directory.Exists(Abs(rel));
            return v;
        }

        public bool HasExt(string rel, string ext)
        {
            if (ext == "") return false;
            rel = Norm(rel);
            if (!exts.TryGetValue(rel, out var set))
            {
                set = new(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (Directory.Exists(Abs(rel)))
                        foreach (var f in Directory.EnumerateFiles(Abs(rel))) set.Add(Path.GetExtension(f));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                exts[rel] = set;
            }
            return set.Contains(ext);
        }

        public List<string> FindParents(string name)
        {
            var res = new List<string>();
            if (name is "." or ".." || name.IndexOfAny(['*', '?']) >= 0) return res;
            var stack = new Stack<(string Dir, int Depth)>();
            stack.Push((root, 0));
            while (stack.Count > 0 && res.Count < 5)
            {
                var (dir, depth) = stack.Pop();
                IEnumerable<string> subDirs;
                try { subDirs = Directory.EnumerateDirectories(dir).ToList(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

                foreach (var d in subDirs)
                {
                    var dirName = Path.GetFileName(d);
                    if (dirName.Equals(".modkit", StringComparison.OrdinalIgnoreCase)) continue;
                    if (dirName.Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        var rel = Path.GetRelativePath(root, dir).Replace('\\', '/');
                        if (rel == ".") rel = "";
                        if (!res.Contains(rel, StringComparer.OrdinalIgnoreCase))
                        {
                            res.Add(rel);
                            if (res.Count >= 5) break;
                        }
                    }
                    if (depth < 3) stack.Push((d, depth + 1));
                }
            }
            return res;
        }
    }
}
