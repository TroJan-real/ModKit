using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ModKit.Core;

public record DetectionResult(GameProfile Profile, string GameRoot, bool Exact, string? Note, string? ExePath = null);

public static class GameDetector
{
    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    static readonly HashSet<string> SkipScanDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".modkit", "Steamworks Shared", "DirectX", "vcredist", "_CommonRedist", "__Installer", "Redist", "MonoBleedingEdge"
    };

    public static List<GameProfile> LoadProfiles(string dir)
    {
        var byName = new Dictionary<string, GameProfile>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(dir)) return [];

        var files = Directory.EnumerateFiles(dir, "*.json").OrderBy(x => x).ToList();
        var gamesDir = Path.Combine(dir, "games");   // oyun basina ayrintili profiller (modding blogu)
        if (Directory.Exists(gamesDir)) files.AddRange(Directory.EnumerateFiles(gamesDir, "*.json").OrderBy(x => x));

        // Load catalog array files first so individual user .json profiles can override them
        foreach (var f in files.Where(x => Path.GetFileName(x).StartsWith("catalog-", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var raw = File.ReadAllText(f).TrimStart();
                if (!raw.StartsWith('[')) continue;
                var items = JsonSerializer.Deserialize<List<GameProfile>>(raw, Json);
                if (items == null) continue;
                foreach (var p in items)
                {
                    if (string.IsNullOrWhiteSpace(p.Name)) continue;
                    p.SourceFile = f;
                    p.IsCatalog = true;
                    byName[p.Name] = p;
                }
            }
            catch (JsonException) { }
        }

        // Load single-profile .json files
        foreach (var f in files.Where(x => !Path.GetFileName(x).StartsWith("catalog-", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var raw = File.ReadAllText(f).TrimStart();
                if (raw.StartsWith('['))
                {
                    var items = JsonSerializer.Deserialize<List<GameProfile>>(raw, Json);
                    if (items == null) continue;
                    foreach (var p in items)
                    {
                        if (string.IsNullOrWhiteSpace(p.Name)) continue;
                        p.SourceFile = f;
                        p.IsCatalog = true;
                        byName[p.Name] = p;
                    }
                }
                else
                {
                    var p = JsonSerializer.Deserialize<GameProfile>(raw, Json);
                    if (p != null && !string.IsNullOrWhiteSpace(p.Name))
                    {
                        p.SourceFile = f;
                        p.IsCatalog = false;
                        byName[p.Name] = p;
                    }
                }
            }
            catch (JsonException) { }
        }

        return byName.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static DetectionResult? Detect(string folder, IEnumerable<GameProfile> profiles)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return null;
        var profileList = profiles as IReadOnlyList<GameProfile> ?? profiles.ToList();
        var exeIndex = BuildExeIndex(profileList);
        return DetectInFolderWithIndex(folder, exeIndex) ?? GuessEngine(folder);
    }

    static Dictionary<string, List<GameProfile>> BuildExeIndex(IEnumerable<GameProfile> profiles)
    {
        var map = new Dictionary<string, List<GameProfile>>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in profiles)
        {
            foreach (var exe in p.Exe)
            {
                if (string.IsNullOrWhiteSpace(exe)) continue;
                var fileName = Path.GetFileName(exe.Trim());
                if (!map.TryGetValue(fileName, out var list))
                {
                    list = new List<GameProfile>(1);
                    map[fileName] = list;
                }
                list.Add(p);
            }
        }
        return map;
    }

    static DetectionResult? DetectInFolderWithIndex(string folder, Dictionary<string, List<GameProfile>> exeIndex)
    {
        var matches = new List<(DetectionResult Result, int Score)>();

        foreach (var hit in EnumerateExeFilesDepth(folder, 3))
        {
            var exeName = Path.GetFileName(hit);
            if (!exeIndex.TryGetValue(exeName, out var candidates)) continue;

            foreach (var p in candidates)
            {
                var root = ResolveGameRoot(hit, folder, p);
                bool ok = p.Files.All(f =>
                    File.Exists(Path.Combine(root, f)) || Directory.Exists(Path.Combine(root, f)));
                if (!ok) continue;

                int score = (p.Files.Length * 10) + (p.IsCatalog ? 0 : 5);
                matches.Add((new DetectionResult(p, root, true, p.Note, hit), score));
            }
        }

        if (matches.Count == 0) return null;
        var top = matches.Where(m => m.Score == matches.Max(x => x.Score)).ToList();
        if (top.Select(m => m.Result.Profile.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            return top[0].Result;

        // Ayni exe'yi kullanan oyunlar (hl2.exe, GH.exe...): once Steam'in kendi kaydi, sonra klasor adi karar verir.
        var appId = SteamAppIdOf(folder);
        return top.OrderByDescending(m => appId != null && m.Result.Profile.SteamAppId == appId)
                  .ThenByDescending(m => NameScore(m.Result.Profile.Name, Path.GetFileName(Path.GetFullPath(folder).TrimEnd('\\', '/'))))
                  .First().Result;
    }

    /// <summary>Klasor steamapps/common/&lt;ad&gt; altindaysa, appmanifest_*.acf dosyasindan oyunun Steam ID'si.</summary>
    static string? SteamAppIdOf(string folder)
    {
        try
        {
            var dir = new DirectoryInfo(Path.GetFullPath(folder).TrimEnd('\\', '/'));
            var common = dir.Parent;
            if (common?.Name.Equals("common", StringComparison.OrdinalIgnoreCase) != true || common.Parent == null) return null;
            foreach (var acf in Directory.EnumerateFiles(common.Parent.FullName, "appmanifest_*.acf"))
            {
                var text = File.ReadAllText(acf);
                var dirMatch = Regex.Match(text, @"""installdir""\s+""([^""]+)""");
                if (!dirMatch.Success || !dirMatch.Groups[1].Value.Equals(dir.Name, StringComparison.OrdinalIgnoreCase)) continue;
                var id = Regex.Match(text, @"""appid""\s+""(\d+)""");
                return id.Success ? id.Groups[1].Value : null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>Oyun adi ile klasor adinin benzerligi (buyuk = daha benzer). "II" gibi Roma rakamlari sayiya cevrilir.</summary>
    static int NameScore(string name, string folder)
    {
        static string Key(string s) => string.Concat(Regex.Split(s.ToLowerInvariant(), @"[^\p{L}\p{N}]+")
            .Select(t => t switch { "ii" => "2", "iii" => "3", "iv" => "4", "v" => "5", _ => t }));
        string a = Key(name), b = Key(folder);
        if (a == b) return 1000;
        int prefix = 0;
        while (prefix < a.Length && prefix < b.Length && a[prefix] == b[prefix]) prefix++;
        return prefix * 2 - Math.Abs(a.Length - b.Length);
    }

    static string ResolveGameRoot(string exeHit, string scannedFolder, GameProfile profile)
    {
        var exeDir = Path.GetDirectoryName(exeHit)!;
        var offset = string.IsNullOrWhiteSpace(profile.RootOffset) ? "." : profile.RootOffset;
        var candidate = Path.GetFullPath(Path.Combine(exeDir, offset));

        // Handle Unreal Engine <GameRoot>/<Proj>/Binaries/Win64/*-Win64-Shipping.exe
        if (offset == "." &&
            (exeDir.EndsWith(Path.Combine("Binaries", "Win64"), StringComparison.OrdinalIgnoreCase) ||
             exeDir.EndsWith(Path.Combine("Binaries", "Win32"), StringComparison.OrdinalIgnoreCase)))
        {
            var threeUp = Path.GetFullPath(Path.Combine(exeDir, "..", "..", ".."));
            if (Directory.Exists(Path.Combine(threeUp, "Engine")))
                return threeUp;
            return Path.GetFullPath(scannedFolder);
        }

        return candidate;
    }

    static IEnumerable<string> EnumerateExeFilesDepth(string root, int maxDepth)
    {
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            var (dir, depth) = stack.Pop();
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir, "*.exe").ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

            foreach (var f in files)
                yield return f;

            if (depth < maxDepth)
            {
                IEnumerable<string> subDirs;
                try { subDirs = Directory.EnumerateDirectories(dir).ToList(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

                foreach (var sub in subDirs)
                {
                    var name = Path.GetFileName(sub);
                    if (!SkipScanDirs.Contains(name))
                        stack.Push((sub, depth + 1));
                }
            }
        }
    }

    public static List<DetectionResult> ScanInstalledGames(IEnumerable<GameProfile> profiles, IEnumerable<string> customScanPaths,
        IProgress<(double Fraction, string Status)>? progress = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long lastReport = -1000;
        void Report(double fraction, string status, bool force = false)
        {
            if (progress == null) return;
            if (!force && clock.ElapsedMilliseconds - lastReport < 40) return;
            lastReport = clock.ElapsedMilliseconds;
            progress.Report((Math.Clamp(fraction, 0, 1), status));
        }
        Report(0.02, L.T("Kütüphaneler aranıyor…"), force: true);

        var profileList = profiles as IReadOnlyList<GameProfile> ?? profiles.ToList();
        var exeIndex = BuildExeIndex(profileList);

        var bySteamId = new Dictionary<string, GameProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in profileList)
        {
            if (!string.IsNullOrWhiteSpace(p.SteamAppId))
                bySteamId.TryAdd(p.SteamAppId.Trim(), p);
        }

        var found = new List<DetectionResult>();
        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var (steamAppsDirs, libraryRoots) = DiscoverLibraries(customScanPaths);
        Report(0.08, L.T("Steam ve diğer kütüphaneler bulundu"), force: true);
        int steamDirIndex = 0;

        // 1) Instant Steam appmanifest_*.acf detection by SteamAppId
        foreach (var steamApps in steamAppsDirs)
        {
            Report(0.08 + 0.22 * steamDirIndex / Math.Max(1, steamAppsDirs.Count), L.T("Steam oyunları okunuyor…"), force: true);
            steamDirIndex++;
            if (!Directory.Exists(steamApps)) continue;
            IEnumerable<string> acfFiles;
            try { acfFiles = Directory.EnumerateFiles(steamApps, "appmanifest_*.acf").ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

            foreach (var acf in acfFiles)
            {
                try
                {
                    var text = File.ReadAllText(acf);
                    var idMatch = Regex.Match(text, @"""appid""\s+""(\d+)""");
                    var dirMatch = Regex.Match(text, @"""installdir""\s+""([^""]+)""");
                    if (!idMatch.Success || !dirMatch.Success) continue;

                    var appId = idMatch.Groups[1].Value;
                    if (!bySteamId.TryGetValue(appId, out var profile)) continue;

                    var gameDir = Path.GetFullPath(Path.Combine(steamApps, "common", dirMatch.Groups[1].Value));
                    if (!Directory.Exists(gameDir)) continue;

                    string? exePath = FindBestExeInFolder(gameDir, profile);
                    if (seenRoots.Add(gameDir))
                    {
                        seenProfiles.Add(profile.Name);
                        found.Add(new DetectionResult(profile, gameDir, true, profile.Note, exePath));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }

        // 2) Fast single-pass scan across Steam common, GOG, Epic, XboxGames, Games, custom folders
        var candidateFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in libraryRoots)
        {
            if (!Directory.Exists(root)) continue;
            candidateFolders.Add(root);
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(root))
                {
                    if (!SkipScanDirs.Contains(Path.GetFileName(sub)))
                        candidateFolders.Add(sub);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        int candidateIndex = 0;
        foreach (var dir in candidateFolders)
        {
            Report(0.30 + 0.68 * candidateIndex / Math.Max(1, candidateFolders.Count),
                L.F("Taranıyor: {0}", Path.GetFileName(dir.TrimEnd('\\', '/'))));
            candidateIndex++;
            var normalized = Path.GetFullPath(dir);
            if (seenRoots.Contains(normalized)) continue;

            var det = DetectInFolderWithIndex(normalized, exeIndex);
            if (det == null) continue;
            if (seenRoots.Add(det.GameRoot) && seenProfiles.Add(det.Profile.Name))
                found.Add(det);
        }

        Report(1.0, L.T("Tarama bitti"), force: true);
        return found.OrderBy(f => f.Profile.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static string? FindBestExeInFolder(string gameDir, GameProfile profile)
    {
        var exes = EnumerateExeFilesDepth(gameDir, 3).ToList();
        foreach (var wanted in profile.Exe)
        {
            var hit = exes.FirstOrDefault(x => Path.GetFileName(x).Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
        }
        return exes.FirstOrDefault(x => !Path.GetFileName(x).Contains("Crash", StringComparison.OrdinalIgnoreCase)
                                     && !Path.GetFileName(x).Contains("Unins", StringComparison.OrdinalIgnoreCase));
    }

    static (HashSet<string> SteamAppsDirs, HashSet<string> LibraryRoots) DiscoverLibraries(IEnumerable<string> customScanPaths)
    {
        var steamAppsDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in customScanPaths)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                roots.Add(Path.GetFullPath(p));
        }

        if (OperatingSystem.IsWindows())
        {
            var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string s1 && !string.IsNullOrWhiteSpace(s1))
                    steamRoots.Add(s1);
                if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) is string s2 && !string.IsNullOrWhiteSpace(s2))
                    steamRoots.Add(s2);
            }
            catch { }

            foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
            {
                var r = drive.RootDirectory.FullName;
                foreach (var sr in new[]
                {
                    Path.Combine(r, "Program Files (x86)", "Steam"),
                    Path.Combine(r, "Program Files", "Steam"),
                    Path.Combine(r, "SteamLibrary"),
                    Path.Combine(r, "Steam")
                })
                {
                    if (Directory.Exists(sr)) steamRoots.Add(sr);
                }

                foreach (var sub in new[]
                {
                    "GOG Games",
                    Path.Combine("Program Files (x86)", "GOG Galaxy", "Games"),
                    Path.Combine("Program Files", "Epic Games"),
                    "Epic Games",
                    "Games",
                    "Oyunlar",
                    "XboxGames"
                })
                {
                    var full = Path.Combine(r, sub);
                    if (Directory.Exists(full)) roots.Add(full);
                }
            }

            foreach (var sr in steamRoots)
            {
                var sa = Path.Combine(sr, "steamapps");
                if (Directory.Exists(sa))
                {
                    steamAppsDirs.Add(Path.GetFullPath(sa));
                    var common = Path.Combine(sa, "common");
                    if (Directory.Exists(common)) roots.Add(Path.GetFullPath(common));

                    var vdf = Path.Combine(sa, "libraryfolders.vdf");
                    if (File.Exists(vdf))
                    {
                        try
                        {
                            var text = File.ReadAllText(vdf);
                            foreach (Match m in Regex.Matches(text, @"""path""\s+""([^""]+)"""))
                            {
                                var lib = m.Groups[1].Value.Replace(@"\\", @"\");
                                var libSa = Path.Combine(lib, "steamapps");
                                if (Directory.Exists(libSa)) steamAppsDirs.Add(Path.GetFullPath(libSa));
                                var libCommon = Path.Combine(libSa, "common");
                                if (Directory.Exists(libCommon)) roots.Add(Path.GetFullPath(libCommon));
                            }
                        }
                        catch { }
                    }
                }
            }
        }

        return (steamAppsDirs, roots);
    }

    static DetectionResult? GuessEngine(string folder)
    {
        try
        {
            var unityData = Directory.EnumerateDirectories(folder, "*_Data").FirstOrDefault();
            if (unityData != null && (File.Exists(Path.Combine(unityData, "globalgamemanagers")) ||
                                      File.Exists(Path.Combine(folder, "UnityPlayer.dll"))))
            {
                var p = new GameProfile { Name = L.T("Bilinmeyen Unity oyunu"), ModFolder = "BepInEx/plugins" };
                return new(p, folder, false,
                    L.T("Unity oyunu gibi görünüyor. Modların çoğu BepInEx ister; önce BepInEx'i oyun klasörüne kur."));
            }

            if (Directory.Exists(Path.Combine(folder, "Engine")) && !Directory.Exists(Path.Combine(folder, "Content"))
                && Directory.EnumerateDirectories(folder).Any(d => Directory.Exists(Path.Combine(d, "Binaries"))))
            {
                var p = new GameProfile { Name = L.T("Bilinmeyen Unreal oyunu"), ModFolder = "" };
                return new(p, folder, false,
                    L.T("Unreal oyunu gibi görünüyor. Pak modları genelde <Oyun>/Content/Paks/~mods içine gider; profil yazman lazım."));
            }

            // Hicbir sey tanimlanamadiysa: klasorde bir exe varsa genel (bilinmeyen) oyun olarak ekle.
            var anyExe = EnumerateExeFilesDepth(folder, 2)
                .FirstOrDefault(x => !Path.GetFileName(x).Contains("unins", StringComparison.OrdinalIgnoreCase)
                                  && !Path.GetFileName(x).Contains("crash", StringComparison.OrdinalIgnoreCase)
                                  && !Path.GetFileName(x).Contains("redist", StringComparison.OrdinalIgnoreCase));
            if (anyExe != null)
            {
                var name = new DirectoryInfo(folder).Name;
                var p = new GameProfile { Name = name, ModFolder = "" };
                return new(p, folder, false,
                    L.T("Bu oyun için hazır profil yok; modlar zip içindeki yapıya göre oyun klasörüne kurulur. Kurulum planını kontrol et."),
                    anyExe);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        return null;
    }
}
