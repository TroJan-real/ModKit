using System.Text;
using System.Text.Json;

namespace ModKit;

/// <summary>Argümansız açılınca çıkan basit numaralı menü.</summary>
public static class Menu
{
    sealed class Settings
    {
        public List<string> Recent { get; set; } = [];
        public bool ForceCopy { get; set; }
    }

    static readonly StringComparison Oic = StringComparison.OrdinalIgnoreCase;

    static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModKit", "settings.json");

    static Settings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    static void SaveSettings(Settings s)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static int Run(List<GameProfile> profiles)
    {
        try { Console.OutputEncoding = Encoding.UTF8; Console.InputEncoding = Encoding.UTF8; }
        catch (IOException) { }

        var settings = LoadSettings();
        Console.WriteLine("=== ModKit - basit oyun mod yöneticisi ===");

        while (true)
        {
            var game = PickGame(profiles, settings);
            if (game == null) return 0;
            if (GameLoop(game, settings)) return 0;   // true = çıkış, false = oyun değiştir
        }
    }

    // ---------- oyun seçimi ----------
    static DetectionResult? PickGame(List<GameProfile> profiles, Settings settings)
    {
        while (true)
        {
            var found = new List<(string Folder, DetectionResult Det)>();
            foreach (var f in settings.Recent.ToList())
            {
                var d = Directory.Exists(f) ? GameDetector.Detect(f, profiles) : null;
                if (d == null) { settings.Recent.Remove(f); continue; }
                found.Add((f, d));
            }

            Console.WriteLine();
            Console.WriteLine("Oyun seç:");
            for (int i = 0; i < found.Count; i++)
                Console.WriteLine($"  {i + 1}) {found[i].Det.Profile.Name}   ({found[i].Folder})");
            Console.WriteLine($"  {found.Count + 1}) Yeni oyun klasörü ekle");
            Console.WriteLine("  0) Çıkış");

            var c = Ask("Seçim");
            if (c == "0") return null;
            if (int.TryParse(c, out var n) && n >= 1 && n <= found.Count) return found[n - 1].Det;
            if (n == found.Count + 1)
            {
                var folder = CleanPath(Ask("Oyun klasörü (sürükleyip bırakabilirsin, boş = iptal)"));
                if (folder == "") continue;
                var det = Directory.Exists(folder) ? GameDetector.Detect(folder, profiles) : null;
                if (det == null)
                {
                    Console.WriteLine("Oyun tanınamadı. Klasör yanlış olabilir ya da bu oyunun profili henüz yok.");
                    continue;
                }
                settings.Recent.RemoveAll(x => x.Equals(folder, Oic));
                settings.Recent.Insert(0, folder);
                if (settings.Recent.Count > 8) settings.Recent.RemoveRange(8, settings.Recent.Count - 8);
                SaveSettings(settings);
                return det;
            }
            Console.WriteLine("Geçersiz seçim.");
        }
    }

    // ---------- ana menü ----------
    static bool GameLoop(DetectionResult game, Settings settings)
    {
        var store = new ModStore(game.GameRoot);
        if (game.Profile.Note != null) Console.WriteLine($"\nNot: {game.Profile.Note}");

        while (true)
        {
            Console.WriteLine();
            Console.WriteLine($"--- {game.Profile.Name} ---");
            var mods = store.List();
            if (mods.Count == 0) Console.WriteLine("(henüz mod yok)");
            for (int i = 0; i < mods.Count; i++)
                Console.WriteLine($" {i + 1,2}. [{(mods[i].Enabled ? "x" : " ")}] {mods[i].Name}");
            Console.WriteLine();
            Console.WriteLine("  1) Mod kur");
            Console.WriteLine("  2) Mod aç / kapat");
            Console.WriteLine("  3) Mod sırasını değiştir");
            Console.WriteLine("  4) Çakışmaları göster");
            Console.WriteLine("  5) Mod kaldır");
            Console.WriteLine("  6) Oyunu orijinal haline döndür (purge)");
            Console.WriteLine("  7) Modları oyuna yeniden yansıt");
            Console.WriteLine("  8) Oyun değiştir");
            Console.WriteLine($"  9) Dağıtım yöntemi: {(settings.ForceCopy ? "Kopya" : "Otomatik (hardlink, olmazsa kopya)")}");
            Console.WriteLine("  0) Çıkış");

            var c = Ask("Seçim");
            try
            {
                switch (c)
                {
                    case "1": Install(game, store, settings); break;
                    case "2":
                    {
                        var m = PickMod(store, "Hangi mod?");
                        if (m == null) break;
                        ConsoleUi.PrintDeploy(store.SetEnabled(m.Name, !m.Enabled, settings.ForceCopy));
                        Console.WriteLine($"{m.Name}: {(m.Enabled ? "kapatıldı" : "açıldı")}");
                        break;
                    }
                    case "3":
                    {
                        var m = PickMod(store, "Hangi mod?");
                        if (m == null) break;
                        var total = store.List().Count;
                        var s = Ask($"Yeni sıra (1-{total}, büyük sayı çakışmada kazanır)");
                        if (!int.TryParse(s, out var pos)) { Console.WriteLine("Sayı girmedin, iptal."); break; }
                        ConsoleUi.PrintDeploy(store.SetPriority(m.Name, pos, settings.ForceCopy));
                        break;
                    }
                    case "4":
                    {
                        var cs = store.Conflicts();
                        if (cs.Count == 0) Console.WriteLine("Çakışma yok.");
                        foreach (var (dest, ms) in cs)
                            Console.WriteLine($"{dest}: {string.Join(" < ", ms)}   (kazanan: {ms[^1]})");
                        break;
                    }
                    case "5":
                    {
                        var m = PickMod(store, "Hangi mod kaldırılsın?");
                        if (m == null || !Confirm($"'{m.Name}' kaldırılsın mı?")) break;
                        ConsoleUi.PrintDeploy(store.Remove(m.Name, settings.ForceCopy));
                        Console.WriteLine($"Kaldırıldı: {m.Name}");
                        break;
                    }
                    case "6":
                        if (!Confirm("Tüm mod dosyaları oyundan çekilecek, oyun orijinal haline dönecek. Modlar silinmez. Devam?")) break;
                        Console.WriteLine($"Purge: {store.Purge()} dosya çekildi, orijinaller geri yüklendi.");
                        break;
                    case "7":
                        ConsoleUi.PrintDeploy(store.Deploy(settings.ForceCopy));
                        break;
                    case "8": return false;
                    case "9":
                        settings.ForceCopy = !settings.ForceCopy;
                        SaveSettings(settings);
                        break;
                    case "0": return true;
                    default: Console.WriteLine("Geçersiz seçim."); break;
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException
                                          or UnauthorizedAccessException or InvalidDataException)
            {
                Console.WriteLine($"Hata: {ex.Message}");
            }
        }
    }

    static void Install(DetectionResult game, ModStore store, Settings settings)
    {
        var zip = CleanPath(Ask("Mod zip dosyasının yolu (sürükleyip bırakabilirsin, boş = iptal)"));
        if (zip == "") return;
        if (!File.Exists(zip)) { Console.WriteLine("Dosya bulunamadı."); return; }
        if (!zip.EndsWith(".zip", Oic))
        {
            Console.WriteLine("Şimdilik sadece .zip destekleniyor. (.rar/.7z ise önce zip'e çevir.)");
            return;
        }

        var plan = ModStore.Plan(game.GameRoot, game.Profile, zip);
        if (plan.Unsafe.Count > 0)
        {
            Console.WriteLine($"Güvensiz zip yolu engellendi: {plan.Unsafe[0]}");
            return;
        }
        ConsoleUi.PrintPlan(plan, showFiles: true);
        if (plan.Files.Count == 0) return;

        var question = plan.NeedsChoice
            ? "Otomatik karar verilemedi. Yine de kurulsun mu?"
            : "Bu şekilde kurulsun mu?";
        if (!Confirm(question)) return;

        var def = Path.GetFileNameWithoutExtension(zip);
        var name = Ask($"Mod adı (boş = {def})");
        if (name == "") name = def;

        store.Add(zip, name, plan);
        Console.WriteLine($"Eklendi: {name}");
        ConsoleUi.PrintDeploy(store.Deploy(settings.ForceCopy));
    }

    // ---------- yardımcılar ----------
    static ModEntry? PickMod(ModStore store, string prompt)
    {
        var mods = store.List();
        if (mods.Count == 0) { Console.WriteLine("Kurulu mod yok."); return null; }
        var s = Ask($"{prompt} (numara, boş = iptal)");
        if (int.TryParse(s, out var n) && n >= 1 && n <= mods.Count) return mods[n - 1];
        if (s != "") Console.WriteLine("Geçersiz numara.");
        return null;
    }

    static string Ask(string prompt)
    {
        Console.Write($"{prompt}: ");
        var line = Console.ReadLine();
        return line == null ? "0" : line.Trim();   // giriş kapanırsa çıkış gibi davran
    }

    static bool Confirm(string question)
    {
        var a = Ask($"{question} (e/h)").ToLowerInvariant();
        return a is "e" or "evet" or "y" or "yes";
    }

    /// <summary>Sürükle-bırak ile gelen tırnaklı yolları temizler.</summary>
    static string CleanPath(string s)
    {
        s = s.Trim();
        if (s.StartsWith("& ")) s = s[2..].Trim();   // PowerShell sürükle-bırak
        return s.Trim('"', '\'').Trim();
    }
}
