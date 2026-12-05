using System.Text.RegularExpressions;

namespace ModKit;

public record PlannedFile(string Entry, string Dest);

/// <summary>Bir modun nereye, nasıl kurulacağının planı.</summary>
public class InstallPlan
{
    public int Strip { get; set; }                 // atlanan wrapper klasör sayısı
    public string Base { get; set; } = "";         // oyun köküne göre hedef klasör
    public double Confidence { get; set; }         // 0..1
    public bool NeedsChoice { get; set; }          // otomatik karar verilemedi
    public List<PlannedFile> Files { get; } = [];
    public List<string> Skipped { get; } = [];
    public List<string> Unsafe { get; } = [];
    public List<string> Notes { get; } = [];
}

/// <summary>
/// Zip içindeki dosya yapısına ve oyunun gerçek klasör ağacına bakıp en mantıklı kurulum yerini seçer.
/// Fikir: her aday (kaç wrapper klasör atlanacak, hangi hedef klasöre açılacak) için, modun klasör
/// adları oyunda gerçekten var mı diye puanla; en yüksek puanlı adayı seç.
/// </summary>
public static class LayoutAnalyzer
{
    const double MaxPerFile = 5;
    static readonly StringComparison Oic = StringComparison.OrdinalIgnoreCase;

    static readonly HashSet<string> DocExt = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".url", ".pdf", ".rtf", ".jpg", ".jpeg", ".png", ".gif", ".html" };

    static readonly Regex OptionName = new(
        @"option|variant|alternat|optional|choose|choice|opsiyon|se[cç]enek|version|addon|patch",
        RegexOptions.IgnoreCase);

    static readonly EnumerationOptions Deep = new()
    {
        RecurseSubdirectories = true, MaxRecursionDepth = 3,
        IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive
    };

    public static InstallPlan Analyze(string root, GameProfile profile, IEnumerable<string> entryNames)
    {
        var plan = new InstallPlan();
        var game = new GameView(root);

        // 1) Ham dosya listesi: çöp ve güvensiz yolları ayıkla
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
            plan.Notes.Add("Zip'te kurulabilir dosya yok.");
            plan.NeedsChoice = true;
            return plan;
        }

        if (files.Any(f => f.Entry.EndsWith("fomod/ModuleConfig.xml", Oic)))
        {
            plan.NeedsChoice = true;
            plan.Notes.Add("FOMOD (seçenekli kurulum) var; seçenekleri otomatik seçemem.");
        }

        // 2) En üstteki readme/ekran görüntüsü gibi dosyaları at
        if (files.Any(f => !(f.Segs.Length == 1 && IsDoc(f.Segs[0]))))
            files.RemoveAll(f =>
            {
                if (f.Segs.Length == 1 && IsDoc(f.Segs[0])) { plan.Skipped.Add(f.Entry); return true; }
                return false;
            });

        // 3) Wrapper klasörler: hepsi aynı klasörün içindeyse atlama adayı
        int maxStrip = 0;
        while (maxStrip < 3 && files.All(f => f.Segs.Length > maxStrip + 1)
               && files.Select(f => f.Segs[maxStrip]).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            maxStrip++;

        // 4) Hedef klasör adayları: kök, profildeki mod klasörü, oyunda bulunan klasörlerin ebeveynleri
        var mf = Norm(profile.ModFolder);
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

        // 5) Her adayı puanla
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
                    score += ScoreFile(game, profile, segs, b);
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

        // 6) Seçilen adaya göre dosya planı
        foreach (var f in files)
        {
            var segs = f.Segs.Skip(best.Strip).ToArray();
            if (segs.Length == 1)
            {
                var rule = FindRule(profile, segs[0]);
                if (rule != null) { plan.Files.Add(new(f.Entry, Join(Norm(rule.Target), segs[0]))); continue; }
                if (IsDoc(segs[0])) { plan.Skipped.Add(f.Entry); continue; }
            }
            plan.Files.Add(new(f.Entry, Join(best.Base, string.Join('/', segs))));
        }

        if (plan.Files.Count == 0)
        {
            plan.NeedsChoice = true;
            plan.Notes.Add("Kurulacak dosya kalmadı (sadece doküman?).");
            return plan;
        }

        // 7) Notlar ve belirsizlik kontrolü
        if (best.Strip > 0)
            plan.Notes.Add($"Wrapper klasör atlandı: {string.Join('/', files[0].Segs.Take(best.Strip))}");
        plan.Notes.Add($"Hedef klasör: {(best.Base == "" ? "(oyun kökü)" : best.Base)}");

        var tops = files.Select(f => f.Segs.Skip(best.Strip).ToArray())
                        .Where(sg => sg.Length > 1).Select(sg => sg[0])
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool anyKnown = tops.Any(t => game.DirExists(Join(best.Base, t)));
        if (!anyKnown && tops.Count >= 2 && tops.Any(t => OptionName.IsMatch(t)))
        {
            plan.NeedsChoice = true;
            plan.Notes.Add($"Seçenek klasörleri gibi görünüyor, hepsini kurmak karışıklık yaratır: {string.Join(", ", tops.Take(6))}");
        }
        else if (plan.Confidence < 0.15)
            plan.Notes.Add("Güven düşük: oyunda eşleşen klasör bulunamadı, profildeki mod klasörü varsayıldı.");

        if (files.Any(f => f.Segs.Length <= 2 &&
                           (f.Entry.EndsWith(".exe", Oic) || f.Entry.EndsWith(".msi", Oic))))
            plan.Notes.Add("Zip içinde .exe/.msi var; bu mod değil, bir installer olabilir. Kontrol et.");

        return plan;
    }

    static double ScoreFile(GameView game, GameProfile p, string[] segs, string baseRel)
    {
        if (segs.Length == 1)
        {
            if (FindRule(p, segs[0]) != null) return 3;           // uzantı kuralı: yer belli
            return game.HasExt(baseRel, Path.GetExtension(segs[0])) ? 0.25 : 0;
        }
        var d1 = Join(baseRel, segs[0]);
        if (game.DirExists(d1))
        {
            double s = 3;                                           // üst klasör oyunda var
            if (segs.Length > 2 && game.DirExists(Join(d1, segs[1]))) s += 2;
            return s;
        }
        return game.DirExists(baseRel) ? 0.5 : 0;                   // en azından hedef klasör var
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

    static string Norm(string s) => s.Replace('\\', '/').Trim('/');
    static string Join(string a, string b) => a == "" ? b : a.TrimEnd('/') + "/" + b;

    /// <summary>Oyun klasörünü (tembel ve önbellekli) sorgular.</summary>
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

        /// <summary>Oyunda bu adda klasör varsa, o klasörün ebeveynlerini (köke göreli) döndürür.</summary>
        public List<string> FindParents(string name)
        {
            var res = new List<string>();
            if (name is "." or ".." || name.IndexOfAny(['*', '?']) >= 0) return res;
            try
            {
                foreach (var d in Directory.EnumerateDirectories(root, name, Deep))
                {
                    var rel = Path.GetRelativePath(root, Path.GetDirectoryName(d)!).Replace('\\', '/');
                    if (rel == ".") rel = "";
                    if (rel.Contains(".modkit", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!res.Contains(rel, StringComparer.OrdinalIgnoreCase)) res.Add(rel);
                    if (res.Count >= 5) break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            return res;
        }
    }
}
