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
global.AddRange(LanguageTests());
global.AddRange(ArchiveTests());
global.AddRange(await AccountTests(work));
global.AddRange(await SiteLinkTests());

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

// modkit://install baglantisi: sadece iki pozitif sayi kabul edilir; dosya siteden iner ve ozeti dogrulanir.
// Yerel sitede kayit bileti: robot dogrulamasi icin Turnstile test belirteci, e-posta kodu yerelde cevapta doner
static async Task<string> SignupTicket(HttpClient http, string email, string ip)
{
    async Task<JsonElement> Post(string path, string json)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:8787" + path) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        req.Headers.Add("CF-Connecting-IP", ip);
        return JsonDocument.Parse(await (await http.SendAsync(req)).Content.ReadAsStringAsync()).RootElement.Clone();
    }
    var e = await Post("/api/register/email", $$"""{"email":"{{email}}","captcha":"XXXX.DUMMY.TOKEN.XXXX"}""");
    if (e.TryGetProperty("ticket", out var t)) return t.GetString()!;
    var code = e.GetProperty("dev_code").GetString();
    return (await Post("/api/register/verify", $$"""{"email":"{{email}}","code":"{{code}}"}""")).GetProperty("ticket").GetString()!;
}

async Task<List<string>> SiteLinkTests()
{
    var r = new List<string>();
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    Check(SiteMods.Parse("modkit://install?mod=12&file=34") == new SiteLink(12, 34), "site baglantisi: gecerli baglanti okunur");
    var bad = new[] { "modkit://install?mod=12", "modkit://install?mod=-1&file=2", "modkit://install?mod=1&file=2&url=http://kotu.site",
        "modkit://install?mod=1e3&file=2", "modkit://evil?mod=1&file=2", "http://install?mod=1&file=2", "modkit://install?mod=1&file=2%00",
        "modkit://install?mod=1&file=" + new string('9', 300), "", null };
    Check(bad.All(b => SiteMods.Parse(b) == null), "site baglantisi: eksik/fazla/negatif/baska adres reddedilir");
    Check(SiteMods.SafeName("..\\..\\Windows\\evil.zip") == "evil.zip" && SiteMods.SafeName("a:b*?.zip").IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && SiteMods.SafeName("...") == "mod.zip",
        "site baglantisi: indirilen dosya adi klasor disina cikamaz");

    // iki kopya arasi: ikinci ModKit baglantiyi acik olana iletir
    using var stop = new CancellationTokenSource();
    var got = new TaskCompletionSource<SiteLink>();
    SiteMods.Listen(l => got.TrySetResult(l), stop.Token);
    await Task.Delay(300);
    var sent = SiteMods.TrySendToRunning("modkit://install?mod=5&file=6");
    var arrived = await Task.WhenAny(got.Task, Task.Delay(3000)) == got.Task ? got.Task.Result : null;
    stop.Cancel();
    Check(sent && arrived == new SiteLink(5, 6), "site baglantisi: acik ModKit'e iletilir");

    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    bool up;
    try { up = (await http.GetAsync("http://127.0.0.1:8787/api/me")).IsSuccessStatusCode; } catch { up = false; }
    if (!up) { r.Add("OK   site baglantisi: yerel site kapali, indirme testi atlandi"); return r; }
    var list = JsonDocument.Parse(await http.GetStringAsync("http://127.0.0.1:8787/api/mods?sort=new"));
    var modId = list.RootElement.GetProperty("mods")[0].GetProperty("id").GetInt64();
    var detail = JsonDocument.Parse(await http.GetStringAsync($"http://127.0.0.1:8787/api/mods/{modId}"));
    var fileId = detail.RootElement.GetProperty("files")[0].GetProperty("id").GetInt64();
    var mod = await SiteMods.GetAsync(new SiteLink(modId, fileId));
    var path = await SiteMods.DownloadAsync(mod, null);
    Check(File.Exists(path) && new FileInfo(path).Length == mod.File.Size && path.StartsWith(Path.Combine(Path.GetTempPath(), "ModKit", "downloads")),
        "site baglantisi: dosya indirilir ve indirme klasorunde kalir");
    string? err = null;
    try { await SiteMods.DownloadAsync(mod with { File = mod.File with { Sha256 = new string('0', 64) } }, null); } catch (AccountException e) { err = e.Message; }
    Check(err == "İndirilen dosya sitedekiyle aynı değil; kurulmadı.", "site baglantisi: ozet tutmazsa kurulmaz");
    err = null;
    try { await SiteMods.GetAsync(new SiteLink(modId, 999999999)); } catch (AccountException e) { err = e.Message; }
    Check(err != null, "site baglantisi: baska moda ait dosya numarasi reddedilir");

    // Yetiskin mod: girissiz uygulama anlasilir mesaj verir; giris + izinle iner
    var who = "adult_" + Guid.NewGuid().ToString("N")[..8];
    var ip = "10.78." + Random.Shared.Next(255) + "." + Random.Shared.Next(255);
    async Task<JsonElement> Send(HttpMethod m, string path, HttpContent? body, string? bearer = null)
    {
        var req = new HttpRequestMessage(m, "http://127.0.0.1:8787" + path) { Content = body };
        req.Headers.Add("CF-Connecting-IP", ip);
        if (bearer != null) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
        var resp = await http.SendAsync(req);
        return JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement.Clone();
    }
    StringContent J(string json) => new(json, System.Text.Encoding.UTF8, "application/json");
    var tk = await SignupTicket(http, who + "@ornek.com", ip);
    await Send(HttpMethod.Post, "/api/register", J($$"""{"ticket":"{{tk}}","name":"{{who}}","password":"Yetiskin-Sifre-1","terms":true}"""));
    var bearer = (await Send(HttpMethod.Post, "/api/token", J($$"""{"login":"{{who}}","password":"Yetiskin-Sifre-1","label":"test"}"""))).GetProperty("token").GetString();
    var form = new MultipartFormDataContent();
    foreach (var (k, v) in new[] { ("game", "Valheim"), ("title", "Yetiskin test modu"), ("summary", "Uygulama testi icin yetiskin mod."), ("category", "other"), ("adult", "on") }) form.Add(new StringContent(v), $"\"{k}\""); // .NET ad tirnaksiz yollar, Workers tirnak ister
    form.Add(new ByteArrayContent([0x50, 0x4b, 0x05, 0x06, .. new byte[18]]), "\"file\"", "\"a.zip\"");
    var upRes = await Send(HttpMethod.Post, "/api/mods", form, bearer);
    if (!upRes.TryGetProperty("id", out var upId)) { r.Add("HATA site baglantisi: yetiskin test modu yuklenemedi: " + upRes); return r; }
    var adultId = upId.GetInt64();
    var adultFile = (await Send(HttpMethod.Get, $"/api/mods/{adultId}", null, bearer)).GetProperty("files")[0].GetProperty("id").GetInt64();
    await Account.LogoutAsync();
    err = null;
    try { await SiteMods.GetAsync(new SiteLink(adultId, adultFile)); } catch (AccountException e) { err = e.Message; }
    Check(err?.Contains("yetişkin") == true && err.Contains("giriş yap"), "site baglantisi: yetiskin mod girissiz uygulamada anlasilir mesaj verir");
    var viewer = "adultv_" + Guid.NewGuid().ToString("N")[..8];
    tk = await SignupTicket(http, viewer + "@ornek.com", ip);
    await Send(HttpMethod.Post, "/api/register", J($$"""{"ticket":"{{tk}}","name":"{{viewer}}","password":"Izleyici-Sifre-1","terms":true}"""));
    await Account.LoginAsync(viewer, "Izleyici-Sifre-1");
    err = null;
    try { await SiteMods.GetAsync(new SiteLink(adultId, adultFile)); } catch (AccountException e) { err = e.Message; }
    Check(err?.Contains("profil ayarlarından") == true, "site baglantisi: izin vermeyen uyeye ayarlari soyler");
    var vb = (await Send(HttpMethod.Post, "/api/token", J($$"""{"login":"{{viewer}}","password":"Izleyici-Sifre-1","label":"test"}"""))).GetProperty("token").GetString();
    await Send(HttpMethod.Post, "/api/me/adult", J("""{"show":true,"age":true}"""), vb);
    var am = await SiteMods.GetAsync(new SiteLink(adultId, adultFile));
    var ap = await SiteMods.DownloadAsync(am, null);
    Check(File.Exists(ap), "site baglantisi: izin veren uye yetiskin modu uygulamadan indirir");
    await Account.LogoutAsync();
    return r;
}

// Hesap: token DPAPI ile sifreli saklanir; yerel site aciksa (npm run dev) gercek giris/cikis da denenir.
async Task<List<string>> AccountTests(string work)
{
    var r = new List<string>();
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    Environment.SetEnvironmentVariable("MODKIT_SITE", "http://127.0.0.1:8787");
    Account.StorePath = Path.Combine(work, "account-test", "account.dat"); // gercek hesap dosyasina dokunma
    Check(Account.SafeSite("http://evil.example") == Account.DefaultSite && Account.SafeSite("https://a.example/x") == "https://a.example"
          && Account.SafeSite("http://localhost:8787") == "http://localhost:8787" && Account.SafeSite("javascript:alert(1)") == Account.DefaultSite,
          "hesap: site adresi sadece https ya da localhost olabilir");
    Check(Account.Site == "http://127.0.0.1:8787", "hesap: MODKIT_SITE ile yerel site");
    Check(Account.Current == null, "hesap: kayit yokken girissiz");

    using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    bool up;
    try { up = (await http.GetAsync("http://127.0.0.1:8787/api/me")).IsSuccessStatusCode; } catch { up = false; }
    if (!up) { r.Add("OK   hesap: yerel site kapali, canli giris testi atlandi"); return r; }

    var name = "apptest_" + Guid.NewGuid().ToString("N")[..8];
    // Sitenin adim adim kaydi: once e-posta (bilet), sonra ad + sifre
    var testIp = "10.77." + Random.Shared.Next(255) + "." + Random.Shared.Next(255);
    async Task<System.Net.Http.HttpResponseMessage> PostJson(string path, string body)
    {
        var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, "http://127.0.0.1:8787" + path) { Content = new System.Net.Http.StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        req.Headers.Add("CF-Connecting-IP", testIp);
        return await http.SendAsync(req);
    }
    var ticket = await SignupTicket(http, name + "@ornek.com", testIp);
    Check((await PostJson("/api/register", $$"""{"ticket":"{{ticket}}","name":"{{name}}","password":"uygulama-Sifre-1","terms":true}""")).IsSuccessStatusCode, "hesap: test kullanicisi acildi");

    string? err = null;
    try { await Account.LoginAsync(name, "yanlis-sifre-1"); } catch (AccountException e) { err = e.Message; }
    Check(err == "Kullanıcı adı veya şifre yanlış." && Account.Current == null, "hesap: yanlis sifre anlasilir mesaj verir, kayit olusmaz");

    var u = await Account.LoginAsync(name, "uygulama-Sifre-1");
    var raw = File.ReadAllBytes(Account.StorePath);
    Check(u.Name == name && Account.Current?.Name == name, "hesap: giris yapildi ve kaydedildi");
    Check(!System.Text.Encoding.UTF8.GetString(raw).Contains(name) && !System.Text.Encoding.UTF8.GetString(raw).Contains("token"), "hesap: dosya sifreli (duz metin icermiyor)");
    Check((await Account.RefreshAsync())?.Name == name, "hesap: token sunucuda gecerli");
    // baska bir Windows kullanicisi/bozuk dosya: sessizce girissiz sayilir
    File.WriteAllBytes(Account.StorePath + ".bak", raw);
    File.WriteAllBytes(Account.StorePath, [1, 2, 3]);
    Check(Account.Current == null, "hesap: bozuk dosya girissiz sayilir");
    File.Move(Account.StorePath + ".bak", Account.StorePath, true);

    await Account.LogoutAsync();
    Check(Account.Current == null && !File.Exists(Account.StorePath), "hesap: cikista yerel kayit silinir");
    // sunucuda da kapandi mi? eski tokenla dene
    var stored = System.Text.Json.JsonDocument.Parse(System.Security.Cryptography.ProtectedData.Unprotect(raw, System.Text.Encoding.UTF8.GetBytes("ModKit.account.v1"), System.Security.Cryptography.DataProtectionScope.CurrentUser));
    var me = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, "http://127.0.0.1:8787/api/me");
    me.Headers.Authorization = new("Bearer", stored.RootElement.GetProperty("Token").GetString());
    Check((await (await http.SendAsync(me)).Content.ReadAsStringAsync()).Contains("\"user\":null"), "hesap: cikista sunucudaki oturum da kapanir");
    return r;
}

// 7z/rar/tar arsivleri SharpCompress ile zip'e cevrilir: icerik ve klasorler korunmali.
List<string> ArchiveTests()
{
    var r = new List<string>();
    foreach (var ext in new[] { ".tar", ".tar.gz" })
    {
        var arc = Path.Combine(Path.GetTempPath(), $"modkit_test_{Guid.NewGuid():N}{ext}");
        string? zip = null;
        try
        {
            using (var fs = File.Create(arc))
            using (var body = ext == ".tar" ? (Stream)fs : new GZipStream(fs, CompressionLevel.Fastest))
            using (var tw = new System.Formats.Tar.TarWriter(body, System.Formats.Tar.TarEntryFormat.Ustar))
                foreach (var (name, text) in new[] { ("MyMod/Data/a.esp", "esp"), ("MyMod/readme.txt", "oku") })
                    tw.WriteEntry(new System.Formats.Tar.UstarTarEntry(System.Formats.Tar.TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)) });
            zip = ArchiveConverter.ConvertToZip(arc);
            using var z = ZipFile.OpenRead(zip);
            var got = z.Entries.ToDictionary(e => e.FullName, e => new StreamReader(e.Open()).ReadToEnd());
            r.Add((got.Count == 2 && got.GetValueOrDefault("MyMod/Data/a.esp") == "esp" && got.GetValueOrDefault("MyMod/readme.txt") == "oku" ? "OK   " : "HATA ")
                  + $"arsiv: {ext} zip'e cevrilir, klasor ve icerik korunur ({string.Join(", ", got.Keys)})");
        }
        catch (Exception ex) { r.Add($"HATA arsiv: {ext} donusturme patladi: " + ex.Message); }
        finally { File.Delete(arc); if (zip != null) File.Delete(zip); }
    }
    return r;
}

// Dil dosyalari: hepsi ayni anahtarlari tasir, {0} gibi yer tutucular korunur, bozuk ceviri uygulamayi dusurmez.
List<string> LanguageTests()
{
    var r = new List<string>();
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    static string Holes(string s) => string.Join(",", System.Text.RegularExpressions.Regex.Matches(s, @"(?<!\{)\{(\d+)[^{}]*\}").Select(m => m.Groups[1].Value).OrderBy(x => x));
    var en = L.Load("en");
    Check(en.Count > 300, $"dil: en.json gomulu ve dolu ({en.Count} metin)");
    foreach (var (code, _) in L.Languages.Where(l => l.Code != "tr"))
    {
        var d = L.Load(code);
        var missing = en.Keys.Where(k => string.IsNullOrEmpty(d.GetValueOrDefault(k))).ToList();
        var broken = d.Where(kv => Holes(kv.Key) != Holes(kv.Value)).Select(kv => kv.Key).ToList();
        Check(missing.Count == 0 && d.Count == en.Count, $"dil {code}: tum metinler var" + (missing.Count > 0 ? $" (eksik: {missing[0]})" : ""));
        Check(broken.Count == 0, $"dil {code}: yer tutucular dogru" + (broken.Count > 0 ? $" (bozuk: {broken[0]})" : ""));
    }
    L.Use("en");
    Check(L.T("Kaldır") == "Remove" && L.F("{0} dk önce", 5) == "5 min ago" && L.T("listede olmayan metin") == "listede olmayan metin", "dil: ceviri ve Turkceye geri dusme");
    L.Use("tr");
    Check(L.T("Kaldır") == "Kaldır" && L.Resolve("Türkçe") == "tr" && L.Resolve("xx") is "en" or "tr" or "de" or "ru" or "es", "dil: Turkce ve eski ayar degeri");
    return r;
}

// Kendi basina mod paketi olan klasorler (RimWorld About/About.xml, SMAPI manifest.json) Mods/<paket>/ altina kurulmali.
List<string> PackageTests(string work)
{
    var r = new List<string>();
    void Check(bool ok, string what) => r.Add((ok ? "OK   " : "HATA ") + what);
    try
    {
        // Mod yukleyici (UE4SS) ve script modlari exe klasorune gider, pak klasorune degil
        var ug = Path.Combine(work, "plan-ue");
        File.WriteAllText(Touch(Path.Combine(ug, "PUKEY", "Binaries", "Win64", "PUKEY-Win64-Shipping.exe")), "x");
        File.WriteAllText(Touch(Path.Combine(ug, "PUKEY", "Content", "Paks", "pakchunk0-Windows.pak")), "x");
        File.WriteAllText(Touch(Path.Combine(ug, "PUKEY.exe")), "x");
        var uprof = new GameProfile { Name = "UE", Exe = ["PUKEY-Win64-Shipping.exe"], ModFolder = "Content/Paks/~mods",
            Rules = [new() { Ext = [".pak", ".utoc", ".ucas"], Target = "Content/Paks/~mods" }] };
        var bundle = LayoutAnalyzer.Analyze(ug, uprof, ["dwmapi.dll", "ue4ss/UE4SS.dll", "ue4ss/UE4SS-settings.ini", "ue4ss/LICENSE",
            "ue4ss/Mods/mods.txt", "ue4ss/Mods/LastCall/Scripts/main.lua", "LastCall_P.pak", "README.txt"]);
        string? D(InstallPlan pl, string e) => pl.Files.FirstOrDefault(f => f.Entry == e)?.Dest;
        Check(D(bundle, "dwmapi.dll") == "PUKEY/Binaries/Win64/dwmapi.dll" && D(bundle, "ue4ss/Mods/LastCall/Scripts/main.lua") == "PUKEY/Binaries/Win64/ue4ss/Mods/LastCall/Scripts/main.lua"
              && D(bundle, "LastCall_P.pak") == "PUKEY/Content/Paks/~mods/LastCall_P.pak" && bundle.Confidence == 1 && !bundle.Files.Any(f => f.Entry == "README.txt"),
            "plan: UE4SS'li paket exe klasorune (Binaries/Win64), pak ~mods'a");
        var wrapped = LayoutAnalyzer.Analyze(ug, uprof, ["Last Call/dwmapi.dll", "Last Call/ue4ss/UE4SS.dll", "Last Call/ue4ss/Mods/LastCall/Scripts/main.lua"]);
        Check(D(wrapped, "Last Call/ue4ss/UE4SS.dll") == "PUKEY/Binaries/Win64/ue4ss/UE4SS.dll", "plan: sarmalayici klasorlu UE4SS paketi de exe klasorune");
        var script = LayoutAnalyzer.Analyze(ug, uprof, ["LastCall/Scripts/main.lua", "LastCall/enabled.txt"]);
        Check(D(script, "LastCall/Scripts/main.lua") == "PUKEY/Binaries/Win64/ue4ss/Mods/LastCall/Scripts/main.lua" && D(script, "LastCall/enabled.txt") == "PUKEY/Binaries/Win64/ue4ss/Mods/LastCall/enabled.txt",
            "plan: tek basina UE4SS script modu ue4ss/Mods/<ad>/ altina");
        var enb = Path.Combine(work, "plan-enb");
        File.WriteAllText(Touch(Path.Combine(enb, "SkyrimSE.exe")), "x");
        Directory.CreateDirectory(Path.Combine(enb, "Data"));
        var eplan = LayoutAnalyzer.Analyze(enb, new GameProfile { Name = "S", Exe = ["SkyrimSE.exe"], ModFolder = "Data" }, ["ENB/d3d11.dll", "ENB/enbseries.ini", "ENB/enbseries/a.fx"]);
        Check(D(eplan, "ENB/d3d11.dll") == "d3d11.dll" && D(eplan, "ENB/enbseries/a.fx") == "enbseries/a.fx", "plan: ENB/ReShade gibi proxy DLL'ler exe yanina (Data'ya degil)");

        // Elle ~mods'a konan Unreal modu: ayni adli .pak/.utoc/.ucas tek mod, adi dosya adi
        var ue = Path.Combine(work, "ext-ue");
        foreach (var f in new[] { "Cheat_P.pak", "Cheat_P.utoc", "Cheat_P.ucas", "Ceviri_P.pak" })
            File.WriteAllText(Touch(Path.Combine(ue, "Game", "Content", "Paks", "~mods", f)), "x");
        File.WriteAllText(Touch(Path.Combine(ue, "Game", "Content", "Paks", "pakchunk0-Windows.pak")), "oyun");
        var found = ExistingModScanner.Scan(ue, new GameProfile { Name = "UE", ModFolder = "Content/Paks/~mods" }, new GameState());
        Check(found.Count == 2 && found.Any(m => m.Name == "Cheat_P" && m.RelativeFiles.Count == 3) && found.Any(m => m.Name == "Ceviri_P" && m.RelativeFiles.Count == 1),
            "harici: elle konan Unreal pak modu .pak/.utoc/.ucas tek mod olarak bulunur");
    }
    catch (Exception ex) { r.Add("HATA harici pak testi: " + ex.Message); }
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

    // Bazi aglar GitHub indirmesini birkac MB'ta kesiyor: her istekte 300 KB sonra baglantiyi koparan sunucu
    try
    {
        var data = new byte[1_000_003]; new Random(7).NextBytes(data);
        var port = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); port.Start(); var pn = ((System.Net.IPEndPoint)port.LocalEndpoint).Port; port.Stop();
        using var srv = new System.Net.HttpListener(); srv.Prefixes.Add($"http://127.0.0.1:{pn}/"); srv.Start();
        int hits = 0; bool ranged = false;
        _ = Task.Run(async () =>
        {
            while (srv.IsListening)
            {
                System.Net.HttpListenerContext ctx; try { ctx = await srv.GetContextAsync(); } catch { return; }
                hits++;
                long from = 0;
                if (ctx.Request.Headers["Range"] is { } rg) { ranged = true; from = long.Parse(rg[6..].TrimEnd('-')); ctx.Response.StatusCode = 206; ctx.Response.AddHeader("Content-Range", $"bytes {from}-{data.Length - 1}/{data.Length}"); }
                ctx.Response.ContentLength64 = data.Length - from;
                var chunk = (int)Math.Min(300_000, data.Length - from);
                try { ctx.Response.OutputStream.Write(data, (int)from, chunk); ctx.Response.OutputStream.Flush(); } catch { }
                if (from + chunk < data.Length) ctx.Response.Abort(); else ctx.Response.Close();
            }
        });
        var dst = Path.Combine(Path.GetTempPath(), "modkit-dl-test.bin");
        var got = UpdateChecker.DownloadResumableAsync($"http://127.0.0.1:{pn}/setup.exe", dst, null).GetAwaiter().GetResult();
        Check(ranged && hits >= 4 && File.ReadAllBytes(got).AsSpan().SequenceEqual(data), "guncelleme: baglanti koparsa kaldigi yerden devam eder, dosya eksiksiz");
        File.Delete(got);
        srv.Stop();
    }
    catch (Exception ex) { r.Add("HATA guncelleme indirme testi: " + ex.Message); }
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
