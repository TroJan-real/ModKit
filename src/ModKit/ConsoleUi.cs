namespace ModKit;

/// <summary>Komut satırı ve menü ortak çıktı yardımcıları.</summary>
public static class ConsoleUi
{
    public static void PrintPlan(InstallPlan p, bool showFiles)
    {
        Console.WriteLine($"Plan   : {p.Files.Count} dosya, güven %{(int)Math.Round(p.Confidence * 100)}");
        foreach (var n in p.Notes) Console.WriteLine($"  - {n}");
        if (p.Skipped.Count > 0) Console.WriteLine($"  - Atlanan: {p.Skipped.Count} dosya (readme/çöp)");
        if (!showFiles) return;
        foreach (var f in p.Files.Take(15)) Console.WriteLine($"  {f.Entry}  ->  {f.Dest}");
        if (p.Files.Count > 15) Console.WriteLine($"  ... +{p.Files.Count - 15} dosya daha");
    }

    public static void PrintDeploy(DeployResult d)
    {
        Console.WriteLine($"Dağıtım: {d.Linked} hardlink, {d.Copied} kopya, {d.Removed} kaldırıldı");
        if (d.Conflicts.Count > 0)
            Console.WriteLine($"  - {d.Conflicts.Count} dosyada çakışma var, sıradaki son mod kazandı");
        foreach (var w in d.Warnings) Console.WriteLine($"[uyarı] {w}");
    }
}
