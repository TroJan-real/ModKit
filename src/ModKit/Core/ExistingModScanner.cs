using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ModKit.Core;

public class DetectedExternalMod
{
    public string Name { get; set; } = "";
    public string LocationLabel { get; set; } = "";
    public List<string> RelativeFiles { get; set; } = [];
    public long TotalBytes { get; set; }

    /// <summary>Modu kuran arac ("Vortex" gibi). Bos ise kaynak bilinmiyor (elle kurulmus).</summary>
    public string Source { get; set; } = "";
    /// <summary>Baska bir mod yoneticisi (Vortex) yonetiyorsa true: ModKit bunlari tasimaz/silmez.</summary>
    public bool IsManagedElsewhere { get; set; }

    public string SourceLabel => string.IsNullOrEmpty(Source) ? L.T("Elle kurulmuş") : Source;
    public System.Windows.Visibility OwnActionsVisibility =>
        IsManagedElsewhere ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    public System.Windows.Visibility ManagedNoteVisibility =>
        IsManagedElsewhere ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    public string FileCountLabel => L.F("{0} dosya", RelativeFiles.Count);
    public string SizeLabel => TotalBytes >= 1024 * 1024
        ? $"{TotalBytes / (1024.0 * 1024.0):0.0} MB"
        : $"{Math.Max(1, TotalBytes / 1024)} KB";
}

public static class ExistingModScanner
{
    static readonly HashSet<string> VanillaExactFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm",
        "Fallout4.esm", "DLCRobot.esm", "DLCworkshop01.esm", "DLCCoast.esm", "DLCworkshop02.esm",
        "DLCworkshop03.esm", "DLCNukaWorld.esm",
        "FalloutNV.esm", "DeadMoney.esm", "HonestHearts.esm", "OldWorldBlues.esm", "LonesomeRoad.esm", "GunRunnersArsenal.esm",
        "Fallout3.esm", "Anchorage.esm", "ThePitt.esm", "BrokenSteel.esm", "PointLookout.esm", "Zeta.esm",
        "Oblivion.esm", "Morrowind.esm", "Tribunal.esm", "Bloodmoon.esm",
        "Starfield.esm", "Constellation.esm", "OldMars.esm", "ShatteredSpace.esm",
        "desktop.ini", "Thumbs.db", ".DS_Store"
    };

    static readonly HashSet<string> IgnoredFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".modkit", "Native", "SandBox", "SandBoxCore", "StoryMode", "CustomBattle",
        "BirthAndDeath", "Multiplayer", "Shaders", "Textures", "Meshes", "Sound", "Music",
        "Video", "Strings", "Scripts", "Interface", "Platform", "DLC", "Engine"
    };

    static readonly HashSet<string> ModFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".esp", ".esm", ".esl", ".bsa", ".ba2", ".dll", ".asi", ".pak", ".utoc", ".ucas",
        ".archive", ".lua", ".json", ".xml", ".mod", ".vdf", ".jar", ".zip"
    };

    static readonly HashSet<string> UnrealPakParts = new(StringComparer.OrdinalIgnoreCase) { ".pak", ".utoc", ".ucas", ".sig" };

    static readonly Regex VanillaChunk = new(@"^(pakchunk|Skyrim - |Fallout4 - |Starfield - |Oblivion - |ccBGSSSE|ccQDRSSE|basegame_)", RegexOptions.IgnoreCase);

    public static List<DetectedExternalMod> Scan(string gameRoot, GameProfile profile, GameState state,
        IProgress<(double Fraction, string Status)>? progress = null)
    {
        var results = new List<DetectedExternalMod>();
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot)) return results;

        var managedSet = new HashSet<string>(state.Deployed.Keys.Select(Norm), StringComparer.OrdinalIgnoreCase);

        // Vortex ile kurulan modlar: manifestten okunur, listenin basina eklenir, genel taramadan cikarilir.
        progress?.Report((0.05, L.T("Vortex kayıtları okunuyor…")));
        var vortex = VortexScanner.Scan(gameRoot);
        results.AddRange(vortex.Mods);
        managedSet.UnionWith(vortex.OwnedFiles);
        var profileProtected = new HashSet<string>(profile.Files.Select(Norm), StringComparer.OrdinalIgnoreCase);

        var scanRelFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(profile.ModFolder))
            scanRelFolders.Add(LayoutAnalyzer.ResolveRel(gameRoot, profile.ModFolder));
        foreach (var r in profile.Rules)
        {
            if (!string.IsNullOrWhiteSpace(r.Target))
                scanRelFolders.Add(LayoutAnalyzer.ResolveRel(gameRoot, r.Target));
        }

        // Also check standard mod-loader folders if present in game root
        foreach (var extra in new[]
        {
            "BepInEx/plugins", "BepInEx/patchers", "Mods", "mods", "Content/Paks/~mods", "reframework/autorun",
            // Cyberpunk 2077: arsivler, CET/ASI eklentileri, RED4ext, redscript, tweakXL, girdi ayarlari
            "archive/pc/mod", "bin/x64/plugins", "red4ext/plugins", "r6/scripts", "r6/tweaks", "r6/inputs"
        })
        {
            var rel = LayoutAnalyzer.ResolveRel(gameRoot, extra);
            if (Directory.Exists(Path.Combine(gameRoot, rel)))
                scanRelFolders.Add(rel);
        }

        // Do not scan empty root "" directly to avoid flagging base game executables
        scanRelFolders.Remove("");

        var seenRelFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var relDirs = scanRelFolders.OrderBy(x => x.Length).ToList();
        for (int di = 0; di < relDirs.Count; di++)
        {
            var relDir = relDirs[di];
            var absDir = Path.Combine(gameRoot, relDir);
            if (!Directory.Exists(absDir)) continue;

            // 1) Subfolders inside dedicated mod folders (each subfolder = 1 mod)
            bool isGenericDataDir = relDir.Equals("Data", StringComparison.OrdinalIgnoreCase) ||
                                    relDir.Equals("Data Files", StringComparison.OrdinalIgnoreCase);

            List<string> subDirs;
            try { subDirs = Directory.EnumerateDirectories(absDir).ToList().ToList(); }
            catch { continue; }

            for (int si = 0; si < subDirs.Count; si++)
            {
                var sub = subDirs[si];
                var subName = Path.GetFileName(sub);
                progress?.Report((0.1 + 0.9 * (di + (double)si / subDirs.Count) / relDirs.Count, L.F("Taranıyor: {0}/{1}", relDir, subName)));
                if (IgnoredFolderNames.Contains(subName) || subName.StartsWith('.')) continue;

                // In Bethesda Data/ folder, don't treat standard asset dirs as standalone mods unless they are SKSE/F4SE plugins
                if (isGenericDataDir && !subName.Equals("SKSE", StringComparison.OrdinalIgnoreCase)
                    && !subName.Equals("F4SE", StringComparison.OrdinalIgnoreCase))
                    continue;

                var modFiles = new List<(string Rel, long Size)>();
                foreach (var file in SafeEnumerateFiles(sub))
                {
                    var rel = Norm(Path.GetRelativePath(gameRoot, file));
                    if (managedSet.Contains(rel) || profileProtected.Contains(rel) || !seenRelFiles.Add(rel)) continue;
                    if (IsVanillaOrSystemFile(Path.GetFileName(file))) continue;
                    modFiles.Add((rel, SafeFileLength(file)));
                }

                if (modFiles.Count > 0)
                {
                    results.Add(new DetectedExternalMod
                    {
                        Name = SanitizeName(subName),
                        LocationLabel = $"{relDir}/{subName}",
                        RelativeFiles = modFiles.Select(x => x.Rel).ToList(),
                        TotalBytes = modFiles.Sum(x => x.Size)
                    });
                }
            }

            // 2) Loose mod files directly inside the mod folder
            IEnumerable<string> topFiles;
            try { topFiles = Directory.EnumerateFiles(absDir).ToList(); }
            catch { continue; }

            foreach (var file in topFiles)
            {
                var fileName = Path.GetFileName(file);
                var rel = Norm(Path.GetRelativePath(gameRoot, file));
                if (managedSet.Contains(rel) || profileProtected.Contains(rel)) continue;
                if (IsVanillaOrSystemFile(fileName)) continue;

                var ext = Path.GetExtension(fileName);
                if (isGenericDataDir && !ModFileExtensions.Contains(ext)) continue;
                if (!seenRelFiles.Add(rel)) continue;

                // Unreal: ayni adli .pak/.utoc/.ucas/.sig dosyalari tek moddur
                var stem = Path.GetFileNameWithoutExtension(fileName);
                var group = UnrealPakParts.Contains(ext)
                    ? results.FirstOrDefault(m => m.RelativeFiles.Count > 0 && UnrealPakParts.Contains(Path.GetExtension(m.RelativeFiles[0]))
                        && Path.GetDirectoryName(m.RelativeFiles[0]) == Path.GetDirectoryName(rel)
                        && Path.GetFileNameWithoutExtension(m.RelativeFiles[0]).Equals(stem, StringComparison.OrdinalIgnoreCase))
                    : null;
                if (group != null) { group.RelativeFiles.Add(rel); group.TotalBytes += SafeFileLength(file); continue; }

                results.Add(new DetectedExternalMod
                {
                    Name = SanitizeName(stem),
                    LocationLabel = rel,
                    RelativeFiles = [rel],
                    TotalBytes = SafeFileLength(file)
                });
            }
        }

        return results
            .OrderByDescending(m => m.IsManagedElsewhere)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    static bool IsVanillaOrSystemFile(string fileName) =>
        VanillaExactFiles.Contains(fileName) || VanillaChunk.IsMatch(fileName) ||
        fileName.StartsWith("vortex.deployment", StringComparison.OrdinalIgnoreCase) ||
        fileName.StartsWith("__vortex", StringComparison.OrdinalIgnoreCase);

    static IEnumerable<string> SafeEnumerateFiles(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir).ToList(); }
            catch { continue; }
            foreach (var f in files) yield return f;

            IEnumerable<string> subs;
            try { subs = Directory.EnumerateDirectories(dir).ToList(); }
            catch { continue; }
            foreach (var s in subs) stack.Push(s);
        }
    }

    static long SafeFileLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }

    static string SanitizeName(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Trim().Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "HariciMod" : cleaned.TrimStart('.');
    }

    static string Norm(string p) => p.Replace('\\', '/').Trim('/');
}
