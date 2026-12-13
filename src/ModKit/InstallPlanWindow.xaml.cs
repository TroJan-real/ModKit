using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using ModKit.Core;

namespace ModKit;

public partial class InstallPlanWindow : Window
{
    public string ModName => TxtModName.Text.Trim();
    public bool ForceInstall => ChkForce.IsChecked == true;
    public bool DeployAfter => ChkAutoDeploy.IsChecked == true;

    private readonly InstallPlan _plan;

    public InstallPlanWindow(string zipPath, InstallPlan plan, bool defaultDeploy)
    {
        InitializeComponent();
        _plan = plan;

        TxtZipName.Text = zipPath;
        TxtModName.Text = Path.GetFileNameWithoutExtension(zipPath);
        ChkAutoDeploy.IsChecked = defaultDeploy;

        var pct = (int)Math.Round(plan.Confidence * 100);
        TxtSummary.Text = L.F("{0} kurulabilir dosya", plan.Files.Count) +
                          (plan.Skipped.Count > 0 ? L.F("  •  {0} atlanan (readme/çöp)", plan.Skipped.Count) : "");
        TxtConfidence.Text = L.F("Güven: %{0}", pct);
        ConfidenceBar.Value = pct;

        var notes = new List<string>(plan.Notes);
        NotesList.ItemsSource = notes;
        FilesList.ItemsSource = plan.Files;

        if (plan.NeedsChoice)
        {
            WarningBanner.Visibility = Visibility.Visible;
        }

        if (plan.Files.Count == 0)
        {
            BtnInstall.IsEnabled = false;
        }
    }

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ModName))
        {
            MessageBox.Show(this, L.T("Lütfen geçerli bir mod adı girin."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_plan.NeedsChoice && !ForceInstall)
        {
            MessageBox.Show(this, L.T("Otomatik karar verilemedi. Yine de kurmak için '--force' onay kutusunu işaretleyin."), "ModKit", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
