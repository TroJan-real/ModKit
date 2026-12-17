using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModKit.Core;

namespace ModKit;

/// <summary>
/// Kira'nin sohbet cumleleri. Metinler L.T / L.F ile cevrilir (anahtar Turkce metnin kendisi; tools/i18n.py bulur).
/// Her cumle (duygu, metin). Ayni havuzdan arka arkaya ayni cumle gelmez.
/// </summary>
public static class GuideLines
{
    static readonly Random Rng = new();
    static readonly Dictionary<string, string> LastPick = new();

    public readonly record struct Line(string Mood, string Text);

    static Line Pick(string pool, IReadOnlyList<Line> lines)
    {
        if (lines.Count == 1) return lines[0];
        LastPick.TryGetValue(pool, out var last);
        var options = lines.Where(l => l.Text != last).ToList();
        var line = options[Rng.Next(options.Count)];
        LastPick[pool] = line.Text;
        return line;
    }

    public static bool Chance(double p) => Rng.NextDouble() < p;

    /// <summary>Gunun saatine gore: sabah 5-11, oglen 11-17, aksam 17-22, gece 22-5.</summary>
    static string Period(DateTime now) => now.Hour switch
    {
        >= 5 and < 11 => "morning",
        >= 11 and < 17 => "day",
        >= 17 and < 22 => "evening",
        _ => "night",
    };

    public static bool IsLate(DateTime now) => now.Hour is >= 0 and < 5;

    // ---------- Acilista hos geldin ----------

    public static Line Welcome(DateTime now)
    {
        var lines = Period(now) switch
        {
            "morning" => new List<Line>
            {
                new("wave", L.T("Günaydın! Bugün hangi oyunu modluyoruz?")),
                new("happy", L.T("Günaydın! Kahveni aldıysan başlayalım.")),
            },
            "day" => new List<Line>
            {
                new("wave", L.T("Selam, tekrar hoş geldin!")),
                new("wink", L.T("İyi günler! Öğlen arası biraz mod mu kuruyoruz?")),
            },
            "evening" => new List<Line>
            {
                new("happy", L.T("İyi akşamlar! Akşam oyunu için hazır mıyız?")),
                new("wave", L.T("Hoş geldin! Akşamın en güzel işi: mod kurmak.")),
            },
            _ => new List<Line>
            {
                new("sleepy", L.T("Bu saatte mi? Peki… Hoş geldin, ama çok geç kalma.")),
                new("sleepy", L.T("Gözlerim kapanıyor ama buradayım. Hoş geldin!")),
            },
        };
        if (now.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday && Period(now) != "night")
            lines.Add(new("happy", L.T("Hafta sonu! Bütün gün mod kurabiliriz.")));
        return Pick("welcome", lines);
    }

    // ---------- Ara sira, saate gore ----------

    public static Line Ambient(DateTime now)
    {
        var lines = new List<Line>
        {
            new("think", L.T("Bir mod çalışmıyorsa 'Sağlık Raporu'na bak, cevap çoğu zaman oradadır.")),
            new("point", L.T("Biliyor muydun? '↺ Geri Al' oyunu tek tıkla ilk haline döndürür.")),
            new("think", L.T("Çok mod kurduysan 'Çakışmalar' sayfası hangisinin kazandığını gösterir.")),
            new("smile", L.T("Ben buradayım, sessizce izliyorum…")),
        };
        switch (Period(now))
        {
            case "morning":
                lines.Add(new("happy", L.T("Sabah sabah mod kurmak… Bunu sevdim.")));
                break;
            case "day":
                lines.Add(new("smile", L.T("Biraz mola verip esneyelim mi? Ben bekliyorum.")));
                break;
            case "evening":
                lines.Add(new("wink", L.T("Akşam oldu. Oyunu açmadan önce '✓ Dağıt'ı unutma!")));
                break;
            default:
                lines.Clear(); // gece sadece uykulu laflar
                lines.Add(new("sleepy", L.F("Saat {0} oldu… Yarın uyanabilecek misin?", now.ToString("HH:mm"))));
                lines.Add(new("smile", L.T("Gece modlamak ayrı keyif ama su içmeyi unutma.")));
                lines.Add(new("sleepy", L.T("Hıhh… Uyumadım, sadece gözlerimi dinlendiriyordum!")));
                break;
        }
        return Pick("ambient", lines);
    }

    // ---------- Oyun acilinca ----------

    /// <summary>Profil dosyasinin adindan (ör. "skyrim-se") oyuna ozel laf; yoksa genel.</summary>
    public static Line Game(GameProfile profile)
    {
        var id = Path.GetFileNameWithoutExtension(profile.SourceFile ?? "").ToLowerInvariant();
        var special = Special(id);
        if (special is { } s && Chance(0.7)) return s;

        var name = profile.Name;
        return Pick("game", new List<Line>
        {
            new("happy", L.F("{0}! Güzel seçim.", name)),
            new("think", L.F("{0} mu? Hadi bakalım, hangi modları kuruyoruz?", name)),
            new("wink", L.F("Oo, {0}. Bunu ben de severim.", name)),
            new("point", L.F("{0} için modu buraya sürükleyip bırakman yeterli, gerisi bende.", name)),
        });
    }

    static Line? Special(string id)
    {
        bool Is(params string[] prefixes) => prefixes.Any(p => id.StartsWith(p, StringComparison.Ordinal));

        if (Is("skyrim")) return new("wink", L.T("Skyrim! SKSE eksikse 'Sağlık Raporu' söyler. Bir de dizine ok yeme."));
        if (Is("stardew")) return new("happy", L.T("Stardew Valley! SMAPI hazır, tarlayı sulamayı unutma."));
        if (Is("valheim")) return new("wink", L.T("Valheim! BepInEx'i ben hallederim, sen ormana dikkat et."));
        if (Is("witcher", "the-witcher")) return new("happy", L.T("Witcher mı? Gwent oynamayı unutma!"));
        if (Is("cyberpunk")) return new("wink", L.T("Night City'ye hoş geldin! Mod sırası önemli, çakışmalara bir bak."));
        if (Is("fallout")) return new("surprised", L.T("Fallout! Sığınak kapısı açılıyor… Modlarını dikkatli seç."));
        if (Is("baldur-s-gate-3")) return new("happy", L.T("Baldur's Gate 3! Zar at bakalım… Kritik başarı!"));
        if (Is("elden-ring")) return new("surprised", L.T("Elden Ring mi?! Bol şans… Çok ölürsen üzülme."));
        if (Is("rimworld")) return new("think", L.T("RimWorld! Kolonistlerine iyi bak. Burada mod sırası çok önemli."));
        if (Is("minecraft")) return new("happy", L.T("Minecraft! Blok blok modlayalım."));
        if (Is("terraria")) return new("happy", L.T("Terraria! Boss'lar seni bekliyor."));
        if (Is("lethal-company")) return new("surprised", L.T("Lethal Company… Kotayı tutturabilecek misiniz?"));
        if (Is("palworld")) return new("smile", L.T("Palworld! Pal'lerine iyi davran, tamam mı?"));
        if (Is("hollow-knight")) return new("smile", L.T("Hollow Knight… Zor oyun ama sen yaparsın."));
        if (Is("doki-doki")) return new("shy", L.T("Doki Doki… Hmm, bu oyunu nedense pek sevmiyorum."));
        if (Is("ultrakill")) return new("surprised", L.T("ULTRAKILL! Bu hızda ben sadece izlerim."));
        if (Is("the-sims")) return new("wink", L.T("Sims! Kimseyi havuzda merdivensiz bırakma, tamam mı?"));
        if (Is("subnautica")) return new("surprised", L.T("Subnautica… Derin sulara dikkat."));
        if (Is("monster-hunter")) return new("happy", L.T("Monster Hunter! Av başlasın!"));
        if (Is("risk-of-rain")) return new("happy", L.T("Risk of Rain! Eşyaları yığmaya hazır mısın?"));
        return null;
    }

    // ---------- Oyun baslatilinca ----------

    public static Line Launch(string game, DateTime now)
    {
        if (IsLate(now) && Chance(0.6))
            return new("sleepy", L.F("{0} açılıyor… Ama saat {1} oldu, çok geç kalma!", game, now.ToString("HH:mm")));
        return Pick("launch", new List<Line>
        {
            new("wave", L.F("{0} açılıyor! İyi eğlenceler.", game)),
            new("happy", L.T("Başlatıyorum… Biraz sürebilir, sabırlı ol!")),
            new("wink", L.F("Hadi bakalım, {0} geliyor!", game)),
            new("smile", L.T("Modlar hazır, oyun açılıyor. Bir şey olursa buradayım.")),
        });
    }

    // ---------- Mod islemlerinden sonra ----------

    public static Line Installed(int count) => Pick("installed", new List<Line>
    {
        new("happy", count == 1 ? L.T("Tamamdır, mod kuruldu!") : L.F("Tamamdır, {0} mod kuruldu!", count)),
        new("wink", L.T("Mod yerleşti. Oyunu açınca görürsün!")),
    });

    public static Line InstallFailed() => new("sad", L.T("Bazı modlar kurulamadı… Hata penceresine bir bak, birlikte çözeriz."));

    public static Line Deployed() => Pick("deployed", new List<Line>
    {
        new("wink", L.T("Dağıttım! Oyun artık modlu.")),
        new("happy", L.T("Hepsi yerinde. Hadi oyunu aç!")),
    });

    public static Line Purged() => new("smile", L.T("Oyun ilk haline döndü. Tertemiz!"));
}
