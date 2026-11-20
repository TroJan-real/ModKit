using System.Text.Json;

namespace ModKit;

public record DetectionResult(GameProfile Profile, string GameRoot, bool Exact, string? Note);

public static class GameDetector
{
    static readonly EnumerationOptions Deep = new()
    {
        RecurseSubdirectories = true,
        MaxRecursionDepth = 3,
        IgnoreInaccessible = true,
        MatchCasing = MatchCasing.CaseInsensitive
    };

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static List<GameProfile> LoadProfiles(string dir)
    {
        var list = new List<GameProfile>();
        if (!Directory.Exists(dir)) return list;
        foreach (var f in Directory.EnumerateFiles(dir, "*.json"))
        {
            try
            {
                var p = JsonSerializer.Deserialize<GameProfile>(File.ReadAllText(f), Json);
                if (p != null && p.Name != "") list.Add(p);
            }
            catch (JsonException) { Console.WriteLine($"[uyarı] Bozuk profil atlandı: {Path.GetFileName(f)}"); }
        }
        return list;
    }

    public static DetectionResult? Detect(string folder, IEnumerable<GameProfile> profiles)
    {
        if (!Directory.Exists(folder)) return null;

        foreach (var p in profiles)
            foreach (var exe in p.Exe)
                foreach (var hit in Directory.EnumerateFiles(folder, exe, Deep))
                {
                    var exeDir = Path.GetDirectoryName(hit)!;
                    var root = Path.GetFullPath(Path.Combine(exeDir, p.RootOffset));
                    bool ok = p.Files.All(f =>
                        File.Exists(Path.Combine(root, f)) || Directory.Exists(Path.Combine(root, f)));
                    if (ok) return new(p, root, true, p.Note);
                }

        return GuessEngine(folder);
    }

    // Profili olmayan oyunlar için motor tahmini
    static DetectionResult? GuessEngine(string folder)
    {
        var unityData = Directory.EnumerateDirectories(folder, "*_Data").FirstOrDefault();
        if (unityData != null && (File.Exists(Path.Combine(unityData, "globalgamemanagers")) ||
                                  File.Exists(Path.Combine(folder, "UnityPlayer.dll"))))
        {
            var p = new GameProfile { Name = "Bilinmeyen Unity oyunu", ModFolder = "BepInEx/plugins" };
            return new(p, folder, false,
                "Unity oyunu gibi görünüyor. Modların çoğu BepInEx ister; önce BepInEx'i oyun klasörüne kur.");
        }

        if (Directory.Exists(Path.Combine(folder, "Engine")) && Directory.Exists(Path.Combine(folder, "Content")) == false
            && Directory.EnumerateDirectories(folder).Any(d => Directory.Exists(Path.Combine(d, "Binaries"))))
        {
            var p = new GameProfile { Name = "Bilinmeyen Unreal oyunu", ModFolder = "" };
            return new(p, folder, false,
                "Unreal oyunu gibi görünüyor. Pak modları genelde <Oyun>/Content/Paks/~mods içine gider; profil yazman lazım.");
        }

        return null;
    }
}
