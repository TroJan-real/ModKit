using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using ModKit.Core;

namespace ModKit;

/// <summary>Turun bir adimi (Title/Text cevrilmis gelir). Enter: adim acilinca calisir (sayfa degistirme gibi). Target: vurgulanacak oge.</summary>
public sealed record GuideStep(string Mood, string Title, string Text, Action? Enter = null, Func<FrameworkElement?>? Target = null);

/// <summary>
/// Sag alt kosedeki rehber asistan (Kira). Konusmadiginda gizlidir. Iki hali var:
/// Tur: ilk acilista uygulamayi adim adim anlatir (dugmeli balon).
/// Sohbet: kisa bir cumle soyler (hos geldin, oyun, saat...), birkac saniye sonra kendiliginden iner.
/// Ne zaman ne soyleyecegine MainWindow karar verir (MainWindow.Guide.cs, GuideLines.cs).
/// </summary>
public partial class GuideAssistant : UserControl
{
    /// <summary>Duygu adi = Assets/guide/&lt;ad&gt;.png. Hepsi ayni tuval boyutunda, karakter ayni olcekte.</summary>
    public static readonly string[] Moods = ["wave", "point", "smile", "happy", "think", "wink", "shy", "surprised", "pout", "sad", "sleepy"];

    const double TourHeight = 300;   // tur sirasinda karakter boyu
    const double ChatHeight = 230;   // kisa sohbette
    const double CanvasAspect = 600.0 / 760.0; // gorsellerin en/boy orani (tools/guide_images.py ile ayni)

    enum Mode { Hidden, Tour, Chat, Leaving }

    static readonly Dictionary<string, BitmapImage> Images = new();

    IReadOnlyList<GuideStep> _steps = [];
    int _index;
    Mode _mode = Mode.Hidden;
    string _mood = "";
    string _fullText = "";
    int _typed;
    bool _hover;
    bool _retreating;
    double _charHeight = TourHeight;
    readonly DispatcherTimer _typer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    readonly DispatcherTimer _chatTimer = new();

    /// <summary>Gosterilen adim degisti (null: tur bitti, vurguyu kaldir).</summary>
    public event Action<GuideStep?>? StepShown;
    /// <summary>Tur bitti. true: sonuna kadar izlendi, false: gecildi.</summary>
    public event Action<bool>? TourEnded;

    public bool IsTourRunning => _mode == Mode.Tour;

    public GuideAssistant()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
        Character.Width = TourHeight * CanvasAspect;
        Character.Height = TourHeight;
        _typer.Tick += (_, _) => TypeTick();
        _chatTimer.Tick += (_, _) =>
        {
            _chatTimer.Stop();
            if (_mode == Mode.Chat && !_hover) Retreat();
        };
    }

    // ------------------------------------------------------------------ Disari acik islemler

    public void StartTour(IReadOnlyList<GuideStep> steps)
    {
        if (steps.Count == 0) return;
        _chatTimer.Stop();
        _steps = steps;
        _index = 0;
        _mode = Mode.Tour;
        ResizeCharacter(TourHeight);
        Appear();
        BuildDots();
        ShowStep(animateBubble: true);
    }

    /// <summary>
    /// Kisa bir cumle soyle, sonra kendiliginden in. Tur suruyorsa ya da zaten konusuyorsa (force degilse) soylemez.
    /// Soylediyse true.
    /// </summary>
    public bool Chat(string mood, string text, bool force = false)
    {
        if (_mode == Mode.Tour) return false;
        if (_mode == Mode.Chat && !force) return false;
        _mode = Mode.Chat;
        ResizeCharacter(ChatHeight);
        Appear();
        SetMood(mood);
        TxtTitle.Text = "";
        TxtStep.Text = "";
        ButtonRow.Visibility = Visibility.Collapsed;
        StepDots.Visibility = Visibility.Collapsed;
        TypeText(text);
        ShowBubble();
        // Okuma suresi: yazilma suresi + metin uzunluguna gore, 4-10 sn arasi
        var typing = text.Length / 2.0 * 16;
        _chatTimer.Stop();
        _chatTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(typing + 2400 + text.Length * 38, 4000, 10000));
        _chatTimer.Start();
        return true;
    }

    /// <summary>Animasyonsuz hemen kaybol (ayar kapatildi, gecmis paneli acildi...).</summary>
    public void HideNow()
    {
        _mode = Mode.Hidden;
        _retreating = false;
        _typer.Stop();
        _chatTimer.Stop();
        StepShown?.Invoke(null);
        BubbleHost.BeginAnimation(OpacityProperty, null);
        BubbleHost.Opacity = 0;
        BubbleHost.Visibility = Visibility.Collapsed;
        ImgBack.BeginAnimation(OpacityProperty, null);
        ImgBack.Source = null;
        Visibility = Visibility.Collapsed;
    }

    // ------------------------------------------------------------------ Tur

    void ShowStep(bool animateBubble)
    {
        var step = _steps[_index];
        step.Enter?.Invoke();
        SetMood(step.Mood);
        TxtTitle.Text = step.Title;
        TxtStep.Text = $"{_index + 1}/{_steps.Count}";
        ButtonRow.Visibility = Visibility.Visible;
        BtnBack.Visibility = _index > 0 ? Visibility.Visible : Visibility.Collapsed;
        BtnNext.Content = _index == _steps.Count - 1 ? L.T("Bitir ✓") : L.T("İleri →");
        BtnSkip.Visibility = _index == _steps.Count - 1 ? Visibility.Hidden : Visibility.Visible;
        StepDots.Visibility = Visibility.Visible;
        UpdateDots();
        TypeText(step.Text);
        if (animateBubble || BubbleHost.Visibility != Visibility.Visible) ShowBubble();
        // Sayfa degistiyse yerlesim bitince vurgula
        Dispatcher.BeginInvoke(() => { if (_mode == Mode.Tour) StepShown?.Invoke(step); }, DispatcherPriority.Loaded);
    }

    void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_mode != Mode.Tour) return;
        if (_typed < _fullText.Length) { FinishTyping(); return; } // ilk tik: yaziyi tamamla
        if (_index < _steps.Count - 1) { _index++; ShowStep(false); }
        else FinishTour();
    }

    void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_mode != Mode.Tour || _index == 0) return;
        _index--;
        ShowStep(false);
    }

    void Skip_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == Mode.Tour) SkipTour();
    }

    void Close_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == Mode.Tour) SkipTour();
        else if (_mode == Mode.Chat) Retreat();
    }

    void FinishTour()
    {
        StepShown?.Invoke(null);
        TourEnded?.Invoke(true);
        Retreat();
    }

    void SkipTour()
    {
        StepShown?.Invoke(null);
        TourEnded?.Invoke(false);
        _mode = Mode.Hidden; // Chat kabul etsin
        Chat("pout", L.T("Peki peki… Ara sıra uğrarım. Turu istersen Ayarlar'dan tekrar başlatabilirsin."));
    }

    void Character_Click(object sender, MouseButtonEventArgs e)
    {
        if (_mode == Mode.Tour) Next_Click(sender, e); // karaktere tiklamak "ileri" gibi
        else if (_mode == Mode.Chat)
        {
            if (_typed < _fullText.Length) FinishTyping();
            else Retreat();
        }
    }

    // Fare balonun ya da karakterin ustundeyken sohbet kapanmasin (okuyordur)
    void Hover_Enter(object sender, MouseEventArgs e) => _hover = true;

    void Hover_Leave(object sender, MouseEventArgs e)
    {
        _hover = false;
        if (_mode == Mode.Chat && !_chatTimer.IsEnabled)
        {
            _chatTimer.Interval = TimeSpan.FromSeconds(1.5);
            _chatTimer.Start();
        }
    }

    // ------------------------------------------------------------------ Gorsel ve animasyon

    static ImageSource? LoadMood(string mood)
    {
        if (Images.TryGetValue(mood, out var img)) return img;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri($"pack://application:,,,/Assets/guide/{mood}.png");
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            Images[mood] = bmp;
            return bmp;
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or UriFormatException)
        {
            return null;
        }
    }

    void SetMood(string mood)
    {
        if (mood == _mood && ImgFront.Source != null) return;
        _mood = mood;
        var next = LoadMood(mood);
        if (ImgFront.Source == null || Visibility != Visibility.Visible)
        {
            // Gizliyken: gecis animasyonu olmadan dogrudan koy
            ImgBack.BeginAnimation(OpacityProperty, null);
            ImgBack.Source = null;
            ImgFront.BeginAnimation(OpacityProperty, null);
            ImgFront.Opacity = 1;
            ImgFront.Source = next;
            return;
        }

        // Capraz gecis: yenisi belirirken eskisi kaybolur, gecis bitince eskisi tamamen kaldirilir.
        // (Eskisi arkada kalirsa iki pozun farki yeni gorselin saydam yerlerinden gorunur: "iki Kira".)
        var old = ImgFront.Source;
        ImgBack.Source = old;
        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220));
        fadeOut.Completed += (_, _) => { if (ImgBack.Source == old) ImgBack.Source = null; };
        ImgBack.BeginAnimation(OpacityProperty, fadeOut);
        ImgFront.Source = next;
        ImgFront.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        var pop = new DoubleAnimation(0.97, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        CharScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        CharScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }

    /// <summary>Alttan yukari kayarak gelir, sonra hafifce suzulur. Zaten ekrandaysa (inmiyorsa) bir sey yapmaz.
    /// Inerken tekrar cagrilirsa bulundugu yerden geri cikar (en alta isinlanmaz).</summary>
    void Appear()
    {
        if (Visibility == Visibility.Visible && !_retreating) return;
        bool fromHidden = Visibility != Visibility.Visible;
        _retreating = false;
        Visibility = Visibility.Visible;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; // geri esneme yok: ziplamadan yerine oturur
        var rise = fromHidden
            ? new DoubleAnimation(_charHeight + 20, 0, TimeSpan.FromMilliseconds(460)) { EasingFunction = ease }
            : new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease };
        rise.Completed += (_, _) => { if (!_retreating && _mode != Mode.Hidden) StartBob(); };
        CharShift.BeginAnimation(TranslateTransform.YProperty, rise);
        Character.BeginAnimation(OpacityProperty, fromHidden
            ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
            : new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)));
    }

    /// <summary>Balonu kapat, asagi kayarak ve solarak kaybol.</summary>
    void Retreat()
    {
        _chatTimer.Stop();
        _typer.Stop();
        _mode = Mode.Leaving;
        _retreating = true;
        FadeBubble();
        // EaseIn (geri esneme degil): once yukari ziplamaz, yavasca baslayip asagi kayar
        var down = new DoubleAnimation(_charHeight + 20, TimeSpan.FromMilliseconds(380))
        {
            BeginTime = TimeSpan.FromMilliseconds(100),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        down.Completed += (_, _) =>
        {
            if (!_retreating) return; // bu arada tekrar konusmaya basladi
            _retreating = false;
            _mode = Mode.Hidden;
            BubbleHost.Visibility = Visibility.Collapsed;
            ImgBack.BeginAnimation(OpacityProperty, null);
            ImgBack.Source = null;
            Visibility = Visibility.Collapsed;
        };
        CharShift.BeginAnimation(TranslateTransform.YProperty, down);
        Character.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(280)) { BeginTime = TimeSpan.FromMilliseconds(200) });
    }

    void StartBob()
    {
        var bob = new DoubleAnimation(0, -4, TimeSpan.FromSeconds(1.6))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        CharShift.BeginAnimation(TranslateTransform.YProperty, bob);
    }

    void ResizeCharacter(double height)
    {
        _charHeight = height;
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var d = TimeSpan.FromMilliseconds(Visibility == Visibility.Visible && !_retreating && Character.ActualHeight > 0 ? 320 : 0);
        Character.BeginAnimation(HeightProperty, new DoubleAnimation(height, d) { EasingFunction = ease });
        Character.BeginAnimation(WidthProperty, new DoubleAnimation(height * CanvasAspect, d) { EasingFunction = ease });
    }

    void ShowBubble()
    {
        // Gorselin solunda saydam pay var (tuval 600 genislik, karakter ~%60'i): balon karaktere yanassin.
        // Balon karakterin gogus hizasinda dursun.
        BubbleHost.Margin = new Thickness(0, 0, -_charHeight * CanvasAspect * 0.17, _charHeight * 0.23);
        if (BubbleHost.Visibility == Visibility.Visible && BubbleHost.Opacity > 0.99) return;
        BubbleHost.Visibility = Visibility.Visible;
        BubbleHost.Opacity = 0;
        var ease = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
        var begin = TimeSpan.FromMilliseconds(180); // karakter yukselirken biraz beklesin
        BubbleHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { BeginTime = begin });
        BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.9, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease, BeginTime = begin });
        BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.9, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease, BeginTime = begin });
        BubbleShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease, BeginTime = begin });
    }

    void FadeBubble()
    {
        if (BubbleHost.Visibility != Visibility.Visible) return;
        BubbleHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)));
    }

    // ------------------------------------------------------------------ Daktilo efekti

    void TypeText(string text)
    {
        _fullText = text;
        _typed = 0;
        TxtBody.Text = "";
        // Yazi bitince balon boyu degismesin: once tam metinle olc, sonra bos baslat
        TxtBody.MinHeight = MeasureTextHeight(text);
        _typer.Start();
    }

    double MeasureTextHeight(string text)
    {
        var probe = new TextBlock { Text = text, FontSize = TxtBody.FontSize, LineHeight = TxtBody.LineHeight, TextWrapping = TextWrapping.Wrap, FontFamily = TxtBody.FontFamily };
        probe.Measure(new Size(Bubble.Width - Bubble.Padding.Left - Bubble.Padding.Right - 2, double.PositiveInfinity));
        return probe.DesiredSize.Height;
    }

    void TypeTick()
    {
        _typed = Math.Min(_fullText.Length, _typed + 2);
        TxtBody.Text = _fullText[.._typed];
        if (_typed >= _fullText.Length) _typer.Stop();
    }

    void FinishTyping()
    {
        _typer.Stop();
        _typed = _fullText.Length;
        TxtBody.Text = _fullText;
    }

    // ------------------------------------------------------------------ Adim noktalari

    void BuildDots()
    {
        StepDots.Items.Clear();
        for (int i = 0; i < _steps.Count; i++)
            StepDots.Items.Add(new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 5, 0) });
    }

    void UpdateDots()
    {
        var on = (Brush)FindResource("AccentOrangeBrush");
        var off = (Brush)FindResource("BorderSubtleBrush");
        for (int i = 0; i < StepDots.Items.Count; i++)
            if (StepDots.Items[i] is Ellipse el)
            {
                el.Fill = i == _index ? on : off;
                el.Width = i == _index ? 16 : 6;
            }
    }
}
