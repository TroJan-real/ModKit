using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ModKit.Core;

public class GameProfile
{
    public string Name { get; set; } = "";
    public string[] Exe { get; set; } = [];
    public string[] Files { get; set; } = [];
    public string ModFolder { get; set; } = "";
    public string RootOffset { get; set; } = ".";
    public string? Note { get; set; }
    public string? SteamAppId { get; set; }
    public string? GogAppId { get; set; }
    public List<ExtRule> Rules { get; set; } = [];
    public string? SourceFile { get; set; }
    /// <summary>Oyuna ozel ayrintili mod bilgisi (profiles/*.json icindeki "modding" blogu). Kaynakli ve dogrulanmis veri.</summary>
    public System.Text.Json.JsonElement? Modding { get; set; }
    [JsonIgnore]
    public bool IsCatalog { get; set; }
}

public class ExtRule
{
    public string[] Ext { get; set; } = [];
    public string Target { get; set; } = "";
}

public class ModEntry
{
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public DateTime AddedAt { get; set; } = DateTime.Now;
    public List<string> Files { get; set; } = [];
}

public class DeployedFile
{
    public string Mod { get; set; } = "";
    public string Method { get; set; } = "copy"; // hardlink | copy
}

public class GameState
{
    public List<ModEntry> Mods { get; set; } = [];
    public Dictionary<string, DeployedFile> Deployed { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Originals { get; set; } = [];
    public List<string> CreatedDirs { get; set; } = [];

    /// <summary>Secili mod profili. Modlarin Enabled bayraklari her zaman bu profilin secimidir.</summary>
    public string ActiveProfile { get; set; } = ModStore.DefaultProfile;
    /// <summary>Profil adi -> o profilde acik modlar. Aktif profilin listesi profil degistirilirken guncellenir.</summary>
    public Dictionary<string, List<string>> Profiles { get; set; } = [];
}

public class DeployResult
{
    public int Linked { get; set; }
    public int Copied { get; set; }
    public int Removed { get; set; }
    public List<string> Conflicts { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public class ConflictItem
{
    public string Dest { get; set; } = "";
    public List<string> Mods { get; set; } = [];
    public string Winner => Mods.Count > 0 ? Mods[^1] : "";
    public string ChainText => string.Join("  <  ", Mods);
}

public class AppSettings
{
    public List<string> Recent { get; set; } = [];
    public List<string> ScanPaths { get; set; } = [];
    public bool ForceCopy { get; set; } = true;
    public bool AutoDeploy { get; set; } = true;
    public bool ConfirmDestructive { get; set; } = true;
    public bool RelativeTimes { get; set; } = true;
    /// <summary>Dil kodu (tr, en, de, ru, es). Bos: Windows dili.</summary>
    public string Language { get; set; } = "";
    public bool ShowSplash { get; set; } = true;
    public bool PlayStartupSound { get; set; } = true;
    public bool AutoScanOnStart { get; set; } = true;
    /// <summary>Oyunlar sayfasindaki kart boyutu: Küçük | Orta | Büyük</summary>
    public string CardSize { get; set; } = "Orta";
    public string Theme { get; set; } = "Turuncu";
    /// <summary>Kendi kütüphane deposu ("kullanici/depo"). Bos ise sadece resmi kaynaklar kullanilir.</summary>
    public string LibraryRepo { get; set; } = "";
    /// <summary>"Bir daha sorma" denen oyunlar (oyun klasoru yolu).</summary>
    public List<string> FrameworkSkipped { get; set; } = [];
    /// <summary>Ilk acilis turu izlendi ya da gecildi; bir daha kendiliginden baslamaz.</summary>
    public bool GuideDone { get; set; }
    /// <summary>Rehber asistan (Kira) sag alt kosede dursun.</summary>
    public bool ShowGuide { get; set; } = true;
}
