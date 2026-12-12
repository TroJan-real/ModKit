using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace ModKit;

/// <summary>
/// Renk temalari. Theme.xaml'daki koyu yuzey fircalari (Bg*, Surface*, BorderSubtle) temanin tonuna kaydirilir,
/// vurgu fircalari temanin rengiyle yeniden kurulur. XAML her yerde DynamicResource kullandigi icin degisiklik aninda gorunur.
/// </summary>
public static class Themes
{
    public record Theme(string Name, int Dr, int Dg, int Db, double Scale, string Accent, string Hover, string Light, string Deep, string Second);

    public static readonly Theme[] All =
    [
        new("Turuncu",      0,  0,  0, 1.00, "#D97724", "#EA8834", "#F59E3B", "#D9531E", "#7C5CFF"),
        new("Gece Mavisi", -4,  1, 12, 1.00, "#3B82F6", "#5B95F8", "#60A5FA", "#1D4ED8", "#22D3EE"),
        new("Orman",       -3,  6,  0, 1.00, "#1F9D63", "#27B574", "#4ADE80", "#15803D", "#A3E635"),
        new("Ametist",      5, -2, 11, 1.00, "#8B5CF6", "#9D77F8", "#A78BFA", "#6D28D9", "#EC4899"),
        new("Kızıl",       10, -2, -2, 1.00, "#E5484D", "#EE6468", "#F87171", "#B91C1C", "#F59E0B"),
        new("Gece",         0,  0,  0, 0.55, "#D97724", "#EA8834", "#F59E3B", "#D9531E", "#7C5CFF"),
    ];

    public static Theme Find(string? name) => All.FirstOrDefault(t => t.Name == name) ?? All[0];

    static Dictionary<string, Color>? _surfaces; // Theme.xaml'daki ozgun yuzey renkleri

    public static void Apply(string? name)
    {
        var t = Find(name);
        var res = Application.Current.Resources;
        _surfaces ??= res.MergedDictionaries
            .SelectMany(d => d.Keys.OfType<string>().Select(k => (k, v: d[k])))
            .Where(x => x.v is SolidColorBrush && (x.k.StartsWith("Bg") || x.k.StartsWith("Surface") || x.k == "BorderSubtleBrush"))
            .ToDictionary(x => x.k, x => ((SolidColorBrush)x.v).Color);

        foreach (var (key, c) in _surfaces)
            res[key] = Freeze(new SolidColorBrush(Shift(c, t)));

        Color accent = Hex(t.Accent), light = Hex(t.Light), deep = Hex(t.Deep);
        res["AccentOrangeBrush"] = Freeze(new SolidColorBrush(accent));
        res["AccentOrangeHoverBrush"] = Freeze(new SolidColorBrush(Hex(t.Hover)));
        res["AccentLightBrush"] = Freeze(new SolidColorBrush(light));
        res["AccentGradientBrush"] = Gradient(new(1, 1), (light, 0), (deep, 1));
        res["CardOrangeBrush"] = Gradient(new(1, 1), (Mix(accent, Colors.White, 0.05), 0), (Mix(accent, Colors.Black, 0.25), 1));
        res["TitleAccentBrush"] = Gradient(new(1, 0), (deep, 0), (light, 0.35), (Hex(t.Second), 1));
        res["NavActiveGlowBrush"] = Gradient(new(1, 0), (Color.FromArgb(0x33, accent.R, accent.G, accent.B), 0), (Color.FromArgb(0, accent.R, accent.G, accent.B), 1));
        var canvas = Shift(Hex("#1F1F23"), t);
        res["HeroBrush"] = Gradient(new(1, 1), (Mix(canvas, accent, 0.12), 0), (Shift(Hex("#262230"), t), 0.55), (Shift(Hex("#1F2128"), t), 1));
    }

    static Color Shift(Color c, Theme t) => Color.FromRgb(
        Clamp(c.R * t.Scale + t.Dr), Clamp(c.G * t.Scale + t.Dg), Clamp(c.B * t.Scale + t.Db));

    public static Color CanvasOf(Theme t) => Shift(Hex("#1F1F23"), t);

    public static Color Hex(string h) => (Color)ColorConverter.ConvertFromString(h);

    static Color Mix(Color a, Color b, double k) => Color.FromRgb(
        Clamp(a.R + (b.R - a.R) * k), Clamp(a.G + (b.G - a.G) * k), Clamp(a.B + (b.B - a.B) * k));

    static byte Clamp(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

    static Brush Gradient(Point end, params (Color c, double o)[] stops) =>
        Freeze(new LinearGradientBrush(new GradientStopCollection(stops.Select(s => new GradientStop(s.c, s.o))), new Point(0, 0), end));

    static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }
}
