// ModKit oyun testi: her profil icin sahte bir oyun klasoru kurar ve uygulamanin gercek kodunu calistirir.
//   Tanima      -> GameDetector.Detect dogru oyunu buluyor mu
//   Altyapi     -> FrameworkManager dogru yukleyiciyi oneriyor ve indirme kaynagi bu klasorle eslesiyor mu
//   Kurulum     -> ornek mod dogru klasore planlanip dagitiliyor mu
//   Geri alma   -> Purge sonrasi oyun klasoru baslangictakiyle birebir ayni mi
// --net : ek olarak tum altyapi indirme kaynaklarini (GitHub release / url / sayfa) internetten kontrol eder.
// ponytail: sahte klasor gercek oyunu taklit eder; oyunun modu gercekten yukleyip yuklemedigini sadece gercek oyunda test edebilirsin.
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModKit.Core;

var repo = FindRepoRoot();
var profilesDir = Path.Combine(repo, "src", "ModKit", "profiles");
var outDir = Path.Combine(repo, "tests", "out");
var work = Path.Combine(outDir, "work");
if (Directory.Exists(work)) Directory.Delete(work, true);
Directory.CreateDirectory(work);

string? only = args.SkipWhile(a => a != "--only").Skip(1).FirstOrDefault();
bool net = args.Contains("--net");

var profiles = GameDetector.LoadProfiles(profilesDir);
var fw = new FrameworkManager(profilesDir, null);
var whenOk = typeof(FrameworkManager).GetMethod("WhenOk", BindingFlags.NonPublic | BindingFlags.Static)!;

var rows = new List<Row>();
var global = new List<string>();

// ---------- Genel ModStore testleri (oyundan bagimsiz) ----------
global.AddRange(CoreTests(work));
global.AddRange(DependencyTests(work));
global.AddRange(RobustnessTests(work));
global.AddRange(UpdateTests());
global.AddRange(PackageTests(work));

// ---------- Veri tutarliligi ----------
global.AddRange(DataTests(profilesDir, profiles));

// ---------- Oyun basina ----------
// Oyunlar gercek Steam kutuphanesi gibi kurulur: steamapps/common/<Ad> + steamapps/appmanifest_<id>.acf
var steamApps = Path.Combine(work, "steamapps");
var sharedExe = profiles.SelectMany(p => p.Exe.Take(1).Select(e => (E: e.ToLowerInvariant(), p.Name)))
                        .GroupBy(x => x.E).Where(g => g.Count() > 1).SelectMany(g => g.Select(x => x.Name))
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
foreach (var p in profiles)
{
    if (only != null && !p.Name.Contains(only, StringComparison.OrdinalIgnoreCase)) continue;
    var name = SafeName(p.Name);
    var dir = Path.Combine(steamApps, "common", name);
    var acf = Path.Combine(steamApps, $"appmanifest_{p.SteamAppId}.acf");
    if (p.SteamAppId != null)
        File.WriteAllText(Touch(acf), $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{p.SteamAppId}\"\n\t\"installdir\"\t\t\"{name}\"\n}}\n");
    var row = TestGame(p, dir);
    try { Directory.Delete(dir, true); File.Delete(acf); } catch (IOException) { }

    // Ayni exe'yi baska oyunlarla paylasiyorsa Steam disinda da (sadece klasor adiyla) dogru tanimali
    if (sharedExe.Contains(p.Name))
    {
        var other = Path.Combine(work, "Games", name);
        BuildFakeGame(p, other);
        var det = GameDetector.Detect(other, profiles);
        if (det?.Profile.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase) != true)
            row.Fail($"Steam dışında başka oyun sanıldı: {det?.Profile.Name ?? "hiçbiri"}");
        try { Directory.Delete(other, true); } catch (IOException) { }
    }
    rows.Add(row);
}

// ---------- Ag ----------
var netLines = net ? await NetTests(profilesDir) : [];

// ---------- Rapor ----------
WriteReport(Path.Combine(outDir, "report.md"), rows, global, netLines, net);
int fails = rows.Count(r => !r.Ok) + global.Count(g => g.StartsWith("HATA")) + netLines.Count(l => l.StartsWith("HATA"));
Console.WriteLine();
Console.WriteLine($"Oyun: {rows.Count}  |  Tam geçen: {rows.Count(r => r.Ok)}  |  Sorunlu: {rows.Count(r => !r.Ok)}");
foreach (var g in rows.Where(r => !r.Ok).SelectMany(r => r.Problems.Select(x => Regex.Replace(x, @":.*", ""))).GroupBy(x => x).OrderByDescending(g => g.Count()))
    Console.WriteLine($"  {g.Count(),4} x {g.Key}");
Console.WriteLine("Uyarılar (oyun yine geçebilir):");
foreach (var g in rows.SelectMany(r => r.Warnings.Select(x => Regex.Replace(x, @"[:(].*", "").Trim())).GroupBy(x => x).OrderByDescending(g => g.Count()))
    Console.WriteLine($"  {g.Count(),4} x {g.Key}");
foreach (var g in global.Concat(netLines).Where(l => l.StartsWith("HATA"))) Console.WriteLine("  " + g);
Console.WriteLine($"Rapor: {Path.Combine(outDir, "report.md")}");
try { Directory.Delete(work, true); } catch (IOException) { }
return fails == 0 ? 0 : 1;

// =====================================================================

Row TestGame(GameProfile p, string root)
{
    var row = new Row(p.Name, Family(p), Level(p));
    var lay = BuildFakeGame(p, root);

    // 1) Tanima
    var det = GameDetector.Detect(root, profiles);
    if (det == null) row.Fail("Tanınmadı");
    else if (!det.Profile.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)) row.Fail($"Başka oyun sanıldı: {det.Profile.Name}");
    else if (!SamePath(det.GameRoot, root)) row.Fail($"Oyun kökü yanlış: {Path.GetRelativePath(root, det.GameRoot)}");
    else row.Detect = true;
    var gameRoot = det?.GameRoot ?? root;
    var prof = det?.Profile ?? p;

    // 2) Altyapi
    try
    {
        var needs = fw.NeedsFor(prof.Name, prof.SteamAppId, gameRoot);
        row.Frameworks = string.Join(", ", needs.Select(n => n.Def.Id + (n.Optional ? "?" : "")));
        if (row.Family == "bepinex" && !needs.Any(n => n.Def.Id.StartsWith("bepinex")))
            row.Fail("BepInEx önerilmiyor");
        foreach (var n in needs)
        {
            var auto = n.Def.Sources.Where(s => s.Type != "manual").ToList();
            bool manual = n.Def.Sources.Any(s => s.Type == "manual");
            if (auto.Count > 0 && !auto.Any(s => (bool)whenOk.Invoke(null, [s.When, gameRoot])!) && !manual)
                row.Fail($"İndirme kaynağı eşleşmiyor: {n.Def.Id}");
        }
    }
    catch (Exception ex) { row.Fail($"Altyapı hatası: {ex.GetType().Name} {ex.Message}"); }

    // 3) Kurulum + 4) Geri alma
    var zip = Path.Combine(root, "..", Path.GetFileName(root) + ".zip");
    try
    {
        MakeZip(zip, lay.ModEntries);
        // Ilk mod: mod klasoru oyunda henuz yok (kullanici/yukleyici ilk modda olusturur)
        var fresh = ModStore.Plan(gameRoot, prof, zip).Files.FirstOrDefault(f => !Under(f.Dest, lay.Expect));
        if (fresh != null) row.Warn($"Mod klasörü yokken yanlış yer: {fresh.Dest} (beklenen {lay.Expect}/)");
        // Normal durum: mod klasoru oyunda var
        if (lay.Expect != "") Directory.CreateDirectory(Path.Combine(gameRoot, lay.Expect));
        var before = Snapshot(gameRoot);
        var plan = ModStore.Plan(gameRoot, prof, zip);
        if (plan.Unsafe.Count > 0) row.Fail("Güvensiz yol sanıldı");
        if (plan.NeedsChoice) row.Fail($"Seçim istedi: {string.Join(" ", plan.Notes)}");
        var wrong = plan.Files.Where(f => !Under(f.Dest, lay.Expect)).Select(f => f.Dest).ToList();
        if (plan.Files.Count == 0) row.Fail("Kurulacak dosya yok");
        else if (wrong.Count > 0) row.Fail($"Yanlış klasör: {wrong[0]} (beklenen {lay.Expect}/)");
        else row.Install = true;

        if (plan.Files.Count > 0 && plan.Unsafe.Count == 0)
        {
            var store = new ModStore(gameRoot);
            store.Add(zip, "CoolMod", plan);
            var res = store.Deploy(forceCopy: true);
            var missing = plan.Files.FirstOrDefault(f => !File.Exists(Path.Combine(gameRoot, f.Dest)));
            if (missing != null) { row.Fail($"Dağıtılmadı: {missing.Dest}"); row.Install = false; }
            if (res.Warnings.Count > 0) row.Fail($"Dağıtım uyarısı: {res.Warnings[0]}");

            store.Purge();
            var diff = Diff(before, Snapshot(gameRoot));
            if (diff != null) row.Fail($"Purge eksik: {diff}");
            store.Deploy(forceCopy: true);
            store.Remove("CoolMod");
            var diff2 = Diff(before, Snapshot(gameRoot));
            if (diff2 != null) row.Fail($"Kaldırma eksik: {diff2}");
            row.Restore = diff == null && diff2 == null;
        }
    }
    catch (Exception ex) { row.Fail($"Kurulum hatası: {ex.GetType().Name} {ex.Message}"); }
    finally { File.Delete(zip); }

    if (string.IsNullOrEmpty(prof.SteamAppId)) row.Warn("steamAppId yok (Steam otomatik bulamaz, klasör taraması gerekir)");
    return row;
}

// Profile gore gercekci, temiz kurulmus bir oyun klasoru + ornek mod.
Layout BuildFakeGame(GameProfile p, string root)
{
    Directory.CreateDirectory(root);
    var exe = p.Exe.FirstOrDefault(e => e.Length > 0) ?? "Game.exe";
    var stem = Path.GetFileNameWithoutExtension(exe);
    var fam = Family(p);
    var ship = Regex.Match(stem, @"^(.+?)-(Win64|WinGDK)-Shipping$", RegexOptions.IgnoreCase);
    string expect;
    List<(string, string)> mod;

    if (fam == "unreal-pak" || ship.Success)
    {
        // <Kok>/Engine, <Kok>/<Proje>/Binaries/Win64/<Proje>-Win64-Shipping.exe, <Kok>/<Proje>/Content/Paks
        var proj = ship.Success ? ship.Groups[1].Value : stem;
        Directory.CreateDirectory(Path.Combine(root, "Engine", "Binaries", "ThirdParty"));
        var bin = Path.Combine(root, proj, "Binaries", "Win64");
        if (ship.Success) Pe(Path.Combine(bin, exe));
        else { Pe(Path.Combine(root, exe)); Pe(Path.Combine(bin, proj + "-Win64-Shipping.exe")); }
        Touch(Path.Combine(root, proj, "Content", "Paks", "pakchunk0-WindowsNoEditor.pak"));
        if (fam == "unreal-pak" || new[] { p.ModFolder }.Concat(p.Rules.Select(r => r.Target)).Any(t => Norm(t).StartsWith("Content/Paks", StringComparison.OrdinalIgnoreCase)))
        {
            expect = $"{proj}/Content/Paks/~mods";
            mod = [("CoolMod_P.pak", "pak"), ("CoolMod_P.utoc", "utoc"), ("CoolMod_P.ucas", "ucas")];
        }
        else (expect, mod) = Generic(p);
    }
    else
    {
        var exeDir = root;
        var ups = (p.RootOffset ?? ".").Replace('\\', '/').Split('/').Count(s => s == "..");
        if (ups > 0) exeDir = Path.Combine(root, ups == 2 ? Path.Combine("bin", "x64") : "bin");
        Pe(Path.Combine(exeDir, exe));
        if (fam == "bepinex")
        {
            Touch(Path.Combine(root, "UnityPlayer.dll"));
            Touch(Path.Combine(root, stem + "_Data", "globalgamemanagers"));
            Touch(Path.Combine(root, stem + "_Data", "Managed", "Assembly-CSharp.dll"));
            expect = "BepInEx/plugins";
            mod = [("CoolMod-1.0.0/CoolMod.dll", "dll"), ("CoolMod-1.0.0/README.md", "readme")];
        }
        else (expect, mod) = Generic(p);
    }

    foreach (var f in p.Files)
    {
        var full = Path.Combine(root, f.Replace('/', Path.DirectorySeparatorChar));
        if (Path.HasExtension(f)) Touch(full); else Directory.CreateDirectory(full);
    }
    return new Layout(expect, mod);

    static (string, List<(string, string)>) Generic(GameProfile p) =>
        p.Rules.Count > 0 && p.Rules[0].Ext.Length > 0
            ? (Norm(p.Rules[0].Target), [("CoolMod-1.0/coolmod" + p.Rules[0].Ext[0], "rule")])
            : (Norm(p.ModFolder), [("CoolMod-1.0/CoolMod/data.bin", "a"), ("CoolMod-1.0/CoolMod/config.ini", "b")]);
}

// ---------- Genel testler ----------
List<string> CoreTests(string work)
{
    var r = new List<string>();
    var root = Path.Combine(work, "core");
    var prof = new GameProfile { Name = "Test", ModFolder = "Data", Rules = [new() { Ext = [".esp"], Target = "Data" }] };
    File.WriteAllText(Touch(Path.Combine(root, "Data", "orig.esp")), "ORIG");
    var before = Snapshot(root);
    var store = new ModStore(root);
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    string Read() => File.ReadAllText(Path.Combine(root, "Data", "orig.esp"));

    try
    {
        var za = Path.Combine(work, "a.zip"); MakeZip(za, [("orig.esp", "A")]);
        var zb = Path.Combine(work, "b.zip"); MakeZip(zb, [("orig.esp", "B"), ("Textures/x.dds", "X")]);
        store.Add(za, "A", ModStore.Plan(root, prof, za)); store.Deploy(true);
        Check(Read() == "A", "Mod orijinal dosyanın üzerine kuruluyor");
        Check(File.Exists(Path.Combine(root, ".modkit", "originals", "Data", "orig.esp")), "Ezilen orijinal yedekleniyor");
        store.Add(zb, "B", ModStore.Plan(root, prof, zb)); store.Deploy(true);
        Check(Read() == "B", "Çakışmada sonraki (yüksek öncelikli) mod kazanıyor");
        Check(store.Conflicts().Count == 1, "Çakışma listesi doğru");
        store.SetPriority("B", 1, true);
        Check(Read() == "A", "Öncelik değişince kazanan değişiyor");
        store.SetEnabled("A", false, true);
        Check(Read() == "B", "Mod kapatılınca diğeri devreye giriyor");
        store.SetEnabled("A", true, true);
        store.Deploy(false);
        Check(File.Exists(Path.Combine(root, "Data", "Textures", "x.dds")), "Hardlink/kopya dağıtımı çalışıyor");
        // Mod profilleri: yeni profil bos baslar, yeni mod sadece aktif profilde acik olur, geri donunce secim korunur
        store.CreateProfile("Bos");
        store.SwitchProfile("Bos", true);
        Check(Read() == "ORIG" && !File.Exists(Path.Combine(root, "Data", "Textures", "x.dds")), "Yeni profilde modlar kapalı, orijinal dosya dönüyor");
        var zc = Path.Combine(work, "c.zip"); MakeZip(zc, [("orig.esp", "C")]);
        store.Add(zc, "C", ModStore.Plan(root, prof, zc)); store.Deploy(true);
        Check(Read() == "C", "Yeni mod aktif profilde açık kuruluyor");
        store.SwitchProfile(ModStore.DefaultProfile, true);
        Check(Read() == "A" && !store.List().First(m => m.Name == "C").Enabled, "Profil değişince eski seçim geri geliyor, yeni mod diğer profilde kapalı");
        store.SwitchProfile("Bos", true);
        Check(Read() == "C", "Profile geri dönünce onun modları tekrar açılıyor");
        store.SwitchProfile(ModStore.DefaultProfile, true);
        store.DeleteProfile("Bos");
        store.Remove("C");
        store.Remove("A"); store.Remove("B");
        Check(Read() == "ORIG", "Modlar kaldırılınca orijinal geri geliyor");
        Check(Diff(before, Snapshot(root)) == null, "Kaldırma sonrası klasör birebir ilk hali");

        var ze = Path.Combine(work, "evil.zip"); MakeZip(ze, [("../evil.dll", "x"), ("ok.esp", "y")]);
        var pe = ModStore.Plan(root, prof, ze);
        bool blocked; try { store.Add(ze, "Evil", pe); blocked = false; } catch (InvalidOperationException) { blocked = true; }
        Check(pe.Unsafe.Count == 1 && blocked && !File.Exists(Path.Combine(root, "..", "evil.dll")), "Zip-slip (../) engelleniyor");

        var zf = Path.Combine(work, "fomod.zip"); MakeZip(zf, [("fomod/ModuleConfig.xml", "x"), ("Option A/a.esp", "a")]);
        Check(ModStore.Plan(root, prof, zf).NeedsChoice, "FOMOD modda durup soruyor");
    }
    catch (Exception ex) { r.Add($"HATA Genel test çöktü: {ex.GetType().Name} {ex.Message}"); }
    return r;
}

// Kendi basina mod paketi olan klasorler (RimWorld About/About.xml, SMAPI manifest.json) Mods/<paket>/ altina kurulmali.
List<string> PackageTests(string work)
{
    var r = new List<string>();
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    try
    {
        var rim = Path.Combine(work, "pkg-rim");
        File.WriteAllText(Touch(Path.Combine(rim, "RimWorldWin64.exe")), "x");
        File.WriteAllText(Touch(Path.Combine(rim, "Data", "Core", "About", "About.xml")), "core");
        File.WriteAllText(Touch(Path.Combine(rim, "Data", "Core", "Defs", "a.xml")), "core");
        File.WriteAllText(Touch(Path.Combine(rim, "Mods", "HugsLib", "About", "About.xml")), "h");
        var prof = new GameProfile { Name = "RimWorld", ModFolder = "Mods" };
        var z = Path.Combine(work, "pkg-rim.zip");
        MakeZip(z, [("Cool Mod/About/About.xml", "a"), ("Cool Mod/Defs/x.xml", "d"), ("Cool Mod/Textures/Things/t.png", "t"), ("Cool Mod/1.5/Assemblies/m.dll", "m")]);
        var p = ModStore.Plan(rim, prof, z);
        Check(p.Files.All(f => f.Dest.StartsWith("Mods/Cool Mod/")) && p.Files.Any(f => f.Dest == "Mods/Cool Mod/About/About.xml"),
              "paket: RimWorld modu Data/Core'a degil Mods/Cool Mod/ altina kurulur");

        var z2 = Path.Combine(work, "pkg-rim2.zip");
        MakeZip(z2, [("Cool-1.2/Cool Mod/About/About.xml", "a"), ("Cool-1.2/Cool Mod/Defs/x.xml", "d"), ("readme.txt", "r")]);
        var p2 = ModStore.Plan(rim, prof, z2);
        Check(p2.Files.Count == 2 && p2.Files.All(f => f.Dest.StartsWith("Mods/Cool Mod/")), "paket: ust sarmalayici klasor atlanir, belge atlanir");

        var z3 = Path.Combine(work, "pkg-multi.zip");
        MakeZip(z3, [("[CP] Seasons/manifest.json", "{}"), ("[CP] Seasons/content.json", "{}"), ("Seasons/manifest.json", "{}"), ("Seasons/Seasons.dll", "x")]);
        var p3 = ModStore.Plan(rim, prof, z3);
        Check(p3.Files.Any(f => f.Dest == "Mods/[CP] Seasons/content.json") && p3.Files.Any(f => f.Dest == "Mods/Seasons/Seasons.dll"),
              "paket: SMAPI coklu paket zip'i her paketi kendi klasorune kurar");

        var bep = Path.Combine(work, "pkg-bep"); Directory.CreateDirectory(Path.Combine(bep, "BepInEx", "plugins"));
        var z4 = Path.Combine(work, "pkg-ts.zip");
        MakeZip(z4, [("manifest.json", "{\"name\":\"Tool\",\"version_number\":\"1.0.0\"}"), ("Tool.dll", "x")]);
        var p4 = ModStore.Plan(bep, new GameProfile { Name = "B", ModFolder = "BepInEx/plugins", Rules = [new() { Ext = [".dll"], Target = "BepInEx/plugins" }] }, z4);
        Check(p4.Files.Any(f => f.Dest == "BepInEx/plugins/Tool/Tool.dll"), "paket: Thunderstore paketi eskisi gibi BepInEx/plugins/<ad>/ altina");
    }
    catch (Exception ex) { r.Add("HATA paket testleri: " + ex.Message); }
    return r;
}

// Guncelleme bildirimi: GitHub release JSON'undan surum karsilastirmasi.
List<string> UpdateTests()
{
    var r = new List<string>();
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    string Rel(string tag, bool pre = false, string asset = "ModKit-Setup-0.8.0.exe") =>
        $$"""{"tag_name":"{{tag}}","prerelease":{{(pre ? "true" : "false")}},"draft":false,"html_url":"https://x/rel","body":"notlar","assets":[{"name":"{{asset}}","browser_download_url":"https://x/setup.exe"}]}""";
    var cur = new Version(0, 7, 5);
    var u = UpdateChecker.Parse(Rel("v0.8.0"), cur);
    Check(u?.Version == new Version(0, 8, 0) && u.SetupUrl == "https://x/setup.exe", "guncelleme: yeni surum + kurulum dosyasi bulunur");
    Check(UpdateChecker.Parse(Rel("v0.7.5"), cur) == null && UpdateChecker.Parse(Rel("0.7.4"), cur) == null, "guncelleme: ayni/eski surum bildirilmez");
    Check(UpdateChecker.Parse(Rel("v0.7.10"), cur) != null, "guncelleme: 0.7.10 > 0.7.5 (metin degil sayi karsilastirmasi)");
    Check(UpdateChecker.Parse(Rel("v0.9.0", pre: true), cur) == null, "guncelleme: on surum (prerelease) bildirilmez");
    Check(UpdateChecker.Parse(Rel("v0.8.0", asset: "kaynak.zip"), cur)?.SetupUrl == null, "guncelleme: kurulum dosyasi yoksa sayfa linkine duser");
    Check(UpdateChecker.Parse(Rel("son-surum"), cur) == null, "guncelleme: surum olmayan etiket yok sayilir");
    return r;
}

// Oyun acikken (dosya kilitli) dagitim yarida kalirsa durum kaydedilmeli ve Geri Al her seyi temizlemeli.
List<string> RobustnessTests(string work)
{
    var r = new List<string>();
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    try
    {
        var root = Path.Combine(work, "robust");
        var prof = new GameProfile { Name = "R", ModFolder = "Data", Rules = [new() { Ext = [".esp"], Target = "Data" }] };
        var orig = Path.Combine(root, "Data", "orig.esp");
        File.WriteAllText(Touch(orig), "ORIG");
        var before = Snapshot(root);
        var store = new ModStore(root);
        var z = Path.Combine(work, "robust.zip"); MakeZip(z, [("a_new.esp", "N"), ("orig.esp", "M"), ("z_new.esp", "Z")]);
        store.Add(z, "M", ModStore.Plan(root, prof, z));

        bool threw = false;
        using (new FileStream(orig, FileMode.Open, FileAccess.Read, FileShare.None)) // oyun dosyayi tutuyor
        {
            try { store.Deploy(true); } catch (IOException) { threw = true; }
        }
        var deployed = store.GetState().Deployed;
        Check(threw && deployed.Count > 0 && deployed.Keys.All(k => File.Exists(Path.Combine(root, k))),
            "Yarıda kalan dağıtım kaydediliyor (kilitli dosya)");
        store.Purge();
        Check(File.ReadAllText(orig) == "ORIG" && Diff(before, Snapshot(root)) == null, "Yarıda kalan dağıtımdan sonra Geri Al klasörü ilk haline döndürüyor");
        store.Deploy(true);
        Check(File.ReadAllText(orig) == "M", "Kilit kalkınca dağıtım tamamlanıyor");
        store.Purge();

        // Harici mod aktarilirken bir dosya kilitliyse tasinanlar kaybolmamali
        var ext1 = Path.Combine(root, "Data", "ext_a.esp"); var ext2 = Path.Combine(root, "Data", "ext_b.esp");
        File.WriteAllText(ext1, "A"); File.WriteAllText(ext2, "B");
        bool importThrew = false;
        using (new FileStream(ext2, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { store.ImportExternalMod("Ext", ["Data/ext_a.esp", "Data/ext_b.esp"], true); } catch (IOException) { importThrew = true; }
        }
        var ext = store.List().FirstOrDefault(m => m.Name == "Ext");
        Check(importThrew && ext != null && ext.Files.SequenceEqual(["Data/ext_a.esp"]) && File.Exists(store.StagedPath("Ext", "Data/ext_a.esp")) && File.Exists(ext2),
            "Aktarma yarıda kalınca taşınan dosya kaybolmuyor, kayda geçiyor");
        store.Deploy(true);
        Check(File.ReadAllText(ext1) == "A", "Kısmen aktarılan mod dağıtılabiliyor");
        store.Remove("Ext"); File.Delete(ext2);
    }
    catch (Exception ex) { r.Add("HATA sağlamlık testi çöktü: " + ex.Message); }
    return r;
}

// Toplu kurulumda Thunderstore paketleri cakismamali; eksik gereksinimler bulunmali.
List<string> DependencyTests(string work)
{
    var r = new List<string>();
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    try
    {
        // Thunderstore (BepInEx)
        var root = Path.Combine(work, "deps-bep");
        Touch(Path.Combine(root, "BepInEx", "core", "BepInEx.dll"));
        var prof = new GameProfile { Name = "Bep", ModFolder = "BepInEx/plugins", Rules = [new() { Ext = [".dll"], Target = "BepInEx/plugins" }] };
        var store = new ModStore(root);
        string Manifest(string name, params string[] deps) =>
            JsonSerializer.Serialize(new { name, version_number = "1.0.0", dependencies = deps });
        var za = Path.Combine(work, "ts-a.zip"); MakeZip(za, [("manifest.json", Manifest("ModA", "BepInEx-BepInExPack-5.4.2100", "Someone-LibB-1.0.0")), ("ModA.dll", "a")]);
        var zb = Path.Combine(work, "ts-b.zip"); MakeZip(zb, [("manifest.json", Manifest("LibB", "BepInEx-BepInExPack-5.4.2100")), ("LibB.dll", "b")]);
        var pa = ModStore.Plan(root, prof, za);
        Check(pa.Files.Any(f => f.Dest == "BepInEx/plugins/ModA/manifest.json"), "Thunderstore paketi kendi klasörüne kuruluyor");
        store.Add(za, "ModA", pa); store.Deploy(true);
        var miss = ModDependencies.FindMissing(store, null);
        Check(miss.Count == 1 && miss[0].Name == "LibB" && miss[0].Url == "https://thunderstore.io/package/Someone/LibB/", "Eksik gereksinim bulunuyor (BepInExPack kurulu sayılıyor)");
        store.Add(zb, "LibB", ModStore.Plan(root, prof, zb)); store.Deploy(true);
        Check(store.Conflicts().Count == 0, "İki Thunderstore modu manifest.json yüzünden çakışmıyor");
        Check(ModDependencies.FindMissing(store, null).Count == 0, "Gereksinim kurulunca uyarı kalkıyor");
        store.SetEnabled("LibB", false, true);
        var off = ModDependencies.FindMissing(store, null);
        Check(off.Count == 1 && off[0].Disabled, "Gereksinim kapalıysa 'kurulu ama kapalı' deniyor");

        // RimWorld About.xml
        var rw = Path.Combine(work, "deps-rw");
        File.WriteAllText(Touch(Path.Combine(rw, "Data", "Core", "About", "About.xml")), "<ModMetaData><packageId>Ludeon.RimWorld</packageId></ModMetaData>");
        var rwProf = new GameProfile { Name = "RW", ModFolder = "Mods" };
        var rwStore = new ModStore(rw);
        var zr = Path.Combine(work, "rw.zip");
        MakeZip(zr, [("MyMod/About/About.xml", "<ModMetaData><packageId>me.mymod</packageId><modDependencies><li><packageId>brrainz.harmony</packageId><displayName>Harmony</displayName><steamWorkshopUrl>steam://url/CommunityFilePage/2009463077</steamWorkshopUrl></li><li><packageId>Ludeon.RimWorld.Royalty</packageId><displayName>Royalty</displayName></li></modDependencies></ModMetaData>"),
                     ("MyMod/Assemblies/MyMod.dll", "x")]);
        rwStore.Add(zr, "MyMod", ModStore.Plan(rw, rwProf, zr)); rwStore.Deploy(true);
        var rwMiss = ModDependencies.FindMissing(rwStore, null);
        Check(rwMiss.Count == 1 && rwMiss[0].Name == "Harmony", "RimWorld: eksik Harmony bulunuyor, oyun DLC'si eksik sayılmıyor");

        // Bethesda plugin masters (Skyrim SE basligi: TES4 + 24 bayt, HEDR, MAST)
        var esp = Path.Combine(work, "test.esp");
        using (var bw = new BinaryWriter(File.Create(esp)))
        {
            void Sub(string type, byte[] data) { bw.Write(Encoding.ASCII.GetBytes(type)); bw.Write((ushort)data.Length); bw.Write(data); }
            var body = new MemoryStream();
            using (var b2 = new BinaryWriter(body, Encoding.ASCII, leaveOpen: true))
            {
                void S(string t, byte[] d) { b2.Write(Encoding.ASCII.GetBytes(t)); b2.Write((ushort)d.Length); b2.Write(d); }
                S("HEDR", new byte[12]);
                S("MAST", Encoding.ASCII.GetBytes("Skyrim.esm\0"));
                S("DATA", new byte[8]);
                S("MAST", Encoding.ASCII.GetBytes("SkyUI_SE.esp\0"));
                S("DATA", new byte[8]);
            }
            bw.Write(Encoding.ASCII.GetBytes("TES4")); bw.Write((uint)body.Length); bw.Write(new byte[16]); bw.Write(body.ToArray());
        }
        var masters = ModDependencies.Masters(esp);
        Check(masters.SequenceEqual(["Skyrim.esm", "SkyUI_SE.esp"]), "Bethesda plugin master listesi okunuyor");
    }
    catch (Exception ex) { r.Add("HATA gereksinim testi çöktü: " + ex.Message); }
    return r;
}

List<string> DataTests(string dir, List<GameProfile> all)
{
    var r = new List<string>();
    using var fdoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "frameworks", "frameworks.json")));
    var ids = fdoc.RootElement.GetProperty("frameworks").EnumerateArray().Select(x => x.GetProperty("id").GetString()!).ToHashSet();
    using var gdoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "frameworks", "game-frameworks.json")));
    var names = all.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var appIds = all.Where(p => p.SteamAppId != null).Select(p => p.SteamAppId!).ToHashSet();
    int orphan = 0;
    foreach (var g in gdoc.RootElement.GetProperty("games").EnumerateArray())
    {
        var name = g.GetProperty("name").GetString()!;
        foreach (var f in g.GetProperty("frameworks").EnumerateArray())
        {
            var id = f.GetProperty("id").GetString()!;
            if (!ids.Contains(id)) r.Add($"HATA game-frameworks: \"{name}\" bilinmeyen altyapı istiyor: {id}");
        }
        var app = g.TryGetProperty("steamAppId", out var a) ? a.GetString() : null;
        if (!names.Contains(name) && (app == null || !appIds.Contains(app))) { orphan++; r.Add($"UYARI game-frameworks: \"{name}\" hiçbir profile bağlanmıyor"); }
    }
    foreach (var grp in all.SelectMany(p => p.Exe.Select(e => (Exe: Path.GetFileName(e).ToLowerInvariant(), p)))
                           .GroupBy(x => x.Exe).Where(g => g.Select(x => x.p.Name).Distinct().Count() > 1))
        r.Add($"UYARI Aynı exe ({grp.Key}): {string.Join(", ", grp.Select(x => x.p.Name).Distinct())}");
    r.Insert(0, $"OK   {all.Count} profil yüklendi, {ids.Count} altyapı, {gdoc.RootElement.GetProperty("games").GetArrayLength()} oyun-altyapı eşlemesi");
    return r;
}

// ---------- Ag testleri ----------
async Task<List<string>> NetTests(string dir)
{
    var r = new List<string>();
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("ModKit-Tests");
    var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN") ?? Environment.GetEnvironmentVariable("GH_TOKEN");
    var cache = new Dictionary<string, JsonDocument?>();
    using var fdoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "frameworks", "frameworks.json")));
    var defs = JsonSerializer.Deserialize<List<FrameworkDef>>(fdoc.RootElement.GetProperty("frameworks").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    foreach (var d in defs)
    {
        var lines = new List<string>();
        bool anyOk = false, limited = false;
        foreach (var s in d.Sources)
        {
            try
            {
                if (s.Type == "github" && s.Repo != null && s.Asset != null)
                {
                    if (!cache.TryGetValue(s.Repo, out var doc))
                    {
                        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{s.Repo}/releases?per_page=30");
                        req.Headers.Accept.ParseAdd("application/vnd.github+json");
                        if (token != null) req.Headers.Authorization = new("Bearer", token);
                        using var res = await http.SendAsync(req);
                        doc = res.IsSuccessStatusCode ? JsonDocument.Parse(await res.Content.ReadAsStringAsync()) : null;
                        cache[s.Repo] = doc;
                        if (doc == null)
                        {
                            bool limit = (int)res.StatusCode is 403 or 429;
                            limited |= limit;
                            lines.Add($"github {s.Repo}: HTTP {(int)res.StatusCode}{(limit ? " (GitHub API limiti doldu; GITHUB_TOKEN ver ya da 1 saat sonra dene)" : "")}");
                            continue;
                        }
                    }
                    if (doc == null) { limited = true; lines.Add($"github {s.Repo}: yukarıdaki istek başarısız oldu"); continue; }
                    var arch = d.Id.EndsWith("x86") ? "x86" : "x64";
                    var hit = FindAsset(doc, s, arch);
                    // Windows'ta kurulamayacak ya da modun kendisi olmayan dosya (macOS/Linux derlemesi, hata ayiklama sembolleri)
                    bool bad = hit != null && Regex.IsMatch(hit, @"macos|darwin|linux|-pdb|symbols", RegexOptions.IgnoreCase);
                    lines.Add(hit == null ? $"github {s.Repo}: eşleşen dosya yok (desen {s.Asset})"
                            : bad ? $"github {s.Repo}: YANLIŞ DOSYA seçiliyor: {hit} (desen {s.Asset})"
                            : $"github {s.Repo}: {hit}");
                    anyOk |= hit != null && !bad;
                }
                else if (s.Url != null)
                {
                    var url = s.Url.Replace("{arch}", "x64");
                    using var res = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                    bool ok = res.IsSuccessStatusCode;
                    lines.Add($"{s.Type} {url}: HTTP {(int)res.StatusCode}");
                    if (s.Type == "url") anyOk |= ok;
                    else anyOk |= ok || (int)res.StatusCode == 403; // bazi siteler botlari engeller, sayfa yine de var
                }
            }
            catch (Exception ex) { lines.Add($"{s.Type} {s.Repo ?? s.Url}: {ex.GetType().Name}"); }
        }
        r.Add($"{(anyOk ? "OK  " : limited ? "ATLANDI" : "HATA")} {d.Id}: {string.Join(" | ", lines)}");
    }
    return r;
}

static string? FindAsset(JsonDocument doc, FrameworkSource s, string arch)
{
    var assetRx = new Regex(s.Asset!.Replace("{arch}", arch), RegexOptions.IgnoreCase);
    var tagRx = s.TagRegex != null ? new Regex(s.TagRegex, RegexOptions.IgnoreCase) : null;
    foreach (var rel in doc.RootElement.EnumerateArray())
    {
        if (rel.GetProperty("draft").GetBoolean()) continue;
        if (rel.GetProperty("prerelease").GetBoolean() && !s.Prerelease) continue;
        var tag = rel.GetProperty("tag_name").GetString() ?? "";
        if (tagRx != null && !tagRx.IsMatch(tag)) continue;
        foreach (var a in rel.GetProperty("assets").EnumerateArray())
            if (assetRx.IsMatch(a.GetProperty("name").GetString() ?? "")) return $"{tag} {a.GetProperty("name").GetString()}";
    }
    return null;
}

// ---------- Rapor ----------
static void WriteReport(string path, List<Row> rows, List<string> global, List<string> netLines, bool net)
{
    var sb = new StringBuilder();
    string Y(bool b) => b ? "✓" : "✗";
    sb.AppendLine($"# ModKit oyun testi\n\n{DateTime.Now:yyyy-MM-dd HH:mm} · {rows.Count} oyun · tam geçen **{rows.Count(r => r.Ok)}** · sorunlu **{rows.Count(r => !r.Ok)}**\n");
    sb.AppendLine("Sahte (temiz kurulmuş) oyun klasörleriyle yapılır. Oyunun modu gerçekten yüklediğini göstermez; ModKit'in kendi adımlarını doğrular.\n");
    sb.AppendLine("## Genel testler\n");
    foreach (var g in global) sb.AppendLine($"- {g}");
    sb.AppendLine("\n## Altyapı indirme kaynakları\n");
    if (!net) sb.AppendLine("_Çalıştırılmadı (`--net` ile çalıştır)._");
    foreach (var l in netLines) sb.AppendLine($"- {l}");
    sb.AppendLine("\n## Oyunlar\n\n| Oyun | Aile | Seviye | Tanıma | Kurulum | Geri alma | Altyapı | Sorun |\n|---|---|---|:-:|:-:|:-:|---|---|");
    foreach (var r in rows.OrderBy(r => r.Ok).ThenBy(r => r.Name))
        sb.AppendLine($"| {r.Name.Replace("|", "\\|")} | {r.Family} | {r.Level} | {Y(r.Detect)} | {Y(r.Install)} | {Y(r.Restore)} | {r.Frameworks} | {string.Join("; ", r.Problems.Concat(r.Warnings)).Replace("|", "\\|")} |");
    File.WriteAllText(path, sb.ToString());
}

// ---------- Yardimcilar ----------
static string Family(GameProfile p) =>
    p.Modding is { ValueKind: JsonValueKind.Object } m && m.TryGetProperty("family", out var f) ? f.GetString() ?? "-" : "-";
static string Level(GameProfile p) =>
    p.Modding is { ValueKind: JsonValueKind.Object } m && m.TryGetProperty("verifiedLevel", out var f) ? f.GetString() ?? "-" : (p.Modding != null ? "detaylı" : "-");

static string SafeName(string s) =>
    string.Concat(s.Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0)).Trim(' ', '.');
static string Norm(string s) => s.Replace('\\', '/').Trim('/');
static bool Under(string dest, string expect) =>
    expect == "" || Norm(dest).StartsWith(Norm(expect) + "/", StringComparison.OrdinalIgnoreCase);
static bool SamePath(string a, string b) =>
    Path.GetFullPath(a).TrimEnd('\\').Equals(Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

static string Touch(string path)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    if (!File.Exists(path)) File.WriteAllText(path, "");
    return path;
}

// x64 PE basligi tasiyan minik exe (mimari tespiti icin yeterli)
static void Pe(string path)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    var b = new byte[0x100];
    b[0] = (byte)'M'; b[1] = (byte)'Z'; b[0x3C] = 0x80;
    b[0x80] = (byte)'P'; b[0x81] = (byte)'E'; b[0x84] = 0x64; b[0x85] = 0x86;
    File.WriteAllBytes(path, b);
}

static void MakeZip(string path, IEnumerable<(string Name, string Content)> entries)
{
    if (File.Exists(path)) File.Delete(path);
    using var z = ZipFile.Open(path, ZipArchiveMode.Create);
    foreach (var (n, c) in entries)
    {
        using var w = new StreamWriter(z.CreateEntry(n).Open());
        w.Write(c);
    }
}

static Dictionary<string, string> Snapshot(string root)
{
    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var e in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
    {
        var rel = Path.GetRelativePath(root, e);
        if (rel.Split(Path.DirectorySeparatorChar)[0].Equals(".modkit", StringComparison.OrdinalIgnoreCase)) continue;
        d[rel] = File.Exists(e) ? Convert.ToHexString(SHA1.HashData(File.ReadAllBytes(e))) : "<dir>";
    }
    return d;
}

static string? Diff(Dictionary<string, string> a, Dictionary<string, string> b)
{
    foreach (var (k, v) in a)
        if (!b.TryGetValue(k, out var w)) return $"silinmiş {k}";
        else if (v != w) return $"değişmiş {k}";
    foreach (var k in b.Keys) if (!a.ContainsKey(k)) return $"artık kalmış {k}";
    return null;
}

static string FindRepoRoot()
{
    var d = new DirectoryInfo(AppContext.BaseDirectory);
    while (d != null && !Directory.Exists(Path.Combine(d.FullName, "src", "ModKit", "profiles"))) d = d.Parent;
    return d?.FullName ?? throw new DirectoryNotFoundException("Repo kökü bulunamadı.");
}

record Layout(string Expect, List<(string, string)> ModEntries);

class Row(string name, string family, string level)
{
    public string Name { get; } = name;
    public string Family { get; } = family;
    public string Level { get; } = level;
    public bool Detect, Install, Restore;
    public string Frameworks = "";
    public List<string> Problems { get; } = [];
    public List<string> Warnings { get; } = [];
    public bool Ok => Problems.Count == 0 && Detect && Install && Restore;
    public void Fail(string m) => Problems.Add(m);
    public void Warn(string m) => Warnings.Add(m);
}
