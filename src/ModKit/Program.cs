using ModKit;

var profilesDir = Path.Combine(AppContext.BaseDirectory, "profiles");
var profiles = GameDetector.LoadProfiles(profilesDir);

if (args.Length == 0) return Menu.Run(profiles);   // argümansız: menü

var force = args.Contains("--force");
var copy = args.Contains("--copy");
var noDeploy = args.Contains("--no-deploy");
var pos = args.Where(a => !a.StartsWith("--")).ToArray();
if (pos.Length == 0) { Help(); return 1; }

try
{
    switch (pos[0].ToLowerInvariant())
    {
        case "detect" when pos.Length >= 2:
        {
            var r = RequireGame(pos[1]);
            Console.WriteLine($"Oyun   : {r.Profile.Name}{(r.Exact ? "" : " (tahmin)")}");
            Console.WriteLine($"Kök    : {r.GameRoot}");
            Console.WriteLine($"Mod yeri: {(r.Profile.ModFolder == "" ? "(oyun kökü)" : r.Profile.ModFolder)}");
            if (r.Note != null) Console.WriteLine($"Not    : {r.Note}");
            return 0;
        }
        case "plan" when pos.Length >= 3:
        {
            var r = RequireGame(pos[1]);
            if (!File.Exists(pos[2])) { Console.WriteLine("Zip bulunamadı."); return 1; }
            ConsoleUi.PrintPlan(ModStore.Plan(r.GameRoot, r.Profile, pos[2]), showFiles: true);
            return 0;
        }
        case "install" when pos.Length >= 3:
        {
            var r = RequireGame(pos[1]);
            var zip = pos[2];
            if (!File.Exists(zip)) { Console.WriteLine("Zip bulunamadı."); return 1; }
            var name = pos.Length >= 4 ? pos[3] : Path.GetFileNameWithoutExtension(zip);

            var plan = ModStore.Plan(r.GameRoot, r.Profile, zip);
            if (plan.Unsafe.Count > 0)
                throw new InvalidOperationException($"Güvensiz zip yolu engellendi: {plan.Unsafe[0]}");
            ConsoleUi.PrintPlan(plan, showFiles: false);
            if (plan.NeedsChoice && !force)
            {
                Console.WriteLine("Otomatik karar verilemedi. Yine de kurmak istersen --force ekle.");
                return 2;
            }

            var store = new ModStore(r.GameRoot);
            store.Add(zip, name, plan);
            Console.WriteLine($"Eklendi: {name} ({plan.Files.Count} dosya, staging'e açıldı)");
            if (!noDeploy) ConsoleUi.PrintDeploy(store.Deploy(copy));
            else Console.WriteLine("Dağıtım yapılmadı (--no-deploy). `modkit deploy` ile oyuna yansıt.");
            return 0;
        }
        case "uninstall" when pos.Length >= 3:
            ConsoleUi.PrintDeploy(new ModStore(RequireGame(pos[1]).GameRoot).Remove(pos[2], copy));
            Console.WriteLine($"Kaldırıldı: {pos[2]}");
            return 0;
        case "enable" or "disable" when pos.Length >= 3:
        {
            bool on = pos[0].Equals("enable", StringComparison.OrdinalIgnoreCase);
            ConsoleUi.PrintDeploy(new ModStore(RequireGame(pos[1]).GameRoot).SetEnabled(pos[2], on, copy));
            Console.WriteLine($"{pos[2]}: {(on ? "etkin" : "devre dışı")}");
            return 0;
        }
        case "priority" when pos.Length >= 4 && int.TryParse(pos[3], out var p):
            ConsoleUi.PrintDeploy(new ModStore(RequireGame(pos[1]).GameRoot).SetPriority(pos[2], p, copy));
            Console.WriteLine($"{pos[2]}: sıra {p}");
            return 0;
        case "deploy" when pos.Length >= 2:
            ConsoleUi.PrintDeploy(new ModStore(RequireGame(pos[1]).GameRoot).Deploy(copy));
            return 0;
        case "purge" when pos.Length >= 2:
        {
            var n = new ModStore(RequireGame(pos[1]).GameRoot).Purge();
            Console.WriteLine($"Purge: {n} dosya oyundan çekildi, orijinaller geri yüklendi. Modlar staging'de duruyor.");
            return 0;
        }
        case "conflicts" when pos.Length >= 2:
        {
            var cs = new ModStore(RequireGame(pos[1]).GameRoot).Conflicts();
            if (cs.Count == 0) Console.WriteLine("Çakışma yok.");
            foreach (var (dest, mods) in cs)
                Console.WriteLine($"{dest}: {string.Join(" < ", mods)}   (kazanan: {mods[^1]})");
            return 0;
        }
        case "list" when pos.Length >= 2:
        {
            var mods = new ModStore(RequireGame(pos[1]).GameRoot).List();
            if (mods.Count == 0) Console.WriteLine("Kurulu mod yok.");
            for (int i = 0; i < mods.Count; i++)
                Console.WriteLine($"{i + 1,2}. [{(mods[i].Enabled ? "x" : " ")}] {mods[i].Name}  ({mods[i].Files.Count} dosya)");
            if (mods.Count > 1) Console.WriteLine("(Sıra numarası büyük olan çakışmada kazanır)");
            return 0;
        }
        default:
            Help();
            return 1;
    }
}
catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or InvalidDataException)
{
    Console.WriteLine($"Hata: {ex.Message}");
    return 1;
}

DetectionResult RequireGame(string folder)
{
    var r = GameDetector.Detect(folder, profiles);
    if (r == null)
    {
        Console.WriteLine("Oyun tanınamadı. profiles/ klasörüne bu oyun için bir .json profil ekle.");
        Environment.Exit(1);
    }
    return r!;
}

void Help() => Console.WriteLine("""
modkit - basit oyun mod yöneticisi
(argümansız çalıştırırsan numaralı menü açılır)

  modkit detect    <oyun_klasörü>
  modkit plan      <oyun_klasörü> <mod.zip>              (kurmadan nereye gideceğini göster)
  modkit install   <oyun_klasörü> <mod.zip> [ad] [--force] [--copy] [--no-deploy]
  modkit uninstall <oyun_klasörü> <ad>
  modkit enable    <oyun_klasörü> <ad>
  modkit disable   <oyun_klasörü> <ad>
  modkit priority  <oyun_klasörü> <ad> <sıra>            (büyük sıra çakışmada kazanır)
  modkit conflicts <oyun_klasörü>
  modkit deploy    <oyun_klasörü> [--copy]               (modları oyuna yansıt)
  modkit purge     <oyun_klasörü>                        (oyunu orijinal haline döndür)
  modkit list      <oyun_klasörü>
""");
