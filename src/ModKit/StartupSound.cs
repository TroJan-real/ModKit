using System;
using System.IO;
using System.Media;
using System.Windows;

namespace ModKit;

/// <summary>Uygulama acilirken calan ses (Assets/startup.wav, exe icine gomulu).</summary>
public static class StartupSound
{
    static SoundPlayer? _player; // calarken toplanmasin

    public static void Play()
    {
        try
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/startup.wav"));
            if (info == null) return;
            var ms = new MemoryStream();
            using (info.Stream) info.Stream.CopyTo(ms);
            ms.Position = 0;
            _player = new SoundPlayer(ms);
            _player.Play(); // asenkron calar, arayuzu bloklamaz
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            // ses cihazi yoksa sessizce gec
        }
    }
}
