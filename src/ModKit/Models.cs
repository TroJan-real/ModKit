namespace ModKit;

/// <summary>Bir oyunun nasıl tanınacağını ve modların nereye gideceğini anlatan profil.</summary>
public class GameProfile
{
    public string Name { get; set; } = "";
    /// <summary>Bu exe'lerden biri klasörde bulunmalı.</summary>
    public string[] Exe { get; set; } = [];
    /// <summary>Oyun kökünde bu dosya/klasörlerin hepsi olmalı.</summary>
    public string[] Files { get; set; } = [];
    /// <summary>Oyun köküne göre mod klasörü. Boşsa doğrudan kök.</summary>
    public string ModFolder { get; set; } = "";
    /// <summary>Exe'nin bulunduğu klasörden oyun köküne göreli yol (örn. "../.."). Exe alt klasördeyse lazım.</summary>
    public string RootOffset { get; set; } = ".";
    public string? Note { get; set; }
    /// <summary>Mağaza kimlikleri (ileride otomatik tarama için).</summary>
    public string? SteamAppId { get; set; }
    public string? GogAppId { get; set; }
    /// <summary>Klasörsüz (düz) dosyalar için uzantıya göre hedef klasör kuralları.</summary>
    public List<ExtRule> Rules { get; set; } = [];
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
    /// <summary>Oyun köküne göre hedef yollar ('/' ayraçlı). Staging klasörü bu yapıyı birebir yansıtır.</summary>
    public List<string> Files { get; set; } = [];
}

public class DeployedFile
{
    public string Mod { get; set; } = "";
    public string Method { get; set; } = "copy"; // hardlink | copy
}

public class GameState
{
    /// <summary>Liste sırası = öncelik. Sonradaki kazanır.</summary>
    public List<ModEntry> Mods { get; set; } = [];
    public Dictionary<string, DeployedFile> Deployed { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Mod yüzünden yedeğe alınan orijinal oyun dosyaları.</summary>
    public List<string> Originals { get; set; } = [];
    /// <summary>Dağıtım sırasında bizim oluşturduğumuz klasörler.</summary>
    public List<string> CreatedDirs { get; set; } = [];
}

public class DeployResult
{
    public int Linked { get; set; }
    public int Copied { get; set; }
    public int Removed { get; set; }
    public List<string> Conflicts { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}
