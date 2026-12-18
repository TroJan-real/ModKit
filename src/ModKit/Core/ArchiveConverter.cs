using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace ModKit.Core;

/// <summary>.7z / .rar / .tar / .gz arsivlerini gecici bir .zip'e cevirir; kurulum akisi zip uzerinden devam eder.</summary>
public static class ArchiveConverter
{
    static readonly string[] Extensions = [".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".xz"];

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    static bool IsSevenZip(string path)
    {
        Span<byte> sig = stackalloc byte[6];
        using var f = File.OpenRead(path);
        return f.Read(sig) == 6 && sig.SequenceEqual(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C });
    }

    public static string ConvertToZip(string archivePath)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"modkit_{Guid.NewGuid():N}.zip");
        try
        {
            // Sirali okuma (hizli, solid arsivlerde sart). 7z sadece arsiv uzerinden okunabilir;
            // tar.gz/rar/zip/tar ise okuyucuyla (tar.gz'yi arsiv acamaz, ExtractAllEntries 7z/solid disinda calismaz).
            using var archive = IsSevenZip(archivePath) ? ArchiveFactory.OpenArchive(archivePath) : null;
            using var reader = archive?.ExtractAllEntries() ?? ReaderFactory.OpenReader(archivePath);
            using var zip = ZipFile.Open(tmp, ZipArchiveMode.Create);

            int count = 0;
            while (reader.MoveToNextEntry())
            {
                var entry = reader.Entry;
                if (entry.IsDirectory || string.IsNullOrEmpty(entry.Key)) continue;
                var name = entry.Key.Replace('\\', '/').TrimStart('/');
                if (name.Length == 0) continue;

                var ze = zip.CreateEntry(name, CompressionLevel.Fastest);
                using var dst = ze.Open();
                reader.WriteEntryTo(dst);
                count++;
            }

            if (count == 0) throw new InvalidOperationException(L.T("Arşivin içinde dosya bulunamadı."));
            return tmp;
        }
        catch (Exception ex)
        {
            try { File.Delete(tmp); } catch (IOException) { }
            if (ex is InvalidOperationException) throw;
            throw new InvalidOperationException(
                L.F("Arşiv açılamadı ({0}): {1}. Şifreli veya bozuk olabilir.", Path.GetFileName(archivePath), ex.Message), ex);
        }
    }
}
