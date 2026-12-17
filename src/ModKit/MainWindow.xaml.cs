using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using ModKit.Core;

namespace ModKit;

public partial class MainWindow : Window
{
    private readonly string _profilesDir = Path.Combine(AppContext.BaseDirectory, "profiles");
    private AppSettings _settings = new();
    private List<GameProfile> _profiles = [];
    private List<DetectionResult> _detectedGames = [];
    private List<DetectedExternalMod> _externalMods = [];
    private DetectionResult? _activeGame;
    private string? _writeWarning;
    private FrameworkManager? _frameworks;
    private readonly HashSet<string> _frameworkAsked = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _activityLog = [];

    private static readonly string[] Palette =
    [
        "#C86D1F", "#2E7D32", "#1D56B8", "#7B1FA2", "#00838F", "#AD1457"
    ];

    public MainWindow() : this(SettingsStore.Load(), GameDetector.LoadProfiles(Path.Combine(AppContext.BaseDirectory, "profiles")))
    {
    }

    /// <summary>Acilis ekrani ayarlari ve profilleri onceden yukler, burada hazir olarak gelir.</summary>
    public MainWindow(AppSettings settings, List<GameProfile> profiles)
    {
        InitializeComponent();
        LoadAll(settings, profiles);
    }

    /// <summary>Pencere gosterilmeden hemen once: icerigi saydam yap, PlayIntro ile belirsin.</summary>
    public void PrepareIntro()
    {
        RootGrid.Opacity = 0;
        RootGrid.RenderTransformOrigin = new Point(0.5, 0.5);
        RootGrid.RenderTransform = new ScaleTransform(0.985, 0.985);
    }

    public void PlayIntro()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        RootGrid.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
        if (RootGrid.RenderTransform is ScaleTransform st)
        {
            var grow = new DoubleAnimation(0.985, 1, TimeSpan.FromMilliseconds(480)) { EasingFunction = ease };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }
        StartGuideOnLaunch();
    }

    private void LoadAll(AppSettings settings, List<GameProfile> profiles)
    {
        _settings = settings;
        _profiles = profiles;

        ApplySettingsToUi();
        var v = typeof(MainWindow).Assembly.GetName().Version;
        TxtAppVersion.Text = v == null ? "ModKit" : $"ModKit {v.Major}.{v.Minor}.{v.Build}";

        RefreshProfilesUi();
        RefreshAddedGamesUi();
        if (_settings.AutoScanOnStart) ScanLibrariesAsync();
        ShowHomeView("Dashboard");
        StartUpdateChecks();
    }

    // ---- Guncelleme bildirimi: acilistan 5 sn sonra ve her 6 saatte bir GitHub'daki son release'e bakar ----
    private UpdateInfo? _update;
    private DispatcherTimer? _updateTimer;
    private bool _updating;

    private void StartUpdateChecks()
    {
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(6);
            var info = await UpdateChecker.CheckAsync();
            if (info == null || info.Version == _update?.Version) return;
            _update = info;
            TxtUpdate.Text = L.F("Yeni sürüm {0} · Güncelle", info.Version);
            BtnUpdate.ToolTip = L.F("Kurulu sürüm: {0}", UpdateChecker.Current);
            BtnUpdate.Visibility = Visibility.Visible;
            BellDot.Visibility = Visibility.Visible;
            Log(L.F("Yeni sürüm var: ModKit {0}. Sağ alttaki 'Güncelle' ile kurabilirsin.", info.Version));
        };
        _updateTimer.Start();
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_update is not { } info || _updating) return;
        var notes = info.Notes.Length > 600 ? info.Notes[..600] + "…" : info.Notes;
        if (info.SetupUrl == null)
        {
            if (MessageBox.Show(this, L.F("ModKit {0} yayınlandı.\n\n{1}\n\nİndirme sayfası açılsın mı?", info.Version, notes), L.T("Güncelleme"),
                    MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(info.PageUrl) { UseShellExecute = true });
            return;
        }
        if (_busy) { Log(L.T("Önce süren mod işleminin bitmesini bekle.")); return; }
        if (MessageBox.Show(this, L.F("ModKit {0} indirilip kurulsun mu? (Kurulu: {1})\n\n{2}\n\nModKit kurulum için kapanacak; modların ve ayarların korunur.", info.Version, UpdateChecker.Current, notes),
                L.T("Güncelleme"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _updating = true;
        BtnUpdate.IsEnabled = false;
        try
        {
            var setup = await UpdateChecker.DownloadSetupAsync(info, new Progress<int>(p => TxtUpdate.Text = L.F("İndiriliyor %{0}", p)));
            Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true });
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            Log(L.F("Güncelleme indirilemedi: {0}", ex.Message));
            TxtUpdate.Text = L.F("Yeni sürüm {0} · Tekrar dene", info.Version);
            BtnUpdate.IsEnabled = true;
            _updating = false;
        }
    }

    /// <summary>Ayar degerlerini Ayarlar sayfasindaki kontrollere yazar (acilista ve sifirlamada).</summary>
    private bool _applyingSettings;

    private void ApplySettingsToUi()
    {
        _applyingSettings = true;
        ChkSettingForceCopy.IsChecked = _settings.ForceCopy;
        TxtLibraryRepo.Text = _settings.LibraryRepo;
        ChkSettingAutoDeploy.IsChecked = _settings.AutoDeploy;
        ChkSettingConfirm.IsChecked = _settings.ConfirmDestructive;
        ChkSettingRelativeTimes.IsChecked = _settings.RelativeTimes;
        ChkSettingShowSplash.IsChecked = _settings.ShowSplash;
        ChkSettingStartupSound.IsChecked = _settings.PlayStartupSound;
        ChkSettingAutoScan.IsChecked = _settings.AutoScanOnStart;
        ChkSettingGuide.IsChecked = _settings.ShowGuide;
        (_settings.CardSize switch { "Küçük" => RbCardSmall, "Büyük" => RbCardLarge, _ => RbCardMedium }).IsChecked = true;
        BuildThemePicker();
        BuildLanguagePicker();
        _applyingSettings = false;
        _ = RefreshAccountAsync();
        UpdateStatusBarMethod();
    }

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
        _activityLog.Insert(0, line);
        if (_activityLog.Count > 50) _activityLog.RemoveAt(_activityLog.Count - 1);
        ActivityLogList.ItemsSource = null;
        ActivityLogList.ItemsSource = _activityLog;
        TxtStatusMessage.Text = msg;
    }

    private void UpdateStatusBarMethod()
    {
        TxtDeployMethodBadge.Text = _settings.ForceCopy
            ? L.T("Dağıtım: Sadece Kopya")
            : L.T("Dağıtım: Otomatik (Hardlink / Kopya)");
    }

    private bool _scanning;

    private async void ScanLibrariesAsync()
    {
        if (_scanning) return;
        _scanning = true;
        BtnScanGames.IsEnabled = false;
        ScanProgressBar.Value = 0;
        ShowScanProgress(0, L.T("Kütüphaneler aranıyor…"));

        try
        {
            var progress = new Progress<(double Fraction, string Status)>(p => ShowScanProgress(p.Fraction, p.Status));
            var scanned = await Task.Run(() => GameDetector.ScanInstalledGames(_profiles, _settings.ScanPaths, progress));

            _detectedGames = scanned;
            RefreshGamesViewLists();
            TxtDashDetectedSummary.Text = scanned.Count > 0
                ? L.F("Diskte {0} kurulu oyun algılandı", scanned.Count)
                : L.T("Steam, GOG ve diskteki oyunları tara");

            ShowScanProgress(1, L.F("Tamamlandı: {0} kurulu oyun bulundu", scanned.Count));
            await Task.Delay(1500);
        }
        catch (Exception ex)
        {
            Log(L.F("Tarama hatası: {0}", ex.Message));
        }
        finally
        {
            ScanProgressPanel.Visibility = Visibility.Collapsed;
            BtnScanGames.IsEnabled = true;
            _scanning = false;
        }
    }

    private void ShowScanProgress(double fraction, string status)
    {
        if (!_scanning) return; // gec gelen ilerleme mesajlari paneli tekrar acmasin
        ScanProgressPanel.Visibility = Visibility.Visible;
        TxtScanStatus.Text = status;
        TxtScanPercent.Text = $"{(int)Math.Round(fraction * 100)}%";
        ScanProgressBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
            new DoubleAnimation(fraction * 100, TimeSpan.FromMilliseconds(180)));
    }

    // ---------- Smooth Animations ----------
    private static void AnimateViewIn(UIElement view)
    {
        view.Visibility = Visibility.Visible;
        view.Opacity = 0;

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        view.BeginAnimation(OpacityProperty, fade);

        if (view.RenderTransform is TranslateTransform tt)
        {
            tt.Y = 12;
            var slide = new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(210))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            tt.BeginAnimation(TranslateTransform.YProperty, slide);
        }
    }

    // ---------- Window Controls ----------
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleActivity_Click(object sender, RoutedEventArgs e)
    {
        BellDot.Visibility = Visibility.Collapsed;
        if (ActivityDrawer.Visibility == Visibility.Visible)
        {
            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140));
            fadeOut.Completed += (_, _) => ActivityDrawer.Visibility = Visibility.Collapsed;
            ActivityDrawer.BeginAnimation(OpacityProperty, fadeOut);
        }
        else
        {
            if (!Guide.IsTourRunning) Guide.HideNow(); // gecmis paneli ayni koseyi kullaniyor, Kira o sirada konusmaz
            AnimateViewIn(ActivityDrawer);
        }
    }

    // ---------- Navigation ----------
    private void BackToHome_Click(object sender, RoutedEventArgs e)
    {
        _activeGame = null;
        ShowHomeView("Dashboard");
    }

    private void NavHome_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string target)
            ShowHomeView(target);
    }

    private void NavGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string target)
            ShowGameView(target);
    }

    private void ShowHomeView(string tab)
    {
        _activeGame = null;
        HomeSidebar.Visibility = Visibility.Visible;
        GameSidebar.Visibility = Visibility.Collapsed;
        BtnTitleBack.Visibility = Visibility.Collapsed;
        BtnRailHome.Tag = "Active";
        TxtBreadcrumb.Text = tab switch
        {
            "Games" => L.T("Ana Sayfa  ›  Oyunlar"),
            "Profiles" => L.T("Ana Sayfa  ›  Profiller"),
            "Settings" => L.T("Ana Sayfa  ›  Ayarlar"),
            _ => L.T("Ana Sayfa")
        };

        HideAllViews();
        NavDashboard.Tag = tab == "Dashboard" ? "Active" : null;
        NavGames.Tag = tab == "Games" ? "Active" : null;
        NavProfiles.Tag = tab == "Profiles" ? "Active" : null;
        NavSettings.Tag = tab == "Settings" ? "Active" : null;

        switch (tab)
        {
            case "Games":
                RefreshGamesViewLists();
                AnimateViewIn(ViewGames);
                break;
            case "Profiles":
                RefreshProfilesUi();
                AnimateViewIn(ViewProfiles);
                break;
            case "Settings":
                ScanPathsList.ItemsSource = null;
                ScanPathsList.ItemsSource = _settings.ScanPaths;
                UpdateCacheSizeText();
                AnimateViewIn(ViewSettings);
                break;
            default:
                AnimateViewIn(ViewDashboard);
                break;
        }

        RefreshAddedGamesUi();
    }

    private void ShowGameView(string tab)
    {
        if (_activeGame == null) return;
        HomeSidebar.Visibility = Visibility.Collapsed;
        GameSidebar.Visibility = Visibility.Visible;
        BtnTitleBack.Visibility = Visibility.Visible;
        BtnRailHome.Tag = null;
        TxtBreadcrumb.Text = _activeGame.Profile.Name;

        HideAllViews();
        NavGameMods.Tag = tab == "Mods" ? "Active" : null;
        NavGameConflicts.Tag = tab == "Conflicts" ? "Active" : null;
        NavGameFiles.Tag = tab == "Files" ? "Active" : null;
        NavGameHealth.Tag = tab == "Health" ? "Active" : null;
        NavGameSettings.Tag = tab == "GameSettings" ? "Active" : null;

        RefreshActiveGameWorkspace();
        ScanExternalModsAsync();
        RefreshWorkshopAsync();
        _ = CheckFrameworksAsync(force: false);

        switch (tab)
        {
            case "Conflicts":
                AnimateViewIn(ViewGameConflicts);
                break;
            case "Files":
                AnimateViewIn(ViewGameFiles);
                break;
            case "GameSettings":
                AnimateViewIn(ViewGameSettings);
                break;
            case "Health":
                AnimateViewIn(ViewGameHealth);
                break;
            default:
                AnimateViewIn(ViewGameMods);
                break;
        }
        if (tab == "Mods") KiraOnGameOpened();
    }

    private void HideAllViews()
    {
        ViewDashboard.Visibility = Visibility.Collapsed;
        ViewGames.Visibility = Visibility.Collapsed;
        ViewProfiles.Visibility = Visibility.Collapsed;
        ViewSettings.Visibility = Visibility.Collapsed;
        ViewGameMods.Visibility = Visibility.Collapsed;
        ViewGameConflicts.Visibility = Visibility.Collapsed;
        ViewGameFiles.Visibility = Visibility.Collapsed;
        ViewGameSettings.Visibility = Visibility.Collapsed;
        ViewGameHealth.Visibility = Visibility.Collapsed;
    }

    // ---------- Games & Rail ----------
    private GameTileItem BuildGameTile(DetectionResult det, int paletteIdx, int modCount, bool isActive)
    {
        var icon = ExeIconHelper.GetIcon(det.ExePath);
        var tile = new GameTileItem
        {
            Detection = det,
            Name = det.Profile.Name,
            GameRoot = det.GameRoot,
            Monogram = MakeMonogram(det.Profile.Name),
            BadgeBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Palette[paletteIdx % Palette.Length])),
            IconImage = icon,
            IconVisibility = icon != null ? Visibility.Visible : Visibility.Collapsed,
            MonogramVisibility = icon == null ? Visibility.Visible : Visibility.Collapsed,
            ModCountText = L.F("{0} yönetilen mod", modCount),
            RailTag = isActive ? "Active" : null,
            ToolTipText = $"{det.Profile.Name}\n{det.GameRoot}"
        };
        tile.StartLogoLoad();
        return tile;
    }

    private void RefreshAddedGamesUi()
    {
        var items = new List<GameTileItem>();
        var validRecent = new List<string>();
        int idx = 0;

        foreach (var folder in _settings.Recent.ToList())
        {
            if (!Directory.Exists(folder)) continue;
            var det = GameDetector.Detect(folder, _profiles);
            if (det == null) continue;
            validRecent.Add(folder);

            var modCount = new ModStore(det.GameRoot).List().Count;
            bool isActive = _activeGame != null && _activeGame.GameRoot.Equals(det.GameRoot, StringComparison.OrdinalIgnoreCase);
            items.Add(BuildGameTile(det, idx, modCount, isActive));
            idx++;
        }

        if (validRecent.Count != _settings.Recent.Count)
        {
            _settings.Recent = validRecent;
            SettingsStore.Save(_settings);
        }

        RailGamesList.ItemsSource = items;
        DashboardQuickGamesList.ItemsSource = items.Take(6).ToList();
        TxtDashNoAdded.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshGamesViewLists();
    }

    // ---------- Oyunlar sayfasi: poster kartli sanal liste ----------
    private readonly List<GameCardItem> _addedCards = [];
    private readonly List<GameCardItem> _detectedCards = [];
    private readonly List<GameCardItem> _supportedCards = [];
    private bool _sortDescending;
    private int _cardColumns = 5;
    private double _cardWidth = 190;
    private DispatcherTimer? _gamesResizeTimer;

    private static Brush PaletteBrushFor(string name)
    {
        int sum = 0;
        foreach (var ch in name) sum += ch;
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(Palette[sum % Palette.Length]));
    }

    private void RefreshGamesViewLists()
    {
        var query = TxtGameSearch.Text.Trim();
        bool Match(string name) => string.IsNullOrEmpty(query) || name.Contains(query, StringComparison.OrdinalIgnoreCase);

        _addedCards.Clear();
        _detectedCards.Clear();
        _supportedCards.Clear();

        int idx = 0;
        foreach (var folder in _settings.Recent)
        {
            var det = Directory.Exists(folder) ? GameDetector.Detect(folder, _profiles) : null;
            if (det == null || !Match(det.Profile.Name)) continue;
            var modCount = new ModStore(det.GameRoot).List().Count;
            _addedCards.Add(new GameCardItem
            {
                Kind = GameCardKind.Added,
                Title = det.Profile.Name,
                Subtitle = L.F("{0} yönetilen mod", modCount),
                Monogram = MakeMonogram(det.Profile.Name),
                BadgeBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Palette[idx % Palette.Length])),
                AppId = det.Profile.SteamAppId,
                Payload = det,
                ToolTipText = $"{det.Profile.Name}\n{det.GameRoot}"
            });
            idx++;
        }

        var addedRoots = new HashSet<string>(_settings.Recent, StringComparer.OrdinalIgnoreCase);
        foreach (var d in _detectedGames.Where(d => !addedRoots.Contains(d.GameRoot) && Match(d.Profile.Name)))
        {
            _detectedCards.Add(new GameCardItem
            {
                Kind = GameCardKind.Detected,
                Title = d.Profile.Name,
                Subtitle = L.T("Bilgisayarında bulundu"),
                Monogram = MakeMonogram(d.Profile.Name),
                BadgeBrush = PaletteBrushFor(d.Profile.Name),
                AppId = d.Profile.SteamAppId,
                Payload = d,
                ToolTipText = L.F("{0}\n{1}\nEklemek için tıkla", d.Profile.Name, d.GameRoot)
            });
        }

        var supported = _profiles.Where(p => Match(p.Name));
        supported = _sortDescending
            ? supported.OrderByDescending(p => p.Name, StringComparer.OrdinalIgnoreCase)
            : supported.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var p in supported)
        {
            _supportedCards.Add(new GameCardItem
            {
                Kind = GameCardKind.Supported,
                Title = p.Name,
                Monogram = MakeMonogram(p.Name),
                BadgeBrush = PaletteBrushFor(p.Name),
                AppId = p.SteamAppId,
                Payload = p,
                ToolTipText = L.F("{0}\nOyun klasörünü seçerek ekle", p.Name)
            });
        }

        RebuildGamesRows();
    }

    private void ComputeCardMetrics()
    {
        double avail = GamesGrid.ActualWidth - 12 /*kaydirma cubugu*/ - 8;
        if (avail < 300) avail = 900; // sayfa henuz olculmedi
        double target = _settings.CardSize switch { "Küçük" => 150, "Büyük" => 240, _ => 190 };
        const double gap = 14;
        int cols = Math.Max(2, (int)Math.Floor((avail + gap) / (target + gap)));
        _cardColumns = cols;
        _cardWidth = Math.Min(target * 1.25, avail / cols - gap);
    }

    private void RebuildGamesRows()
    {
        ComputeCardMetrics();
        foreach (var card in _addedCards.Concat(_detectedCards).Concat(_supportedCards))
            card.CardWidth = _cardWidth;

        var rows = new List<GamesRow>();

        rows.Add(new SectionRow { Title = L.T("Eklenen Oyunlar"), CountText = _addedCards.Count > 0 ? _addedCards.Count.ToString() : "" });
        if (_addedCards.Count == 0)
            rows.Add(new NoteRow { Text = L.T("Henüz yönetilen oyun yok. Aşağıdan bir oyun seç ya da '+ Klasör Seç' ile ekle.") });
        else
            AddCardRows(rows, _addedCards);

        rows.Add(new SectionRow
        {
            Title = L.T("Bilgisayarda Algılanan Yeni Oyunlar"),
            CountText = _detectedCards.Count > 0 ? _detectedCards.Count.ToString() : "",
            Subtitle = L.T("Steam, GOG, Epic ve oyun klasörlerinde bulunanlar. Eklemek için karta tıkla.")
        });
        if (_detectedCards.Count == 0)
            rows.Add(new NoteRow { Text = L.T("Eklenmemiş yeni oyun bulunamadı. 'Diski Tara' veya '+ Klasör Seç' ile ekleyebilirsin.") });
        else
            AddCardRows(rows, _detectedCards);

        rows.Add(new SectionRow
        {
            Title = L.T("Desteklenen tüm oyunlar"),
            CountText = _supportedCards.Count.ToString(),
            Subtitle = L.T("Oyun algılanmadı mı? Karta tıklayıp oyun klasörünü elle ekleyebilirsin."),
            ShowSort = true,
            SortText = _sortDescending ? L.T("Ad Z–A  ⇅") : L.T("Ad A–Z  ⇅")
        });
        AddCardRows(rows, _supportedCards);

        GamesGrid.ItemsSource = rows;
    }

    private void AddCardRows(List<GamesRow> rows, List<GameCardItem> cards)
    {
        for (int i = 0; i < cards.Count; i += _cardColumns)
            rows.Add(new CardsRow { Cards = cards.Skip(i).Take(_cardColumns).ToList() });
    }

    private void GamesGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged) return;
        _gamesResizeTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _gamesResizeTimer.Tick -= GamesResizeTick;
        _gamesResizeTimer.Tick += GamesResizeTick;
        _gamesResizeTimer.Stop();
        _gamesResizeTimer.Start();
    }

    private void GamesResizeTick(object? sender, EventArgs e)
    {
        _gamesResizeTimer?.Stop();
        int oldCols = _cardColumns;
        double oldWidth = _cardWidth;
        ComputeCardMetrics();
        if (oldCols != _cardColumns || Math.Abs(oldWidth - _cardWidth) > 0.5)
            RebuildGamesRows();
    }

    private void SortGames_Click(object sender, RoutedEventArgs e)
    {
        _sortDescending = !_sortDescending;
        RefreshGamesViewLists();
    }

    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not GameCardItem card) return;
        switch (card.Kind)
        {
            case GameCardKind.Added when card.Payload is DetectionResult det:
                _activeGame = det;
                ShowGameView("Mods");
                RefreshAddedGamesUi();
                break;
            case GameCardKind.Detected when card.Payload is DetectionResult found:
                AddAndOpenGameFolder(found.GameRoot);
                break;
            case GameCardKind.Supported:
                AddGameManual_Click(this, new RoutedEventArgs());
                break;
        }
    }

    private void CardRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not GameCardItem card || card.Payload is not DetectionResult det) return;
        _settings.Recent.RemoveAll(r => r.Equals(det.GameRoot, StringComparison.OrdinalIgnoreCase));
        SettingsStore.Save(_settings);
        if (_activeGame != null && _activeGame.GameRoot.Equals(det.GameRoot, StringComparison.OrdinalIgnoreCase))
            _activeGame = null;
        RefreshAddedGamesUi();
        Log(L.F("Oyun listeden çıkarıldı: {0}", det.Profile.Name));
    }

    private void TxtGameSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        TxtGameSearchHint.Visibility = TxtGameSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshGamesViewLists();
    }

    private void ScanGames_Click(object sender, RoutedEventArgs e)
    {
        Log(L.T("Oyun kütüphaneleri taranıyor..."));
        ScanLibrariesAsync();
    }

    private void AddGameManual_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = L.T("Oyun klasörünü seç")
        };
        if (dlg.ShowDialog(this) != true) return;

        AddAndOpenGameFolder(dlg.FolderName);
    }

    private void AddDetectedGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is GameTileItem item)
            AddAndOpenGameFolder(item.GameRoot);
    }

    private void OpenGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is GameTileItem item)
        {
            _activeGame = item.Detection;
            ShowGameView("Mods");
            RefreshAddedGamesUi();
        }
    }

    private void RailGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is GameTileItem item)
        {
            _activeGame = item.Detection;
            ShowGameView("Mods");
            RefreshAddedGamesUi();
        }
    }

    private void ForgetGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is GameTileItem item)
        {
            _settings.Recent.RemoveAll(r => r.Equals(item.GameRoot, StringComparison.OrdinalIgnoreCase));
            SettingsStore.Save(_settings);
            if (_activeGame != null && _activeGame.GameRoot.Equals(item.GameRoot, StringComparison.OrdinalIgnoreCase))
                _activeGame = null;
            RefreshAddedGamesUi();
            Log(L.F("Oyun listeden çıkarıldı: {0}", item.Name));
        }
    }

    private void AddAndOpenGameFolder(string folder)
    {
        var det = GameDetector.Detect(folder, _profiles);
        if (det == null)
        {
            MessageBox.Show(this, L.T("Oyun tanınamadı. Klasör yanlış olabilir ya da Profiller sekmesinden bu oyun için bir profil eklemen gerekebilir."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _settings.Recent.RemoveAll(x => x.Equals(det.GameRoot, StringComparison.OrdinalIgnoreCase));
        _settings.Recent.Insert(0, det.GameRoot);
        if (_settings.Recent.Count > 12) _settings.Recent.RemoveRange(12, _settings.Recent.Count - 12);
        SettingsStore.Save(_settings);

        _activeGame = det;
        Log(L.F("Oyun eklendi: {0} ({1})", det.Profile.Name, det.GameRoot));
        ShowGameView("Mods");
        RefreshAddedGamesUi();
    }

    // ---------- Pre-Existing External Mod Scan ----------
    private int _gameScanId;

    private void ScanExternalModsAsync()
    {
        var game = _activeGame;
        if (game == null) return;
        int id = ++_gameScanId;
        bool done = false; // bitince gec gelen ilerleme mesajlari sonucu ezmesin
        bool Current() => id == _gameScanId && IsStillActive(game);

        GameScanBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
        GameScanBar.Value = 0;
        ShowGameScan(0, L.T("Oyun klasörü taranıyor…"));
        var progress = new Progress<(double F, string S)>(p => { if (Current() && !done) ShowGameScan(p.F, p.S); });

        Task.Run(() =>
        {
            GameState state;
            List<DetectedExternalMod> found;
            bool writable;
            try
            {
                var store = new ModStore(game.GameRoot);
                state = store.GetState();
                found = ExistingModScanner.Scan(game.GameRoot, game.Profile, state, progress);
                writable = ModStore.CanWrite(game.GameRoot);
            }
            catch (Exception ex)
            {
                // Hata olursa panel "taraniyor"da takili kalmasin
                Dispatcher.Invoke(async () =>
                {
                    done = true;
                    if (!Current()) return;
                    Log(L.F("{0}: tarama başarısız ({1})", game.Profile.Name, ex.Message));
                    ShowGameScan(1, L.F("Tarama başarısız: {0}", ex.Message));
                    await Task.Delay(4000);
                    if (id == _gameScanId) GameScanPanel.Visibility = Visibility.Collapsed;
                });
                return;
            }

            Dispatcher.Invoke(async () =>
            {
                done = true;
                if (!Current()) return;
                int managed = state.Mods.Count;
                var parts = new List<string>();
                if (managed > 0) parts.Add(L.F("{0} mod zaten ModKit'te", managed));
                parts.Add(found.Count > 0 ? L.F("{0} yeni mod bulundu", found.Count) : L.T("ModKit dışından kurulmuş mod yok"));
                var summary = L.F("{0} tarandı: {1}", game.Profile.Name, string.Join(" · ", parts));
                Log(summary);
                ShowGameScan(1, summary);
                await Task.Delay(found.Count > 0 ? 1800 : 3500);
                if (id == _gameScanId) GameScanPanel.Visibility = Visibility.Collapsed;
            });

            Dispatcher.Invoke(() =>
            {
                if (_activeGame == null || !_activeGame.GameRoot.Equals(game.GameRoot, StringComparison.OrdinalIgnoreCase))
                    return;

                var warn = writable ? null
                    : L.T("⚠ Bu oyun klasörüne yazma izni yok (Program Files gibi korumalı bir yer olabilir). Modları görebilirsin ama kurma/aktarma/silme için ModKit'e sağ tık → \"Yönetici olarak çalıştır\" gerekir.");
                if (warn != _writeWarning)
                {
                    _writeWarning = warn;
                    RefreshActiveGameWorkspace();
                    if (warn != null) Log(L.F("{0}: klasöre yazma izni yok, yönetici olarak çalıştırmak gerekebilir.", game.Profile.Name));
                }

                _externalMods = found;
                ExternalModsList.ItemsSource = found;
                ExternalModsPanel.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                ExternalModBadge.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                TxtExternalBadgeCount.Text = found.Count.ToString();
                _hExternal = found.Count; UpdateHealth();
                int vortexCount = found.Count(m => m.IsManagedElsewhere);
                TxtExternalModsTitle.Text = vortexCount > 0
                    ? L.F("Oyun Klasöründe Bulunan Mevcut Modlar ({0})  •  Vortex: {1}", found.Count, vortexCount)
                    : L.F("Oyun Klasöründe Bulunan Mevcut Modlar ({0})", found.Count);
                TxtExternalModsHint.Text = vortexCount > 0
                    ? L.T("Vortex ile kurulan modlar salt okunur gösterilir; onları Vortex'ten yönetmeye devam et (ModKit dokunmaz). Elle kurulanları 'ModKit'e Aktar' ile yönetebilirsin.")
                    : L.T("Bunlar ModKit dışından (önceden) kurulmuş. 'ModKit'e Aktar' ile tek tıkla yönetilebilir hale getirebilirsin.");
                BtnImportAllExternal.Visibility = found.Any(m => !m.IsManagedElsewhere) ? Visibility.Visible : Visibility.Collapsed;

            });
        });
    }

    private void ShowGameScan(double fraction, string status)
    {
        GameScanBar.BeginAnimation(OpacityProperty, null);
        GameScanPanel.Visibility = Visibility.Visible;
        TxtGameScanStatus.Text = status;
        TxtGameScanPercent.Text = $"{(int)Math.Round(fraction * 100)}%";
        GameScanBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
            new DoubleAnimation(fraction * 100, TimeSpan.FromMilliseconds(180)));
    }

    private void ScanExternalMods_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null) return;
        Log(L.T("Oyun klasörü önceden kurulu modlar için taranıyor..."));
        ScanExternalModsAsync();
        RefreshWorkshopAsync();
    }

    private async void ImportExternalMod_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null || sender is not Button btn || btn.CommandParameter is not DetectedExternalMod ext || ext.IsManagedElsewhere) return;
        bool copy = _settings.ForceCopy;
        if (await RunModOp(L.F("{0} ModKit'e aktarılıyor…", ext.Name), s =>
            {
                var res = s.ImportExternalMod(ext.Name, ext.RelativeFiles, copy);
                return L.F("ModKit'e aktarıldı: {0} ({1} hardlink, {2} kopya)", ext.Name, res.Linked, res.Copied);
            }))
            RefreshAddedGamesUi();
        ScanExternalModsAsync();
    }

    private async void ImportAllExternalMods_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null) return;
        var mods = _externalMods.Where(m => !m.IsManagedElsewhere).ToList();
        if (mods.Count == 0) return;
        bool copy = _settings.ForceCopy;
        if (await RunModOp(L.F("{0} mod ModKit'e aktarılıyor…", mods.Count), s =>
            {
                foreach (var ext in mods) s.ImportExternalMod(ext.Name, ext.RelativeFiles, copy);
                return L.F("{0} mevcut mod ModKit yönetimine aktarıldı.", mods.Count);
            }))
            RefreshAddedGamesUi();
        ScanExternalModsAsync();
    }

    private async void DeleteExternalMod_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null || sender is not Button btn || btn.CommandParameter is not DetectedExternalMod ext || ext.IsManagedElsewhere) return;
        if (_settings.ConfirmDestructive)
        {
            var r = MessageBox.Show(this, L.F("'{0}' ({1} dosya) oyun klasöründen kalıcı olarak silinsin mi?", ext.Name, ext.RelativeFiles.Count),
                "ModKit", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        await RunModOp($"{ext.Name} siliniyor…", s => L.F("Harici mod silindi: {0} ({1} dosya)", ext.Name, s.DeleteExternalFiles(ext.RelativeFiles)));
        ScanExternalModsAsync();
    }

    // ---------- Steam Workshop ----------
    private bool IsStillActive(DetectionResult game) =>
        _activeGame != null && _activeGame.GameRoot.Equals(game.GameRoot, StringComparison.OrdinalIgnoreCase);

    private void RefreshWorkshopAsync()
    {
        var game = _activeGame;
        if (game == null) return;

        var appId = game.Profile.SteamAppId;
        bool hasSteamId = !string.IsNullOrWhiteSpace(appId);
        BtnOpenWorkshop.Visibility = hasSteamId ? Visibility.Visible : Visibility.Collapsed;
        WorkshopPanel.Visibility = Visibility.Collapsed;
        WorkshopList.ItemsSource = null;
        if (!hasSteamId) return;

        Task.Run(async () =>
        {
          try
          {
            var items = SteamWorkshop.ScanLocal(game.GameRoot, appId);
            bool? supported = items.Count > 0 ? true : await SteamWorkshop.HasWorkshopAsync(appId);

            await Dispatcher.InvokeAsync(() =>
            {
                if (!IsStillActive(game)) return;
                BtnOpenWorkshop.Visibility = supported == false ? Visibility.Collapsed : Visibility.Visible;
                WorkshopList.ItemsSource = items;
                WorkshopPanel.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                TxtWorkshopTitle.Text = L.F("Steam Atölyesi Modları ({0})", items.Count);
                if (items.Count > 0)
                    Log(L.F("{0}: Steam Atölyesi'nden {1} mod bulundu.", game.Profile.Name, items.Count));
            });

            if (items.Count == 0) return;

            await SteamWorkshop.FillDetailsAsync(items, _ => { });
            await Task.WhenAll(items.Select(async it =>
            {
                var img = await ArtCache.GetWorkshopPreviewAsync(it.Id, it.PreviewUrl);
                if (img != null) it.Logo = img;
            }));
          }
          catch (Exception ex) when (ex is not OutOfMemoryException)
          {
              // Atolye bilgisi (internet / Steam klasoru) alinamazsa sessizce gec: mod listesi etkilenmez
              System.Diagnostics.Debug.WriteLine($"Atölye: {ex.Message}");
          }
        });
    }

    private void OpenWorkshop_Click(object sender, RoutedEventArgs e)
    {
        var appId = _activeGame?.Profile.SteamAppId;
        if (string.IsNullOrWhiteSpace(appId)) return;
        SteamWorkshop.OpenWorkshopPage(appId);
        Log(L.T("Steam Atölyesi açılıyor. Aboneliğin ardından mod Steam tarafından indirilir; burada 'Oyunu Tara' ile görünür."));
    }

    private void OpenWorkshopItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is WorkshopItem item)
            SteamWorkshop.OpenItemPage(item.Id);
    }

    // ---------- Active Game Workspace ----------
    private void RefreshActiveGameWorkspace()
    {
        if (_activeGame == null) return;
        var store = new ModStore(_activeGame.GameRoot);
        var mods = store.List();
        var conflicts = store.Conflicts();
        var state = store.GetState();

        RefreshDependenciesAsync();
        var (activeProfile, profiles) = store.GetProfiles();
        ProfileList.ItemsSource = profiles.Select(p => new ProfileRow(p.Name, p.Enabled, p.Name == activeProfile)).ToList();

        TxtGameSubtitle.Text = L.F("{0}  •  Mod yeri: {1}", _activeGame.GameRoot, (_activeGame.Profile.ModFolder == "" ? L.T("(oyun kökü)") : _activeGame.Profile.ModFolder));

        var bannerParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(_activeGame.Note)) bannerParts.Add(L.F("Not: {0}", _activeGame.Note));
        if (_writeWarning != null) bannerParts.Add(_writeWarning);
        GameNoteBanner.Visibility = bannerParts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TxtGameNote.Text = string.Join("\n", bannerParts);

        BtnDeployMods.Visibility = _settings.AutoDeploy ? Visibility.Collapsed : Visibility.Visible;
        NavGameConflicts.Visibility = conflicts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ConflictBadge.Visibility = conflicts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TxtConflictCount.Text = conflicts.Count.ToString();
        _hConflicts = conflicts.Count; UpdateHealth();

        var conflictModNames = new HashSet<string>(conflicts.SelectMany(c => c.Mods), StringComparer.OrdinalIgnoreCase);
        var filter = TxtModFilter.Text.Trim();

        var modRows = new List<ModRowItem>();
        for (int i = 0; i < mods.Count; i++)
        {
            var m = mods[i];
            if (!string.IsNullOrEmpty(filter) && !m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            bool hasConflict = m.Enabled && conflictModNames.Contains(m.Name);

            modRows.Add(new ModRowItem
            {
                Entry = m,
                Name = m.Name,
                Priority = i + 1,
                PriorityLabel = $"#{i + 1}",
                CanMoveDown = i > 0,
                CanMoveUp = i < mods.Count - 1,
                StatusLabel = m.Enabled ? L.T("Etkin") : L.T("Devre Dışı"),
                StatusBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(m.Enabled ? "#2E7D32" : "#484B54")),
                FileCountLabel = L.F("{0} dosya", m.Files.Count),
                ConflictLabel = hasConflict ? L.T("⚠ Çakışma") : L.T("Temiz"),
                ConflictBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hasConflict ? "#D29922" : "#6E7681")),
                AddedDisplay = FormatDate(m.AddedAt)
            });
        }

        GameModsTable.ItemsSource = modRows;
        TxtNoMods.Visibility = mods.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        ConflictsTable.ItemsSource = conflicts;
        TxtNoConflicts.Visibility = conflicts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        TxtStatDeployed.Text = state.Deployed.Count.ToString();
        TxtStatOriginals.Text = state.Originals.Count.ToString();
        TxtStatDirs.Text = state.CreatedDirs.Count.ToString();
        DeployedFilesList.ItemsSource = state.Deployed
            .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => new { Dest = kv.Key, Mod = kv.Value.Mod, Method = kv.Value.Method })
            .ToList();

        TxtInfoProfileName.Text = L.F("Profil: {0}", _activeGame.Profile.Name) + (_activeGame.Exact ? "" : L.T(" (Tahmin)"));
        TxtInfoGameRoot.Text = L.F("Oyun Kökü: {0}", _activeGame.GameRoot);
        TxtInfoModFolder.Text = L.F("Hedef Mod Klasörü: {0}", (_activeGame.Profile.ModFolder == "" ? L.T("(oyun kökü)") : _activeGame.Profile.ModFolder));
        TxtInfoExe.Text = L.F("Çalıştırılabilir Dosya: {0}", _activeGame.ExePath ?? L.T("(bulunamadı)"));
        GameRulesList.ItemsSource = _activeGame.Profile.Rules.Count > 0
            ? _activeGame.Profile.Rules.Select(r => $"{string.Join(", ", r.Ext)}  →  {r.Target}").ToList()
            : [L.T("Özel uzantı kuralı yok.")];

        BtnPlayGame.IsEnabled = !string.IsNullOrWhiteSpace(_activeGame.ExePath) && File.Exists(_activeGame.ExePath);
    }

    private string FormatDate(DateTime dt)
    {
        if (!_settings.RelativeTimes) return dt.ToString("dd.MM.yyyy HH:mm");
        var span = DateTime.Now - dt;
        if (span.TotalMinutes < 1) return L.T("Az önce");
        if (span.TotalHours < 1) return L.F("{0} dk önce", (int)span.TotalMinutes);
        if (span.TotalDays < 1) return L.F("{0} sa önce", (int)span.TotalHours);
        return L.F("{0} gün önce", (int)span.TotalDays);
    }

    private void TxtModFilter_TextChanged(object sender, TextChangedEventArgs e) => RefreshActiveGameWorkspace();

    private void InstallModDialog_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null) return;
        var dlg = new OpenFileDialog
        {
            Title = L.T("Mod arşivi seç (.zip, .7z, .rar)"),
            Filter = L.T("Mod Arşivi (*.zip;*.7z;*.rar;*.tar;*.gz;*.tgz)|*.zip;*.7z;*.rar;*.tar;*.gz;*.tgz|Tüm dosyalar (*.*)|*.*"),
            Multiselect = true
        };
        if (dlg.ShowDialog(this) != true) return;
        InstallMods(dlg.FileNames);
    }

    private void File_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void ModZip_Drop(object sender, DragEventArgs e)
    {
        if (_activeGame == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) InstallMods(files);
    }

    /// <summary>
    /// Bir ya da birden fazla mod arsivini sirayla kurar. Tek dosyada plan penceresi her zaman acilir;
    /// topluda yalnizca emin olunamayan (secim gereken / dusuk guvenli) arsivlerde acilir.
    /// Bir arsiv hata verirse digerleri kurulmaya devam eder; dagitim en sonda bir kez yapilir.
    /// </summary>
    private async void InstallMods(IReadOnlyList<string> paths)
    {
        var game = _activeGame;
        if (game == null || paths.Count == 0) return;
        if (_busy) { Log(L.T("Önceki işlem sürüyor, bitmesini bekle.")); return; }
        SetBusy(true); // kurulum surerken mod listesine dokunulup durum bozulmasin

        var store = new ModStore(game.GameRoot);
        bool bulk = paths.Count > 1, deploy = _settings.AutoDeploy;
        var installed = new List<string>();
        var failed = new List<string>();
        int skipped = 0;
        try
        {
            for (int i = 0; i < paths.Count; i++)
            {
                var file = paths[i];
                ShowGameScan((double)i / paths.Count, L.F("Kuruluyor ({0}/{1}): {2}", i + 1, paths.Count, Path.GetFileName(file)));
                string? tempZip = null;
                try
                {
                    if (!ArchiveConverter.IsSupported(file)) throw new InvalidOperationException(L.T("desteklenmeyen dosya türü (zip, 7z, rar, tar, gz)"));
                    var zipPath = file;
                    if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        zipPath = tempZip = await Task.Run(() => ArchiveConverter.ConvertToZip(file));

                    var plan = await Task.Run(() => ModStore.Plan(game.GameRoot, game.Profile, zipPath));
                    if (plan.Unsafe.Count > 0) throw new InvalidOperationException(L.F("güvensiz zip yolu engellendi: {0}", plan.Unsafe[0]));

                    var name = UniqueModName(store, Path.GetFileNameWithoutExtension(file));
                    if (!bulk || plan.NeedsChoice || plan.Confidence < 0.7 || plan.Files.Count == 0)
                    {
                        var dialog = new InstallPlanWindow(file, plan, deploy) { Owner = this };
                        if (bulk) dialog.Title += $"  ({i + 1}/{paths.Count})";
                        if (dialog.ShowDialog() != true) { skipped++; continue; }
                        name = dialog.ModName;
                        if (!bulk) deploy = dialog.DeployAfter;
                    }

                    await Task.Run(() => store.Add(zipPath, name, plan));
                    installed.Add(name);
                    Log(L.F("Mod eklendi: {0} ({1} dosya)", name, plan.Files.Count));
                }
                catch (Exception ex)
                {
                    failed.Add($"{Path.GetFileName(file)}: {ex.Message}");
                    Log(L.F("Kurulamadı: {0} ({1})", Path.GetFileName(file), ex.Message));
                }
                finally
                {
                    if (tempZip != null) try { File.Delete(tempZip); } catch (IOException) { }
                }
            }

            if (installed.Count > 0 && deploy)
            {
                ShowGameScan(0.98, L.T("Oyun klasörüne dağıtılıyor…"));
                var res = await Task.Run(() => store.Deploy(_settings.ForceCopy));
                Log(L.F("Dağıtım: {0} hardlink, {1} kopya, {2} kaldırıldı", res.Linked, res.Copied, res.Removed));
            }
        }
        catch (Exception ex)
        {
            failed.Add(L.F("Dağıtım: {0}", ex.Message));
        }
        finally
        {
            SetBusy(false);
        }

        var summary = L.F("{0} mod kuruldu", installed.Count) + (skipped > 0 ? L.F(", {0} atlandı", skipped) : "") + (failed.Count > 0 ? L.F(", {0} hata", failed.Count) : "");
        Log(summary);
        if (failed.Count > 0) KiraSay(GuideLines.InstallFailed(), 0.7, TimeSpan.FromSeconds(10), force: true);
        else if (installed.Count > 0) KiraSay(GuideLines.Installed(installed.Count), 0.5, TimeSpan.FromSeconds(20));
        if (failed.Count > 0)
            MessageBox.Show(this, summary + L.T(".\n\nKurulamayanlar:\n• ") + string.Join("\n• ", failed), "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning);

        if (IsStillActive(game))
        {
            RefreshActiveGameWorkspace();
            ScanExternalModsAsync();
        }
        RefreshAddedGamesUi();
    }

    /// <summary>Ayni adda mod varsa "Ad (2)", "Ad (3)" ... dener.</summary>
    private static string UniqueModName(ModStore store, string baseName)
    {
        var names = new HashSet<string>(store.List().Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
        var name = baseName;
        for (int n = 2; names.Contains(name); n++) name = $"{baseName} ({n})";
        return name;
    }

    // ---------- Eksik gereksinimler ----------
    private int _depsId;

    private void RefreshDependenciesAsync()
    {
        var game = _activeGame;
        if (game == null) return;
        int id = ++_depsId;
        Task.Run(() => ModDependencies.FindMissing(new ModStore(game.GameRoot), game.Profile.SteamAppId)).ContinueWith(t =>
        {
            if (id != _depsId || !IsStillActive(game)) return;
            var missing = t.IsCompletedSuccessfully ? t.Result : [];
            DepsList.ItemsSource = missing;
            TxtDepsNone.Visibility = missing.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtDepsTitle.Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _hDeps = missing.Count; UpdateHealth();
        }, TaskScheduler.FromCurrentSynchronizationContext());
        RefreshHealthFrameworks();
    }

    // ---------- Saglik raporu: altyapilar, eksik gereksinimler, cakismalar, ModKit disi modlar ----------
    private int _hDeps, _hConflicts, _hExternal;
    private List<FrameworkNeed>? _hFw;
    private int _hFwId;
    public record HealthItem(string Icon, Brush Color, string Name, string Status);
    static readonly Brush HealthOk = Frozen(0x3F, 0xB9, 0x50), HealthOptional = Frozen(0x8B, 0x94, 0x9E), HealthBad = Frozen(0xF8, 0x51, 0x49);
    static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    private void RefreshHealthFrameworks()
    {
        var game = _activeGame;
        if (game == null) return;
        int id = ++_hFwId;
        Task.Run(() => Frameworks.NeedsFor(game.Profile.Name, game.Profile.SteamAppId, game.GameRoot)).ContinueWith(t =>
        {
            if (id != _hFwId || !IsStillActive(game)) return;
            _hFw = t.IsCompletedSuccessfully ? t.Result : [];
            HealthFrameworks.ItemsSource = _hFw.Select(n => n.Installed ? new HealthItem("✓", HealthOk, n.Def.Name, L.T("Kurulu"))
                : n.Optional ? new HealthItem("○", HealthOptional, n.Def.Name, L.T("Kurulu değil · isteğe bağlı"))
                : new HealthItem("✕", HealthBad, n.Def.Name, L.T("Kurulu değil · modlar için gerekli"))).ToList();
            TxtHealthFwNone.Visibility = _hFw.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateHealth();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void UpdateHealth()
    {
        int problems = (_hFw?.Count(n => !n.Optional && !n.Installed) ?? 0) + _hDeps;
        HealthBadge.Visibility = problems > 0 ? Visibility.Visible : Visibility.Collapsed;
        TxtHealthCount.Text = problems.ToString();
        TxtHealthSummary.Text = problems == 0
            ? L.T("✓ Sorun bulunmadı: modların çalışması için gereken her şey yerinde görünüyor.")
            : L.F("{0} sorun var. Aşağıda ✕ ile işaretli maddeleri çöz.", problems);
        TxtHealthConflicts.Text = _hConflicts == 0
            ? L.T("✓ Çakışma yok.")
            : L.F("{0} dosyayı birden fazla mod değiştiriyor. Sıra numarası büyük olan mod kazanır; çoğu zaman sorun değildir.", _hConflicts);
        TxtHealthExternal.Text = _hExternal == 0
            ? L.T("✓ ModKit dışında kurulmuş mod bulunmadı.")
            : L.F("Oyun klasöründe ModKit'in yönetmediği {0} mod var. Modlar sayfasından ModKit'e aktarabilirsin.", _hExternal);
    }

    private void OpenDependencyUrl_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string url }) OpenPath(url);
    }

    // ---------- Mod islemleri: arka planda, tek tek ----------
    private bool _busy; // ayni anda tek mod islemi (kurulum dahil): state.json'a iki islem birden yazmasin

    /// <summary>
    /// Dosya kopyalayan mod islemlerini (dagitim, ac/kapa, kaldir, profil...) arka planda calistirir;
    /// pencere donmaz, islem 250 ms'den uzun surerse ilerleme paneli gorunur. op'un dondurdugu metin gunluge yazilir.
    /// </summary>
    private async Task<bool> RunModOp(string busyText, Func<ModStore, string?> op)
    {
        var game = _activeGame;
        if (game == null) return false;
        if (_busy) { Log(L.T("Önceki işlem sürüyor, bitmesini bekle.")); return false; }
        SetBusy(true);
        bool ok = false;
        try
        {
            var task = Task.Run(() => op(new ModStore(game.GameRoot)));
            if (await Task.WhenAny(task, Task.Delay(250)) != task) ShowBusyPanel(busyText);
            var msg = await task;
            if (msg != null) Log(msg);
            ok = true;
        }
        catch (Exception ex)
        {
            Log(L.F("Hata: {0}", ex.Message));
            var hint = ex is IOException or UnauthorizedAccessException
                ? L.T("\n\nOyun açıksa kapatıp tekrar dene. Klasör korumalıysa (Program Files) ModKit'i yönetici olarak çalıştır. O ana kadar yapılanlar kaydedildi; 'Geri Al' güvenle çalışır.")
                : "";
            MessageBox.Show(this, ex.Message + hint, "ModKit", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
            if (IsStillActive(game)) RefreshActiveGameWorkspace();
        }
        return ok;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Dosya tasima ortasinda kapanirsa oyun klasoru yarim kalir
        if (_busy)
        {
            e.Cancel = true;
            MessageBox.Show(this, L.T("Bir mod işlemi sürüyor. Bitmesini bekleyip sonra kapat."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        base.OnClosing(e);
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        ViewGameMods.IsEnabled = !busy;
        GameSidebar.IsEnabled = !busy;
        if (!busy && _busyPanelShown) { _busyPanelShown = false; GameScanPanel.Visibility = Visibility.Collapsed; }
    }

    private bool _busyPanelShown;

    private void ShowBusyPanel(string text)
    {
        _gameScanId++; // suren bir taramanin "bitti" yazisi bu paneli ezmesin
        _busyPanelShown = true;
        GameScanPanel.Visibility = Visibility.Visible;
        TxtGameScanStatus.Text = text;
        TxtGameScanPercent.Text = "";
        GameScanBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
        GameScanBar.Value = 100;
        GameScanBar.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
    }

    private async void ToggleMod_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null || sender is not Button btn || btn.CommandParameter is not ModRowItem row) return;
        bool on = !row.Entry.Enabled;
        bool copy = _settings.ForceCopy;
        await RunModOp(on ? L.F("{0} açılıyor…", row.Name) : L.F("{0} kapatılıyor…", row.Name), s =>
        {
            var res = s.SetEnabled(row.Name, on, copy);
            return L.F("{0}: {1} ({2} hardlink, {3} kopya)", row.Name, (on ? L.T("etkinleştirildi") : L.T("devre dışı")), res.Linked, res.Copied);
        });
    }

    private void PriorityDown_Click(object sender, RoutedEventArgs e) => MovePriority(sender, -1);
    private void PriorityUp_Click(object sender, RoutedEventArgs e) => MovePriority(sender, +1);

    private async void MovePriority(object sender, int delta)
    {
        if (_activeGame == null || sender is not Button btn || btn.CommandParameter is not ModRowItem row) return;
        int pos = row.Priority + delta;
        bool copy = _settings.ForceCopy;
        await RunModOp(L.F("{0} sırası değiştiriliyor…", row.Name), s =>
        {
            s.SetPriority(row.Name, pos, copy);
            return L.F("{0} sırası #{1} yapıldı", row.Name, pos);
        });
    }

    private async void RemoveMod_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null || sender is not Button btn || btn.CommandParameter is not ModRowItem row) return;
        if (_settings.ConfirmDestructive)
        {
            var r = MessageBox.Show(this, L.F("'{0}' kaldırılsın mı?", row.Name), "ModKit", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }
        bool copy = _settings.ForceCopy;
        if (await RunModOp(L.F("{0} kaldırılıyor…", row.Name), s =>
            {
                var res = s.Remove(row.Name, copy);
                return L.F("Kaldırıldı: {0} ({1} dosya geri çekildi)", row.Name, res.Removed);
            }))
            RefreshAddedGamesUi();
    }

    private async void DeployMods_Click(object sender, RoutedEventArgs e)
    {
        bool copy = _settings.ForceCopy;
        if (await RunModOp(L.T("Oyun klasörüne dağıtılıyor…"), s =>
        {
            var res = s.Deploy(copy);
            return L.F("Dağıtım: {0} hardlink, {1} kopya, {2} kaldırıldı", res.Linked, res.Copied, res.Removed);
        }))
            KiraSay(GuideLines.Deployed(), 0.35, TimeSpan.FromSeconds(20));
    }

    private async void PurgeMods_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null) return;
        if (_settings.ConfirmDestructive)
        {
            var r = MessageBox.Show(this,
                L.T("Tüm mod dosyaları oyundan çekilecek ve orijinal dosyalar geri yüklenecek. Modlar staging klasöründe kalır. Devam edilsin mi?"),
                L.T("ModKit Geri Al"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        if (await RunModOp(L.T("Modlar oyundan çekiliyor…"), s => L.F("Geri Al: {0} dosya oyundan çekildi, orijinaller geri yüklendi.", s.Purge())))
            KiraSay(GuideLines.Purged(), 0.4, TimeSpan.FromSeconds(20));
    }

    // ---------- Siteden tek tikla kurulum (modkit://install) ----------

    /// <summary>Sitedeki "ModKit ile kur" baglantisi. Her seferinde kullaniciya sorulur; dosya sadece ModKit sitesinden iner.</summary>
    public async void HandleSiteLink(SiteLink link)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (_busy) { Log(L.T("Önce süren mod işleminin bitmesini bekle.")); return; }
        SiteMod mod;
        try { mod = await SiteMods.GetAsync(link); }
        catch (AccountException ex) { MessageBox.Show(this, ex.Message, "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        var roots = _settings.Recent.ToList();
        var det = await Task.Run(() => roots.Select(r => GameDetector.Detect(r, _profiles))
            .FirstOrDefault(d => d != null && d.Profile.Name.Equals(mod.Game, StringComparison.OrdinalIgnoreCase)));
        if (det == null)
        {
            MessageBox.Show(this, L.F("Bu mod {0} için. Önce oyunu ModKit'e ekle, sonra tekrar dene.", mod.Game), "ModKit", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var size = mod.File.Size >= 1048576 ? $"{mod.File.Size / 1048576.0:0.0} MB" : $"{Math.Max(1, mod.File.Size / 1024)} KB";
        var ok = MessageBox.Show(this,
            L.F("\"{0}\" indirilip {1} oyununa kurulsun mu?\n\nYükleyen: {2}\nDosya: {3} ({4})\n\nSadece güvendiğin modları kur.", mod.Title, mod.Game, mod.Author, mod.File.Name, size),
            "ModKit", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;

        _activeGame = det;
        ShowGameView("Mods");
        RefreshAddedGamesUi();
        try
        {
            var path = await SiteMods.DownloadAsync(mod, new Progress<int>(p => TxtStatusMessage.Text = L.F("İndiriliyor: {0} ({1}%)", mod.Title, p)));
            Log(L.F("İndirildi: {0}", mod.Title));
            if (IsStillActive(det)) InstallMods([path]);
        }
        catch (AccountException ex) { MessageBox.Show(this, ex.Message, "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // ---------- Hesap (ModKit sitesi) ----------

    private void ShowAccount(AccountUser? user)
    {
        AccountLoggedIn.Visibility = user != null ? Visibility.Visible : Visibility.Collapsed;
        AccountLoggedOut.Visibility = user != null ? Visibility.Collapsed : Visibility.Visible;
        TxtAccountName.Text = user != null ? L.F("{0} olarak giriş yapıldı", user.Name) : "";
    }

    private async Task RefreshAccountAsync()
    {
        ShowAccount(Account.Current);
        ShowAccount(await Account.RefreshAsync());
    }

    private async void AccountLogin_Click(object sender, RoutedEventArgs e)
    {
        TxtAccountError.Visibility = Visibility.Collapsed;
        BtnAccountLogin.IsEnabled = false;
        try
        {
            var user = await Account.LoginAsync(TxtAccountLogin.Text, PwdAccount.Password);
            PwdAccount.Clear();
            ShowAccount(user);
            Log(L.F("{0} olarak giriş yapıldı", user.Name));
        }
        catch (AccountException ex)
        {
            TxtAccountError.Text = ex.Message;
            TxtAccountError.Visibility = Visibility.Visible;
        }
        finally { BtnAccountLogin.IsEnabled = true; }
    }

    private void PwdAccount_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AccountLogin_Click(sender, e);
    }

    private async void AccountLogout_Click(object sender, RoutedEventArgs e)
    {
        await Account.LogoutAsync();
        ShowAccount(null);
    }

    private void AccountRegister_Click(object sender, RoutedEventArgs e) => OpenUrl(Account.RegisterUrl);
    private void AccountProfile_Click(object sender, RoutedEventArgs e) { if (Account.Current is { } u) OpenUrl(Account.ProfileUrl(u.Name)); }
    private void CommunityMods_Click(object sender, RoutedEventArgs e) => OpenUrl(Account.ModsUrl(_activeGame?.Profile.Name));

    private void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void OpenGameFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame != null) OpenFolderSafe(_activeGame.GameRoot, createIfMissing: false);
    }

    private void OpenModkitFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null) return;
        OpenFolderSafe(Path.Combine(_activeGame.GameRoot, ".modkit"), createIfMissing: true);
    }

    /// <summary>Klasoru Explorer'da acar; izin/yol hatasinda uygulama cokmez, kullaniciya mesaj verir.</summary>
    private void OpenFolderSafe(string dir, bool createIfMissing)
    {
        try
        {
            if (!Directory.Exists(dir))
            {
                if (!createIfMissing)
                {
                    MessageBox.Show(this, L.F("Klasör bulunamadı:\n{0}", dir), "ModKit", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                Directory.CreateDirectory(dir);
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, L.F("Klasör açılamadı:\n{0}\n\n{1}", dir, ex.Message), "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PlayGame_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame?.ExePath == null || !File.Exists(_activeGame.ExePath)) return;

        // Steam oyunlari Steam uzerinden baslatilir: Steam baglantisi (SteamAPI) ve baslatma ayarlari calisir.
        var appId = _activeGame.Profile.SteamAppId;
        bool steamInstall = !string.IsNullOrWhiteSpace(appId) && appId.All(char.IsDigit) &&
            _activeGame.GameRoot.Replace('/', '\\').Contains("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase);
        if (steamInstall)
        {
            try
            {
                Process.Start(new ProcessStartInfo($"steam://rungameid/{appId}") { UseShellExecute = true });
                Log(L.F("Oyun Steam üzerinden başlatıldı: {0}", _activeGame.Profile.Name));
                KiraOnLaunch(_activeGame.Profile.Name);
                return;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log(L.T("Steam başlatılamadı, doğrudan exe deneniyor."));
            }
        }

        try
        {
            Process.Start(new ProcessStartInfo(_activeGame.ExePath)
            {
                WorkingDirectory = Path.GetDirectoryName(_activeGame.ExePath)!,
                UseShellExecute = true
            });
            Log(L.F("Oyun başlatıldı: {0}", Path.GetFileName(_activeGame.ExePath)));
            KiraOnLaunch(_activeGame.Profile.Name);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, L.F("Oyun başlatılamadı: {0}", ex.Message), "ModKit", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ---------- Profiles ----------
    private void RefreshProfilesUi()
    {
        _profiles = GameDetector.LoadProfiles(_profilesDir);
        var query = TxtProfileSearch.Text.Trim();
        var filtered = _profiles
            .Where(p => string.IsNullOrEmpty(query) || p.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(p => new ProfileRowItem(p))
            .ToList();
        ProfilesTable.ItemsSource = filtered;
        TxtProfilesSubtitle.Text = L.F("Oyun tanıma ve uzantı kuralları ({0} desteklenen oyun profili)", _profiles.Count);
        RefreshGamesViewLists();
    }

    private void TxtProfileSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = TxtProfileSearch.Text.Trim();
        ProfilesTable.ItemsSource = _profiles
            .Where(p => string.IsNullOrEmpty(query) || p.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(p => new ProfileRowItem(p))
            .ToList();
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        var editor = new ProfileEditorWindow(_profilesDir) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            RefreshProfilesUi();
            ScanLibrariesAsync();
            Log(L.T("Yeni oyun profili kaydedildi."));
        }
    }

    private void EditProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is ProfileRowItem row)
        {
            var editor = new ProfileEditorWindow(_profilesDir, row.Profile) { Owner = this };
            if (editor.ShowDialog() == true)
            {
                RefreshProfilesUi();
                ScanLibrariesAsync();
                Log(L.F("Profil güncellendi: {0}", row.Name));
            }
        }
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.CommandParameter is not ProfileRowItem row) return;
        if (row.Profile.IsCatalog)
        {
            MessageBox.Show(this, L.T("Yerleşik katalog profilleri silinemez; ancak 'Düzenle' ile kendi özel profilinizi oluşturup üzerine yazabilirsiniz."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (string.IsNullOrWhiteSpace(row.Profile.SourceFile) || !File.Exists(row.Profile.SourceFile)) return;
        var r = MessageBox.Show(this, L.F("'{0}' profili silinsin mi?", row.Name), "ModKit", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        File.Delete(row.Profile.SourceFile);
        RefreshProfilesUi();
        Log(L.F("Profil silindi: {0}", row.Name));
    }

    private void OpenProfilesFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_profilesDir);
        OpenFolderSafe(_profilesDir, createIfMissing: true);
    }

    private void ProfileDrop_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        Directory.CreateDirectory(_profilesDir);
        foreach (var f in files)
        {
            if (f.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var dest = Path.Combine(_profilesDir, Path.GetFileName(f));
                File.Copy(f, dest, overwrite: true);
                Log(L.F("Profil içe aktarıldı: {0}", Path.GetFileName(f)));
            }
        }
        RefreshProfilesUi();
        ScanLibrariesAsync();
    }


    // ---------- Gerekli kütüphaneler (BepInEx, REFramework, SKSE, UE4SS ...) ----------
    private FrameworkManager Frameworks => _frameworks ??= new FrameworkManager(_profilesDir, _settings.LibraryRepo);

    private async Task CheckFrameworksAsync(bool force)
    {
        var game = _activeGame;
        if (game == null) return;
        if (!force)
        {
            if (_settings.FrameworkSkipped.Contains(game.GameRoot, StringComparer.OrdinalIgnoreCase)) return;
            if (!_frameworkAsked.Add(game.GameRoot)) return;   // oturum basina bir kez sor
        }

        // Kütüphane deposundaki güncel listeyi arka planda yenile (bir sonraki açılışta kullanılır)
        _ = Frameworks.RefreshFromLibraryAsync();

        var needs = await Task.Run(() => Frameworks.NeedsFor(game.Profile.Name, game.Profile.SteamAppId, game.GameRoot));
        if (_activeGame == null || !_activeGame.GameRoot.Equals(game.GameRoot, StringComparison.OrdinalIgnoreCase)) return;

        if (needs.Count == 0)
        {
            if (force)
                MessageBox.Show(this, L.T("Bu oyun için ek bir kütüphane gerekmiyor. Modları doğrudan kurabilirsin."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        // Kendiliğinden sadece ZORUNLU ve eksik bir kütüphane varsa sor; isteğe bağlılar butonla açılır.
        if (!force && !needs.Any(n => !n.Optional && !n.Installed)) return;

        var dlg = new FrameworkWindow(Frameworks, game.Profile.Name, game.GameRoot, game.ExePath, needs) { Owner = this };
        var ok = dlg.ShowDialog();
        if (dlg.NeverAskAgain && !_settings.FrameworkSkipped.Contains(game.GameRoot, StringComparer.OrdinalIgnoreCase))
        {
            _settings.FrameworkSkipped.Add(game.GameRoot);
            SettingsStore.Save(_settings);
        }
        if (dlg.AnyInstalled)
        {
            Log(L.F("Kütüphane kuruldu: {0}", game.Profile.Name));
            RefreshHealthFrameworks();
            ScanExternalModsAsync();
        }
    }

    private void GameLibraries_Click(object sender, RoutedEventArgs e) => _ = CheckFrameworksAsync(force: true);

    private void LibraryRepo_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _settings.LibraryRepo = TxtLibraryRepo.Text.Trim();
        SettingsStore.Save(_settings);
        _frameworks = null;
        Log(L.T("Kütüphane deposu kaydedildi."));
    }

    // ---------- Settings ----------
    private void SettingChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _applyingSettings) return;
        _settings.ForceCopy = ChkSettingForceCopy.IsChecked == true;
        _settings.AutoDeploy = ChkSettingAutoDeploy.IsChecked == true;
        _settings.ConfirmDestructive = ChkSettingConfirm.IsChecked == true;
        _settings.RelativeTimes = ChkSettingRelativeTimes.IsChecked == true;
        _settings.ShowSplash = ChkSettingShowSplash.IsChecked == true;
        _settings.PlayStartupSound = ChkSettingStartupSound.IsChecked == true;
        _settings.AutoScanOnStart = ChkSettingAutoScan.IsChecked == true;
        if (_settings.ShowGuide != (ChkSettingGuide.IsChecked == true))
        {
            _settings.ShowGuide = ChkSettingGuide.IsChecked == true;
            ApplyGuideVisibility();
            if (_settings.ShowGuide) KiraSay(new("happy", L.T("Geri döndüm! Özledin mi?")), 1, TimeSpan.Zero, force: true);
        }
        SettingsStore.Save(_settings);
        UpdateStatusBarMethod();
        if (_activeGame != null) RefreshActiveGameWorkspace();
        Log(L.T("Ayarlar kaydedildi."));
    }

    private void CardSize_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _applyingSettings || sender is not RadioButton { Tag: string size } || _settings.CardSize == size) return;
        _settings.CardSize = size;
        SettingsStore.Save(_settings);
        RebuildGamesRows();
    }

    private void UpdateCacheSizeText()
    {
        var mb = ArtCache.DiskSize() / 1024d / 1024d;
        TxtCacheSize.Text = L.F("Kapak ve logo görselleri · {0:0.0} MB. Silinirse gerektikçe yeniden indirilir.", mb);
    }

    private void ClearCache_Click(object sender, RoutedEventArgs e)
    {
        ArtCache.ClearDisk();
        UpdateCacheSizeText();
        Log(L.T("Görsel önbelleği temizlendi."));
    }

    private static void OpenPath(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private static string DataDir => Path.GetDirectoryName(SettingsStore.SettingsPath)!;

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(DataDir);
        OpenPath(DataDir);
    }

    private void OpenErrorLog_Click(object sender, RoutedEventArgs e)
    {
        var log = Path.Combine(DataDir, "error.log");
        if (File.Exists(log)) OpenPath(log);
        else MessageBox.Show(this, L.T("Henüz hata kaydı yok."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) => OpenPath("https://github.com/TroJan-real/ModKit");

    private void BuildLanguagePicker()
    {
        LanguagePicker.Children.Clear();
        foreach (var (code, name) in L.Languages)
        {
            var rb = new RadioButton { Content = name, Tag = code, GroupName = "Language", Style = (Style)FindResource("SegmentButton"), IsChecked = code == L.Code };
            rb.Checked += Language_Checked;
            LanguagePicker.Children.Add(rb);
        }
    }

    private void Language_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _applyingSettings || sender is not RadioButton { Tag: string code } || code == L.Code) return;
        // soru yeni dilde sorulur: dil secen kisi eskisini okuyamayabilir
        var map = code == "tr" ? new Dictionary<string, string>() : L.Load(code);
        string In(string tr) => map.TryGetValue(tr, out var v) && v.Length > 0 ? v : tr;
        if (MessageBox.Show(this, In("ModKit yeni dille yeniden başlatılsın mı?"), "ModKit", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            _applyingSettings = true; BuildLanguagePicker(); _applyingSettings = false;
            return;
        }
        if (_busy) { Log(L.T("Önce süren mod işleminin bitmesini bekle.")); return; }
        _settings.Language = code;
        SettingsStore.Save(_settings);
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false });
        Application.Current.Shutdown();
    }

    private void BuildThemePicker()
    {
        ThemePicker.Children.Clear();
        var current = Themes.Find(_settings.Theme).Name;
        foreach (var t in Themes.All)
        {
            var preview = new Border
            {
                Width = 52, Height = 32, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Center,
                Background = new SolidColorBrush(Themes.CanvasOf(t)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)), BorderThickness = new Thickness(1),
                Child = new Border
                {
                    Width = 22, Height = 7, CornerRadius = new CornerRadius(3.5), Margin = new Thickness(7, 0, 0, 7),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                    Background = new SolidColorBrush(Themes.Hex(t.Accent))
                }
            };
            var rb = new RadioButton
            {
                GroupName = "Theme", Tag = t.Name, ToolTip = t.Name, Style = (Style)FindResource("ThemeSwatch"), IsChecked = t.Name == current,
                Content = new StackPanel
                {
                    Children = { preview, new TextBlock { Text = t.Name, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) } }
                }
            };
            System.Windows.Automation.AutomationProperties.SetName(rb, t.Name);
            rb.Checked += Theme_Checked;
            ThemePicker.Children.Add(rb);
        }
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _applyingSettings || sender is not RadioButton { Tag: string name }) return;
        _settings.Theme = name;
        SettingsStore.Save(_settings);
        Themes.Apply(name);
    }

    // ---------- Mod profilleri ----------
    private async void SwitchProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_activeGame == null || sender is not Button { CommandParameter: string name }) return;
        bool copy = _settings.ForceCopy;
        if (await RunModOp(L.F("'{0}' profiline geçiliyor…", name), s =>
            {
                var res = s.SwitchProfile(name, copy);
                return L.F("Profil: {0} ({1} dosya dağıtıldı, {2} kaldırıldı)", name, res.Linked + res.Copied, res.Removed);
            }))
            RefreshAddedGamesUi();
    }

    private void NewModProfile_Click(object sender, RoutedEventArgs e)
    {
        BtnNewProfile.Visibility = Visibility.Collapsed;
        TxtNewProfile.Text = "";
        TxtNewProfile.Visibility = Visibility.Visible;
        TxtNewProfile.Focus();
    }

    private async void TxtNewProfile_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CloseNewProfileBox(); return; }
        if (e.Key != Key.Enter || _activeGame == null) return;
        var name = TxtNewProfile.Text.Trim();
        CloseNewProfileBox();
        if (name.Length == 0) return;
        bool copy = _settings.ForceCopy;
        if (await RunModOp(L.F("'{0}' profili oluşturuluyor…", name), s =>
            {
                s.CreateProfile(name);
                s.SwitchProfile(name, copy);
                return L.F("Yeni profil: {0}. Tüm modlar bu profilde kapalı; istediklerini aç.", name);
            }))
            RefreshAddedGamesUi();
    }

    private void TxtNewProfile_LostFocus(object sender, RoutedEventArgs e) => CloseNewProfileBox();

    private void CloseNewProfileBox()
    {
        TxtNewProfile.Visibility = Visibility.Collapsed;
        BtnNewProfile.Visibility = Visibility.Visible;
    }

    private async void DeleteModProfile_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // ust dugmeye (profile gec) gitmesin
        if (_activeGame == null || sender is not Button { CommandParameter: string name }) return;
        if (MessageBox.Show(this, L.F("'{0}' profili silinsin mi? Modlar silinmez, sadece bu profilin seçimi gider.", name), L.T("Profili sil"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        await RunModOp(L.T("Profil siliniyor…"), s => { s.DeleteProfile(name); return L.F("Profil silindi: {0}", name); });
    }

    private void ResetSettings_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, L.T("Tüm ayarlar varsayılana dönsün mü? Eklediğin oyunlar ve modlar etkilenmez."), L.T("Ayarları sıfırla"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _settings = new AppSettings { Recent = _settings.Recent, GuideDone = _settings.GuideDone };
        SettingsStore.Save(_settings);
        Themes.Apply(_settings.Theme);
        ApplySettingsToUi();
        ScanPathsList.ItemsSource = null;
        ScanPathsList.ItemsSource = _settings.ScanPaths;
        _frameworks = null;
        RebuildGamesRows();
        Log(L.T("Ayarlar sıfırlandı."));
    }

    private void AddScanPath_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = L.T("Taranacak oyun kütüphanesi klasörü seç") };
        if (dlg.ShowDialog(this) != true) return;
        if (!_settings.ScanPaths.Contains(dlg.FolderName, StringComparer.OrdinalIgnoreCase))
        {
            _settings.ScanPaths.Add(dlg.FolderName);
            SettingsStore.Save(_settings);
            ScanPathsList.ItemsSource = null;
            ScanPathsList.ItemsSource = _settings.ScanPaths;
            ScanLibrariesAsync();
        }
    }

    private void RemoveScanPath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string path)
        {
            _settings.ScanPaths.Remove(path);
            SettingsStore.Save(_settings);
            ScanPathsList.ItemsSource = null;
            ScanPathsList.ItemsSource = _settings.ScanPaths;
        }
    }

    private static string MakeMonogram(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length >= 2) return $"{char.ToUpperInvariant(words[0][0])}{char.ToUpperInvariant(words[1][0])}";
        return name.Length >= 2 ? name[..2].ToUpperInvariant() : name.ToUpperInvariant();
    }
}

public class GameTileItem : INotifyPropertyChanged
{
    private ImageSource? _logo;

    public required DetectionResult Detection { get; init; }
    public string Name { get; init; } = "";
    public string GameRoot { get; init; } = "";
    public string Monogram { get; init; } = "";
    public Brush BadgeBrush { get; init; } = Brushes.DimGray;
    public ImageSource? IconImage { get; init; }
    public Visibility IconVisibility { get; init; } = Visibility.Collapsed;
    public Visibility MonogramVisibility { get; init; } = Visibility.Visible;
    public string ModCountText { get; init; } = "";
    public string? RailTag { get; init; }
    public string ToolTipText { get; init; } = "";

    /// <summary>Oyunun resmi logosu (Steam). Bulunamazsa null; arayuz exe ikonu / monogram kullanir.</summary>
    public ImageSource? LogoImage
    {
        get => _logo;
        private set
        {
            _logo = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LogoImage)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LogoVisibility)));
        }
    }

    public Visibility LogoVisibility => _logo != null ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void StartLogoLoad()
    {
        var appId = Detection.Profile.SteamAppId;
        if (string.IsNullOrWhiteSpace(appId)) return;

        var cached = ArtCache.PeekGameLogo(appId);
        if (cached != null) { _logo = cached; return; }

        _ = LoadLogoAsync(appId);
    }

    private async Task LoadLogoAsync(string appId)
    {
        var img = await ArtCache.GetGameLogoAsync(appId);
        if (img == null) return;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        await dispatcher.InvokeAsync(() => { LogoImage = img; });
    }
}

public class ProfileRowItem : INotifyPropertyChanged
{
    private bool _logoRequested;
    private ImageSource? _logo;

    public ProfileRowItem(GameProfile profile) => Profile = profile;

    public GameProfile Profile { get; }
    public string Name => Profile.Name;
    public string ModFolderDisplay => string.IsNullOrWhiteSpace(Profile.ModFolder) ? L.T("(oyun kökü)") : Profile.ModFolder;
    public string SteamIdDisplay => string.IsNullOrWhiteSpace(Profile.SteamAppId) ? "—" : Profile.SteamAppId;
    public string RulesCountDisplay => L.F("{0} kural", Profile.Rules.Count);

    /// <summary>Satir ekrana geldiginde (binding okununca) logo tembel olarak yuklenir.</summary>
    public ImageSource? Logo
    {
        get
        {
            if (!_logoRequested)
            {
                _logoRequested = true;
                BeginLoadLogo();
            }
            return _logo;
        }
    }

    public Visibility LogoVisibility => _logo != null ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void BeginLoadLogo()
    {
        var appId = Profile.SteamAppId;
        if (string.IsNullOrWhiteSpace(appId)) return;

        var cached = ArtCache.PeekGameLogo(appId);
        if (cached != null) { _logo = cached; return; }

        _ = LoadAsync(appId);
    }

    private async Task LoadAsync(string appId)
    {
        var img = await ArtCache.GetGameLogoAsync(appId);
        if (img == null) return;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        await dispatcher.InvokeAsync(() =>
        {
            _logo = img;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Logo)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LogoVisibility)));
        });
    }
}

public record ProfileRow(string Name, int EnabledCount, bool IsActive)
{
    public string? Tag => IsActive ? "Active" : null;
    public string CountLabel => EnabledCount.ToString();
    public string DisplayName => Name == ModStore.DefaultProfile ? L.T(Name) : Name;
    public Visibility DeleteVisibility => IsActive ? Visibility.Collapsed : Visibility.Visible;
}

public class ModRowItem
{
    public required ModEntry Entry { get; init; }
    public string Name { get; init; } = "";
    public int Priority { get; init; }
    public string PriorityLabel { get; init; } = "";
    public bool CanMoveDown { get; init; }
    public bool CanMoveUp { get; init; }
    public string StatusLabel { get; init; } = "";
    public Brush StatusBrush { get; init; } = Brushes.Green;
    public string FileCountLabel { get; init; } = "";
    public string ConflictLabel { get; init; } = "";
    public Brush ConflictBrush { get; init; } = Brushes.Gray;
    public string AddedDisplay { get; init; } = "";
}

public enum GameCardKind { Added, Detected, Supported }

/// <summary>Oyunlar sayfasindaki poster kart. Gorsel bellekte tutulmaz; ekrana gelince onbellekten/internetten alinir.</summary>
public class GameCardItem : INotifyPropertyChanged
{
    bool _loading;

    public GameCardKind Kind { get; init; }
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Monogram { get; init; } = "";
    public Brush BadgeBrush { get; init; } = Brushes.DimGray;
    public string? AppId { get; init; }
    public object? Payload { get; init; }
    public string ToolTipText { get; init; } = "";

    public double CardWidth { get; set; } = 190;
    public double CardHeight => CardWidth * 1.5;

    public Visibility SubtitleVisibility => string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility RemoveVisibility => Kind == GameCardKind.Added ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AddBadgeVisibility => Kind == GameCardKind.Detected ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MonogramVisibility => ArtCache.PeekPoster(AppId) == null ? Visibility.Visible : Visibility.Collapsed;

    public ImageSource? Poster
    {
        get
        {
            var img = ArtCache.PeekPoster(AppId);
            if (img == null) RequestLoad();
            return img;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    void RequestLoad()
    {
        if (_loading || string.IsNullOrWhiteSpace(AppId)) return;
        _loading = true;
        _ = LoadAsync();
    }

    async Task LoadAsync()
    {
        try
        {
            var img = await ArtCache.GetPosterAsync(AppId);
            if (img == null) return;
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;
            await dispatcher.InvokeAsync(() =>
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Poster)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MonogramVisibility)));
            });
        }
        finally
        {
            _loading = false;
        }
    }
}

public abstract class GamesRow { }

public class SectionRow : GamesRow
{
    public string Title { get; init; } = "";
    public string CountText { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public bool ShowSort { get; init; }
    public string SortText { get; init; } = "";
    public Visibility SubtitleVisibility => string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility SortVisibility => ShowSort ? Visibility.Visible : Visibility.Collapsed;
}

public class NoteRow : GamesRow
{
    public string Text { get; init; } = "";
}

public class CardsRow : GamesRow
{
    public List<GameCardItem> Cards { get; init; } = [];
}
