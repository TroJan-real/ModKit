using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ModKit.Core;

/// <summary>
/// Vortex ile kurulmus modlari bulur. Vortex, her dagitimdan sonra oyunun mod hedef klasorune
/// "vortex.deployment.json" yazar; icinde her dosyanin hangi moddan geldigi yazar.
/// Bu manifestleri okuyarak mod adlarini ve dosyalarini cikaririz. Hicbir sey degistirilmez (salt okunur).
/// </summary>
public static class VortexScanner
{
    public class Result
    {
        public List<DetectedExternalMod> Mods { get; } = [];
        public HashSet<string> OwnedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool ManifestFound { get; set; }
    }

    public static bool VortexInstalled =>
        Directory.Exists(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vortex"));

    public static Result Scan(string gameRoot)
    {
        var result = new Result();
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot)) return result;

        var byMod = new Dictionary<string, (List<string> Files, long Bytes)>(StringComparer.OrdinalIgnoreCase);

        foreach (var manifest in FindManifests(gameRoot))
        {
            try
            {
                var manifestDir = Path.GetDirectoryName(manifest)!;
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                if (doc.RootElement.ValueKind != JsonValueKind.Object) continue;
                if (!TryGetProp(doc.RootElement, "files", out var files) || files.ValueKind != JsonValueKind.Array) continue;

                result.ManifestFound = true;
                foreach (var f in files.EnumerateArray())
                {
                    if (f.ValueKind != JsonValueKind.Object) continue;
                    var relPath = GetString(f, "relPath");
                    var source = GetString(f, "source");
                    if (string.IsNullOrWhiteSpace(relPath) || string.IsNullOrWhiteSpace(source)) continue;

                    var abs = Path.GetFullPath(Path.Combine(manifestDir, relPath.Replace('/', Path.DirectorySeparatorChar)));
                    if (!abs.StartsWith(Path.GetFullPath(gameRoot), StringComparison.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(abs)) continue; // dagitim yapilmamis / dosya silinmis

                    var rel = Norm(Path.GetRelativePath(gameRoot, abs));
                    if (!result.OwnedFiles.Add(rel)) continue;

                    if (!byMod.TryGetValue(source, out var entry))
                        entry = (new List<string>(), 0L);
                    entry.Files.Add(rel);
                    byMod[source] = (entry.Files, entry.Bytes + SafeLength(abs));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                // bozuk / kilitli manifest: sessizce atla
            }
        }

        foreach (var kv in byMod.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            result.Mods.Add(new DetectedExternalMod
            {
                Name = kv.Key,
                Source = "Vortex",
                IsManagedElsewhere = true,
                LocationLabel = CommonFolder(kv.Value.Files),
                RelativeFiles = kv.Value.Files,
                TotalBytes = kv.Value.Bytes
            });
        }

        return result;
    }

    static IEnumerable<string> FindManifests(string gameRoot)
    {
        // Oyun kokunden en fazla 3 seviye asagi bak (klasor sayisi sinirli, dosya taramasi yok).
        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((gameRoot, 0));
        int visited = 0;
        while (queue.Count > 0 && visited < 400)
        {
            var (dir, depth) = queue.Dequeue();
            visited++;

            IEnumerable<string> found;
            try { found = Directory.EnumerateFiles(dir, "vortex.deployment*.json").ToList(); }
            catch { continue; }
            foreach (var f in found) yield return f;

            if (depth >= 3) continue;
            IEnumerable<string> subs;
            try { subs = Directory.EnumerateDirectories(dir).ToList(); }
            catch { continue; }
            foreach (var s in subs)
            {
                var name = Path.GetFileName(s);
                if (name.StartsWith('.')) continue;
                queue.Enqueue((s, depth + 1));
            }
        }
    }

    static bool TryGetProp(JsonElement el, string name, out JsonElement value)
    {
        foreach (var p in el.EnumerateObject())
        {
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = p.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    static string GetString(JsonElement el, string name) =>
        TryGetProp(el, name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    static string CommonFolder(List<string> files)
    {
        if (files.Count == 0) return "";
        var first = files[0].Split('/');
        int common = first.Length - 1; // dosya adini sayma
        foreach (var f in files.Skip(1))
        {
            var parts = f.Split('/');
            int i = 0;
            while (i < common && i < parts.Length - 1 && parts[i].Equals(first[i], StringComparison.OrdinalIgnoreCase)) i++;
            common = i;
            if (common == 0) break;
        }
        return common == 0 ? L.T("(oyun kökü)") : string.Join('/', first.Take(common));
    }

    static long SafeLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }

    static string Norm(string p) => p.Replace('\\', '/').Trim('/');
}
