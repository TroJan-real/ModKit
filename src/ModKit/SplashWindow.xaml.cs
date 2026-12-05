using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ModKit;

/// <summary>
/// Acilis ekrani: hareketli renkli arka plan, ortada ModKit yazisi ve donen halka.
/// Yukleme bitince halka kaybolur, ModKit yazisi yavasca soner, uygulama acilir.
/// </summary>
public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        Opacity = 0;
        BuildBackground();
        Loaded += (_, _) => StartAnimations();
    }

    // (renk, genislik, yukseklik, sol, ust, kayma X, kayma Y, sure sn, buyume)
    static readonly (string Color, double W, double H, double L, double T, double Dx, double Dy, double Sec, double Grow)[] Blobs =
    [
        ("#E2501E", 760, 640, -280, -280, 150, 110, 9.0, 1.12),   // turuncu-kirmizi (sol ust)
        ("#7C5CFF", 1020, 660, 140, 160, -180, 70, 11.0, 1.10),   // mor bant (orta)
        ("#E8742A", 780, 580, -220, 320, 160, -90, 13.0, 1.15),   // turuncu (sol alt)
        ("#3F4FE8", 840, 580, 500, -250, -130, 120, 10.0, 1.12),  // mavi (sag ust)
        ("#8C0F22", 620, 520, 700, 250, -110, -100, 12.0, 1.10),  // koyu kirmizi (sag)
        ("#0E0012", 600, 440, 280, 380, 150, -40, 8.0, 1.18)      // koyu bosluk (alt orta)
    ];

    void BuildBackground()
    {
        foreach (var b in Blobs)
        {
            var c = (Color)ColorConverter.ConvertFromString(b.Color);
            var brush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0xFF, c.R, c.G, c.B), 0.0),
                    new GradientStop(Color.FromArgb(0xC8, c.R, c.G, c.B), 0.45),
                    new GradientStop(Color.FromArgb(0x00, c.R, c.G, c.B), 1.0)
                }
            };
            var move = new TranslateTransform();
            var scale = new ScaleTransform(1, 1);
            var group = new TransformGroup();
            group.Children.Add(scale);
            group.Children.Add(move);

            var el = new Ellipse
            {
                Width = b.W,
                Height = b.H,
                Fill = brush,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = group
            };
            Canvas.SetLeft(el, b.L);
            Canvas.SetTop(el, b.T);
            Stage.Children.Add(el);

            var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            DoubleAnimation Loop(double to, double sec, double from = 0) => new(from, to, TimeSpan.FromSeconds(sec))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = ease
            };
            move.BeginAnimation(TranslateTransform.XProperty, Loop(b.Dx, b.Sec));
            move.BeginAnimation(TranslateTransform.YProperty, Loop(b.Dy, b.Sec * 1.27));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Loop(b.Grow, b.Sec * 0.9, 1));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Loop(b.Grow, b.Sec * 1.1, 1));
        }
    }

    void StartAnimations()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)));

        TxtLogo.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)) { BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = ease });
        var grow = new DoubleAnimation(0.92, 1, TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = ease };
        LogoScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        LogoScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);

        SpinnerHost.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromMilliseconds(600) });
        SpinArc.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.0)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    /// <summary>Eski cagrilarla uyum icin; ilerleme cubugu yok, sadece halka doner.</summary>
    public void SetProgress(double fraction, string status) { }

    static Task Fade(UIElement el, double to, int ms, bool easeInOut = false)
    {
        var tcs = new TaskCompletionSource();
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = easeInOut
                ? new CubicEase { EasingMode = EasingMode.EaseInOut }
                : new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        anim.Completed += (_, _) => tcs.TrySetResult();
        el.BeginAnimation(OpacityProperty, anim);
        return tcs.Task;
    }

    /// <summary>Yukleme bitti: halka kaybolur, ModKit yazisi yavasca soner (arka plan hareket etmeye devam eder).</summary>
    public async Task CompleteAsync()
    {
        _ = Fade(SpinnerHost, 0, 350);
        await Task.Delay(250);
        // yazi hafifce kuculerek yavasca sonsun
        var shrink = new DoubleAnimation(1, 1.06, TimeSpan.FromMilliseconds(1500));
        LogoScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        LogoScale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
        await Fade(TxtLogo, 0, 1500, easeInOut: true);
    }

    /// <summary>Tum ekran saydamlasir (uygulama altinda belirirken).</summary>
    public Task FadeOutAsync() => Fade(this, 0, 650, easeInOut: true);
}
