using ModKit.Core;
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ModKit;

/// <summary>Acilis ekrani: logo, surum, gercek yukleme durumu ve ince ilerleme cubugu.</summary>
public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        var v = typeof(SplashWindow).Assembly.GetName().Version;
        TxtVersion.Text = v == null ? "" : $"v{v.Major}.{v.Minor}.{v.Build}";
        SourceInitialized += (_, _) => RoundCorners();
        Loaded += (_, _) => { FadeIn(Brand, 0); FadeIn(Headline, 90); };
    }

    static void FadeIn(FrameworkElement el, int delayMs)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var begin = TimeSpan.FromMilliseconds(delayMs);
        el.RenderTransform = new TranslateTransform(0, 8);
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { BeginTime = begin, EasingFunction = ease });
        el.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(320)) { BeginTime = begin, EasingFunction = ease });
    }

    public void SetProgress(double fraction, string status)
    {
        TxtStatus.Text = status;
        BarScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(Math.Clamp(fraction, 0, 1), TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Cubuk sona dolar, kisa bir an "Hazır" yazar.</summary>
    public Task CompleteAsync()
    {
        SetProgress(1, L.T("Hazır"));
        return Task.Delay(260);
    }

    // Windows 11: pencere koselerini sistemin kendisi yuvarlatir (Windows 10'da etkisiz, koseler duz kalir).
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    void RoundCorners()
    {
        int round = 2; // DWMWCP_ROUND
        try { DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, sizeof(int)); }
        catch (DllNotFoundException) { }
    }
}
