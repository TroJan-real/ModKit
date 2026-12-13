using System.Globalization;
using System.Text.Json;

namespace ModKit.Core;

/// <summary>
/// Ceviri. Anahtar Turkce metnin kendisidir: L.T("Hazır") Turkcede aynen doner, diger dillerde
/// gomulu lang/&lt;kod&gt;.json'dan karsiligi gelir; karsiligi yoksa Turkce kalir.
/// </summary>
public static class L
{
    public static readonly (string Code, string Name)[] Languages =
        [("tr", "Türkçe"), ("en", "English"), ("de", "Deutsch"), ("ru", "Русский"), ("es", "Español")];

    static Dictionary<string, string> _map = new();
    public static string Code { get; private set; } = "tr";

    /// <summary>Ayardaki degeri dil koduna cevirir: bos = Windows dili (desteklenmiyorsa Ingilizce), eski "Türkçe" = tr.</summary>
    public static string Resolve(string? setting)
    {
        var s = (setting ?? "").Trim();
        if (s.Equals("Türkçe", StringComparison.OrdinalIgnoreCase)) return "tr";
        if (Languages.Any(l => l.Code == s)) return s;
        var os = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Languages.Any(l => l.Code == os) ? os : "en";
    }

    public static void Use(string? setting)
    {
        Code = Resolve(setting);
        _map = Code == "tr" ? new() : Load(Code);
    }

    public static Dictionary<string, string> Load(string code)
    {
        using var s = typeof(L).Assembly.GetManifestResourceStream($"ModKit.lang.{code}.json");
        return s == null ? new() : JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? new();
    }

    public static bool Has(string tr) => _map.ContainsKey(tr);

    public static string T(string tr) => _map.TryGetValue(tr, out var v) && v.Length > 0 ? v : tr;

    public static string F(string tr, params object?[] args)
    {
        try { return string.Format(T(tr), args); }
        catch (FormatException) { return string.Format(tr, args); } // bozuk ceviri uygulamayi dusurmesin
    }
}
