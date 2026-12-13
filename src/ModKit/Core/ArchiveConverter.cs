using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace ModKit.Core;

/// <summary>.7z / .rar / .tar / .gz arsivlerini gecici bir .zip'e cevirir; kurulum akisi zip uzerinden devam eder.</summary>
public static class ArchiveConverter
{
    static readonly string[] Extensions = [".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".xz"];

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static string ConvertToZip(string archivePath)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"modkit_{Guid.NewGuid():N}.zip");
        try
        {
            using var archive = ArchiveFactory.Open(archivePath);
            using var zip = ZipFile.Open(tmp, ZipArchiveMode.Create);
            using var reader = archive.ExtractAllEntries(); // katı (solid) 7z/rar icin sirali okuma = hizli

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
