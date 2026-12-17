using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ModKit.Core;

namespace ModKit;

/// <summary>Rehber asistan: ilk acilis turu (adimlar, vurgulanan ogeler) ve ara sira konusmalari.</summary>
public partial class MainWindow
{
    FrameworkElement? _guideTarget;
    bool _guideWired;
    bool _guideFollowing;

    /// <summary>Vurgu acikken her karede hedefi izler: sayfa kayma animasyonu, kaydirma ve pencere boyutu dahil.</summary>
    private void FollowGuideTarget(bool on)
    {
        if (on == _guideFollowing) return;
        _guideFollowing = on;
        if (on) CompositionTarget.Rendering += OnGuideFrame;
        else CompositionTarget.Rendering -= OnGuideFrame;
    }

    private void OnGuideFrame(object? sender, EventArgs e) => PositionGuideHighlight();

    /// <summary>PlayIntro sonunda: ilk acilissa turu baslat, degilse saate gore hos geldin de.</summary>
    private void StartGuideOnLaunch()
    {
        WireGuide();
        // Pencere belirip yerlesince baslasin
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_settings.GuideDone ? 1300 : 900) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            if (!_settings.GuideDone) Guide.StartTour(BuildGuideSteps());
            else KiraSay(GuideLines.Welcome(DateTime.Now), 1, TimeSpan.Zero);
        };
        t.Start();
        ScheduleAmbientChat();
    }

    private void WireGuide()
    {
        if (_guideWired) return;
        _guideWired = true;
        Guide.StepShown += step => HighlightGuideTarget(step?.Target?.Invoke());
        Guide.TourEnded += completed =>
        {
            ShowHomeView("Dashboard");
            _lastKiraChat = DateTime.Now;
            if (_settings.GuideDone) return;
            _settings.GuideDone = true;
            SettingsStore.Save(_settings);
        };
    }

    /// <summary>Ayar kapandiysa hemen gizle (tur suruyorsa dokunma).</summary>
    private void ApplyGuideVisibility()
    {
        if (!_settings.ShowGuide && !Guide.IsTourRunning) Guide.HideNow();
    }

    // ---------- Sohbet: ne zaman konussun ----------

    DateTime _lastKiraChat = DateTime.MinValue;
    string? _kiraLastGame;
    DispatcherTimer? _ambientTimer;

    /// <summary>
    /// Kira bir sey soylesin mi? Ayar kapaliysa, tur bitmediyse, pencere simge durumundaysa, gecmis paneli aciksa,
    /// son konusmadan bu yana minGap gecmediyse ya da zar tutmadiysa (chance) soylemez. force: konusmasini keser.
    /// </summary>
    private bool KiraSay(GuideLines.Line line, double chance, TimeSpan minGap, bool force = false)
    {
        if (!_settings.ShowGuide || !_settings.GuideDone) return false;
        if (WindowState == WindowState.Minimized || ActivityDrawer.Visibility == Visibility.Visible) return false;
        if (DateTime.Now - _lastKiraChat < minGap) return false;
        if (!GuideLines.Chance(chance)) return false;
        if (!Guide.Chat(line.Mood, line.Text, force)) return false;
        _lastKiraChat = DateTime.Now;
        return true;
    }

    /// <summary>Ara sira (7-14 dk'da bir, pencere ondeyken) saate gore bir laf.</summary>
    private void ScheduleAmbientChat()
    {
        _ambientTimer ??= new DispatcherTimer();
        _ambientTimer.Stop();
        _ambientTimer.Interval = TimeSpan.FromMinutes(7 + Random.Shared.NextDouble() * 7);
        _ambientTimer.Tick -= AmbientTick;
        _ambientTimer.Tick += AmbientTick;
        _ambientTimer.Start();
    }

    private void AmbientTick(object? sender, EventArgs e)
    {
        if (IsActive && !_busy) KiraSay(GuideLines.Ambient(DateTime.Now), 0.6, TimeSpan.FromMinutes(3));
        ScheduleAmbientChat();
    }

    /// <summary>Oyun sayfasi acildi: ayni oyuna tekrar tekrar degil, her seferinde de degil.</summary>
    private void KiraOnGameOpened()
    {
        if (_activeGame == null) return;
        var root = _activeGame.GameRoot;
        if (string.Equals(_kiraLastGame, root, StringComparison.OrdinalIgnoreCase)) return;
        _kiraLastGame = root;
        KiraSay(GuideLines.Game(_activeGame.Profile), 0.45, TimeSpan.FromSeconds(45));
    }

    private void KiraOnLaunch(string game) =>
        KiraSay(GuideLines.Launch(game, DateTime.Now), 0.9, TimeSpan.Zero, force: true);

    private void StartGuideTour_Click(object sender, RoutedEventArgs e)
    {
        WireGuide();
        if (ActivityDrawer.Visibility == Visibility.Visible) ActivityDrawer.Visibility = Visibility.Collapsed;
        Guide.StartTour(BuildGuideSteps());
    }

    private List<GuideStep> BuildGuideSteps() =>
    [
        new("wave", L.T("Selam!"),
            L.T("Ben Kira, ModKit'e hoş geldin! İlk defa açtığını gördüm. Bir dakikada her şeyi göstereyim, istersen 'Turu geç' de."),
            () => ShowHomeView("Dashboard")),

        new("point", L.T("Ana sayfa"),
            L.T("'Oyun Seç & Tara' bilgisayarındaki Steam, GOG ve Epic oyunlarını bulur. Listede olmayan bir oyun için '+ Klasörden Oyun Ekle' ile klasörünü göster."),
            () => ShowHomeView("Dashboard"), () => DashQuickActions),

        new("think", L.T("Oyunlar"),
            L.T("ModKit 600'den fazla oyunu kendiliğinden tanır. Yeni bir oyun kurduysan '↻ Diski Tara' ile listeyi yenile."),
            () => ShowHomeView("Games"), () => BtnScanGames),

        new("happy", L.T("Mod kurmak"),
            L.T("Bir oyun kartına tıkla, o oyunun mod sayfası açılır. Modu .zip, .7z ya da .rar olarak oraya sürükleyip bırakman yeterli!"),
            () => ShowHomeView("Games"), () => GamesGrid),

        new("surprised", L.T("Kurulum planı"),
            L.T("Kurmadan önce her dosyanın nereye gideceğini tek tek gösteririm. Seçenekli (FOMOD) modlarda durup sana sorarım, kafama göre bir şey yapmam."),
            () => ShowHomeView("Games")),

        new("wink", L.T("Dağıt ve geri al"),
            L.T("Modları açıp kapattıktan sonra '✓ Dağıt' de, oyuna yansısın. Bir şey bozulursa '↺ Geri Al' oyunu ilk haline döndürür. Orijinal dosyalar hep yedekli, merak etme."),
            () => ShowHomeView("Games")),

        new("shy", L.T("Sağlık ve çakışmalar"),
            L.T("Oyun sayfasının solunda 'Çakışmalar' ve 'Sağlık Raporu' var. BepInEx, SKSE gibi bir mod yükleyici eksikse orada söylerim, tek tıkla kurarım."),
            () => ShowHomeView("Games")),

        new("smile", L.T("İşlem geçmişi"),
            L.T("Yaptığım her işlem bu zilde durur. Yeni sürüm çıkınca da üstünde kırmızı nokta yanar."),
            () => ShowHomeView("Dashboard"), () => BtnBell),

        new("point", L.T("Ayarlar"),
            L.T("Dili, temayı ve tarama klasörlerini buradan değiştirebilirsin. Bu turu da buradan tekrar başlatabilirsin."),
            () => ShowHomeView("Settings"), () => GuideSettingsRow),

        new("happy", L.T("Hepsi bu kadar!"),
            L.T("İyi modlamalar! Ara sıra çıkıp bir şeyler söylerim. Turu Ayarlar'dan istediğin zaman tekrar başlatabilirsin."),
            () => ShowHomeView("Dashboard")),
    ];

    // ---------- Vurgu cercevesi ----------

    private void HighlightGuideTarget(FrameworkElement? target)
    {
        _guideTarget = target;
        GuideHighlight.BeginAnimation(OpacityProperty, null);
        if (target == null || !target.IsVisible)
        {
            GuideHighlight.Visibility = Visibility.Collapsed;
            FollowGuideTarget(false);
            return;
        }
        target.BringIntoView();
        GuideHighlight.Visibility = Visibility.Visible;
        PositionGuideHighlight();
        FollowGuideTarget(true);
        // Yavasca nabiz gibi atar: dikkat ceker ama goz yormaz
        GuideHighlight.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.45, TimeSpan.FromSeconds(0.9))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
    }

    private void PositionGuideHighlight()
    {
        if (_guideTarget == null || GuideHighlight.Visibility != Visibility.Visible) return;
        if (!_guideTarget.IsVisible || !_guideTarget.IsDescendantOf(RootGrid)) { GuideHighlight.Visibility = Visibility.Collapsed; FollowGuideTarget(false); return; }
        try
        {
            const double pad = 6;
            var r = _guideTarget.TransformToAncestor(RootGrid).TransformBounds(new Rect(_guideTarget.RenderSize));
            var left = r.X - pad; var top = r.Y - pad; var w = r.Width + pad * 2; var h = r.Height + pad * 2;
            if (Math.Abs(System.Windows.Controls.Canvas.GetLeft(GuideHighlight) - left) < 0.5 &&
                Math.Abs(System.Windows.Controls.Canvas.GetTop(GuideHighlight) - top) < 0.5 &&
                Math.Abs(GuideHighlight.Width - w) < 0.5 && Math.Abs(GuideHighlight.Height - h) < 0.5) return;
            System.Windows.Controls.Canvas.SetLeft(GuideHighlight, left);
            System.Windows.Controls.Canvas.SetTop(GuideHighlight, top);
            GuideHighlight.Width = w;
            GuideHighlight.Height = h;
        }
        catch (InvalidOperationException)
        {
            GuideHighlight.Visibility = Visibility.Collapsed;
            FollowGuideTarget(false);
        }
    }
}
