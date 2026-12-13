using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using ModKit.Core;

namespace ModKit;

public partial class ProfileEditorWindow : Window
{
    private readonly string _profilesDir;
    private readonly GameProfile? _existing;

    public ProfileEditorWindow(string profilesDir, GameProfile? existing = null)
    {
        InitializeComponent();
        _profilesDir = profilesDir;
        _existing = existing;

        if (existing != null)
        {
            TxtName.Text = existing.Name;
            TxtExe.Text = string.Join(", ", existing.Exe);
            TxtFiles.Text = string.Join(", ", existing.Files);
            TxtModFolder.Text = existing.ModFolder;
            TxtRootOffset.Text = string.IsNullOrWhiteSpace(existing.RootOffset) ? "." : existing.RootOffset;
            TxtSteamId.Text = existing.SteamAppId ?? "";
            TxtNote.Text = existing.Note ?? "";
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, L.T("Oyun adı boş olamaz."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var exe = TxtExe.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (exe.Length == 0)
        {
            MessageBox.Show(this, L.T("En az bir exe adı girin."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var files = TxtFiles.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var profile = new GameProfile
        {
            Name = name,
            Exe = exe,
            Files = files,
            ModFolder = TxtModFolder.Text.Trim(),
            RootOffset = string.IsNullOrWhiteSpace(TxtRootOffset.Text) ? "." : TxtRootOffset.Text.Trim(),
            SteamAppId = string.IsNullOrWhiteSpace(TxtSteamId.Text) ? null : TxtSteamId.Text.Trim(),
            Note = string.IsNullOrWhiteSpace(TxtNote.Text) ? null : TxtNote.Text.Trim(),
            Rules = _existing?.Rules ?? [],
            Modding = _existing?.Modding
        };

        Directory.CreateDirectory(_profilesDir);
        var filePath = (_existing != null && !_existing.IsCatalog) ? _existing.SourceFile : null;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            var safe = string.Concat(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
            if (string.IsNullOrWhiteSpace(safe)) safe = "custom-game";
            filePath = Path.Combine(_profilesDir, $"{safe}.json");
        }

        var json = JsonSerializer.Serialize(profile, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        File.WriteAllText(filePath, json);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
