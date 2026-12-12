using System;
using System.Collections.Generic;
using System.IO;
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

        // Beklenmeyen hatada uygulama aniden kapanmasin: mesaj goster, kaydet, devam et.
        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception);
            MessageBox.Show($"Beklenmeyen bir hata oluştu, uygulama açık kalıyor.\n\n{args.Exception.Message}\n\nDetay: %APPDATA%\\ModKit\\error.log",
                "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };

        // Acilis ekrani kapanirken uygulama kapanmasin; ana pencere hazir olunca normale doneriz.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var settings = SettingsStore.Load();
        Themes.Apply(settings.Theme);
        SplashWindow? splash = settings.ShowSplash ? new SplashWindow() : null;
        splash?.Show();
        var started = DateTime.UtcNow;

        try
        {
            splash?.SetProgress(0.2, "Oyun profilleri yükleniyor…");
            var profilesDir = Path.Combine(AppContext.BaseDirectory, "profiles");
            List<GameProfile> profiles = await Task.Run(() => GameDetector.LoadProfiles(profilesDir));

            splash?.SetProgress(0.7, $"{profiles.Count} oyun profili yüklendi · arayüz hazırlanıyor…");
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
        }
        catch (Exception ex)
        {
            splash?.Close();
            MessageBox.Show($"ModKit başlatılamadı:\n{ex.Message}", "ModKit", MessageBoxButton.OK, MessageBoxImage.Error);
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
