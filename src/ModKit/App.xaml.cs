using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using ModKit.Core;

namespace ModKit;

public partial class App : Application
{
    // Acilis ekrani bundan kisa surerse yanip sonmus gibi gorunur
    const int MinSplashMs = 900;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // modkit://install baglantisiyla acildiysa ve ModKit zaten aciksa, baglantiyi ona verip kapan
        var linkArg = e.Args.FirstOrDefault(a => a.StartsWith(SiteMods.Scheme + ":", StringComparison.OrdinalIgnoreCase));
        if (linkArg != null && SiteMods.TrySendToRunning(linkArg)) { Shutdown(); return; }

        // Beklenmeyen hatada uygulama aniden kapanmasin: mesaj goster, kaydet, devam et.
        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception);
            MessageBox.Show(L.F("Beklenmeyen bir hata oluştu, uygulama açık kalıyor.\n\n{0}\n\nDetay: {1}", args.Exception.Message, @"%APPDATA%\ModKit\error.log"),
                "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };

        // Acilis ekrani kapanirken uygulama kapanmasin; ana pencere hazir olunca normale doneriz.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var settings = SettingsStore.Load();
        L.Use(settings.Language);
        UiTranslator.Install();
        Themes.Apply(settings.Theme);
        SplashWindow? splash = settings.ShowSplash ? new SplashWindow() : null;
        splash?.Show();
        var started = DateTime.UtcNow;

        try
        {
            splash?.SetProgress(0.2, L.T("Oyun profilleri yükleniyor…"));
            var profilesDir = Path.Combine(AppContext.BaseDirectory, "profiles");
            List<GameProfile> profiles = await Task.Run(() => GameDetector.LoadProfiles(profilesDir));

            splash?.SetProgress(0.7, L.F("{0} oyun profili yüklendi · arayüz hazırlanıyor…", profiles.Count));
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);

            var main = new MainWindow(settings, profiles);
            MainWindow = main;

            if (splash != null)
            {
                var elapsed = (DateTime.UtcNow - started).TotalMilliseconds;
                if (elapsed < MinSplashMs) await Task.Delay((int)(MinSplashMs - elapsed));
                await splash.CompleteAsync();
            }

            if (settings.PlayStartupSound) StartupSound.Play();
            main.PrepareIntro();
            main.Show();
            main.PlayIntro();
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            splash?.Close();
            var stop = new System.Threading.CancellationTokenSource();
            main.Closed += (_, _) => stop.Cancel();
            SiteMods.Listen(link => main.Dispatcher.InvokeAsync(() => main.HandleSiteLink(link)), stop.Token);
            if (SiteMods.Parse(linkArg) is { } first) main.HandleSiteLink(first);
        }
        catch (Exception ex)
        {
            splash?.Close();
            MessageBox.Show(L.F("ModKit başlatılamadı:\n{0}", ex.Message), "ModKit", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    static void LogCrash(Exception ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModKit");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch (Exception) { }
    }
}
