using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ModKit.Core;

public static class ExeIconHelper
{
    static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyIcon(IntPtr hIcon);

    public static ImageSource? GetIcon(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !OperatingSystem.IsWindows() || !File.Exists(exePath))
            return null;

        return Cache.GetOrAdd(exePath, static path =>
        {
            var large = new IntPtr[1];
            try
            {
                if (ExtractIconEx(path, 0, large, null, 1) > 0 && large[0] != IntPtr.Zero)
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(
                        large[0],
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(48, 48));
                    src.Freeze();
                    return src;
                }
            }
            catch { }
            finally
            {
                if (large[0] != IntPtr.Zero)
                    DestroyIcon(large[0]);
            }
            return null;
        });
    }
}
