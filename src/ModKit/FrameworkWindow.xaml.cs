using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using ModKit.Core;

namespace ModKit;

public class NeedRow : INotifyPropertyChanged
{
    public FrameworkNeed Need { get; }
    public NeedRow(FrameworkNeed n) { Need = n; _selected = n.Selected; _status = n.Installed ? L.T("✔ Zaten kurulu") : ""; _brush = Ok; }

    static readonly Brush Ok = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
    static readonly Brush Err = new SolidColorBrush(Color.FromRgb(0xE5, 0x53, 0x4B));
    static readonly Brush Info = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x24));

    bool _selected; string _status; Brush _brush;
    public bool Selected { get => _selected; set { _selected = value; Need.Selected = value; P(nameof(Selected)); } }
    public bool CanSelect => !Need.Installed;
    public string Title => Need.Def.Name;
    public string Description => Need.Def.Description;
    public string Extra => string.Join("  •  ", new[] { Need.Note, Need.Def.Notes }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public string Badge => Need.Optional ? L.T("isteğe bağlı") : (Need.Def.Verified ? "" : L.T("doğrulanmadı"));
    public string Status { get => _status; set { _status = value; P(nameof(Status)); } }
    public Brush StatusBrush { get => _brush; set { _brush = value; P(nameof(StatusBrush)); } }
    public void SetOk(string m) { StatusBrush = Ok; Status = "✔ " + m; }
    public void SetErr(string m) { StatusBrush = Err; Status = "✖ " + m; }
    public void SetBusy(string m) { StatusBrush = Info; Status = m; }

    public event PropertyChangedEventHandler? PropertyChanged;
    void P(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public partial class FrameworkWindow : Window
{
    readonly FrameworkManager _mgr;
    readonly string _root;
    readonly string? _exe;
    readonly List<NeedRow> _rows;
    readonly CancellationTokenSource _cts = new();
    bool _busy;

    public bool NeverAskAgain => ChkNever.IsChecked == true;
    public bool AnyInstalled { get; private set; }

    public FrameworkWindow(FrameworkManager mgr, string gameName, string root, string? exe, List<FrameworkNeed> needs)
    {
        InitializeComponent();
        _mgr = mgr; _root = root; _exe = exe;
        _rows = needs.Select(n => new NeedRow(n)).ToList();
        NeedList.ItemsSource = _rows;

        int req = needs.Count(n => !n.Optional && !n.Installed);
        TxtTitle.Text = req > 0
            ? (req > 1 ? L.F("{0} için gerekli kütüphaneler indirilecek", gameName) : L.F("{0} için gerekli kütüphane indirilecek", gameName))
            : L.F("{0} için isteğe bağlı kütüphaneler", gameName);
        TxtSub.Text = L.T("Bu oyunu modlamak için aşağıdakiler gerekir. Tamam'a basınca kütüphanemizden indirilip oyun klasörüne kurulur; istediğin zaman geri alabilirsin.");
        if (!needs.Any(n => n.Selected)) BtnOk.Content = L.T("Kapat");
    }

    async void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var todo = _rows.Where(r => r.Selected && !r.Need.Installed).ToList();
        if (todo.Count == 0) { DialogResult = AnyInstalled; return; }

        _busy = true; BtnOk.IsEnabled = false; BtnLater.IsEnabled = false; Bar.Visibility = Visibility.Visible;
        int failed = 0;
        foreach (var row in todo)
        {
            row.SetBusy(L.T("İndiriliyor..."));
            Bar.Value = 0;
            var prog = new Progress<double>(v => Bar.Value = v);
            var (ok, msg) = await _mgr.InstallAsync(row.Need.Def, _root, _exe, prog, m => Dispatcher.Invoke(() => TxtLog.Text = m), _cts.Token);
            if (ok) { row.Need.Installed = true; row.SetOk(msg); AnyInstalled = true; }
            else
            {
                failed++; row.SetErr(msg);
                var url = FrameworkManager.ManualUrl(row.Need.Def);
                if (url != null && MessageBox.Show(this, L.F("{0} otomatik indirilemedi.\n\nKaynak sayfasını açmak ister misin?", row.Title), "ModKit", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
        }
        _busy = false; BtnOk.IsEnabled = true; BtnLater.IsEnabled = true; Bar.Visibility = Visibility.Collapsed;
        TxtLog.Text = failed == 0 ? L.T("Hepsi hazır. Artık modlayabilirsin.") : L.F("{0} kütüphane kurulamadı. Detay yukarıda.", failed);
        BtnOk.Content = failed == 0 ? L.T("Bitti") : L.T("Tekrar Dene");
        if (failed == 0) { BtnOk.Click -= Ok_Click; BtnOk.Click += (_, _) => DialogResult = true; }
    }

    void Later_Click(object sender, RoutedEventArgs e) => DialogResult = AnyInstalled;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_busy) { e.Cancel = true; return; }
        _cts.Cancel();
        base.OnClosing(e);
    }
}
