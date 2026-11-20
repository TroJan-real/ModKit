using System.Runtime.InteropServices;

namespace ModKit;

/// <summary>Sabit bağlantı (hardlink): aynı veriye ikinci bir isim. Disk alanı harcamaz.
/// Aynı sürücüde olmak zorunda; olmazsa false döner ve çağıran kopyalamaya düşer.</summary>
static class FileLinker
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateHardLinkW")]
    static extern bool CreateHardLinkWin(string newFile, string existingFile, IntPtr security);

    [DllImport("libc", SetLastError = true, EntryPoint = "link")]
    static extern int LinkUnix(string existing, string newPath);

    public static bool TryHardLink(string source, string destination)
    {
        try
        {
            if (OperatingSystem.IsWindows()) return CreateHardLinkWin(destination, source, IntPtr.Zero);
            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) return LinkUnix(source, destination) == 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        return false;
    }
}
