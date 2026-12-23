using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace OplManager.Ui.Views;

public partial class UsbView : UserControl, IPage
{
    private readonly AppState _state;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _restoring;
    private string _drives = "";

    public UsbView(AppState state)
    {
        InitializeComponent();
        _state = state;
        // Detecta conexão e remoção enquanto a tela está visível.
        _timer.Tick += (_, _) => { if (DriveSignature() != _drives) Refresh(); };
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    private static string DriveSignature() => string.Join("|", Environment.GetLogicalDrives());

    public void Refresh()
    {
        _drives = DriveSignature();
        var root = (DeviceList.SelectedItem as DeviceInfo)?.Root;
        var devices = Devices.List();
        DeviceList.ItemsSource = devices;
        DeviceList.SelectedItem = devices.FirstOrDefault(d => d.Root == root);
        NoDevices.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowGames();
    }

    private void ShowGames()
    {
        var device = DeviceList.SelectedItem as DeviceInfo;
        PrepareButton.IsEnabled = OpenButton.IsEnabled = device != null;
        RestoreButton.IsEnabled = false;
        Installed.ItemsSource = null;
        GamesTitle.Text = "Selecione um dispositivo";
        if (device == null) return;
        try
        {
            var games = Devices.Games(device.Root);
            Installed.ItemsSource = games;
            GamesTitle.Text = $"Jogos no dispositivo ({games.Count})";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            GamesTitle.Text = "Não foi possível ler os jogos";
            Status.Text = ex.Message;
        }
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => Refresh();

    private void OnSelect(object sender, SelectionChangedEventArgs e) => ShowGames();

    private void OnGameSelect(object sender, SelectionChangedEventArgs e) =>
        RestoreButton.IsEnabled = !_restoring && (Installed.SelectedItem as InstalledGame)?.Ul != null;

    private void OnPrepare(object sender, RoutedEventArgs e)
    {
        if (DeviceList.SelectedItem is not DeviceInfo device) return;
        if (!Dialogs.Confirm($"Criar as pastas do OPL em {device.Root}?\n" +
                             $"({string.Join(", ", Devices.OplFolders)})\n\nNada será apagado nem formatado.\n\n{device.Advice}"))
            return;
        try
        {
            Devices.Prepare(device.Root);
            _state.Log($"Dispositivo preparado: {device.Root}");
            Status.Text = "Pastas criadas.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.Error(ex.Message);
        }
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (DeviceList.SelectedItem is DeviceInfo device)
            Process.Start(new ProcessStartInfo(device.Root) { UseShellExecute = true });
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        if (DeviceList.SelectedItem is not DeviceInfo device) return;
        if ((Installed.SelectedItem as InstalledGame)?.Ul is not { } entry) return;
        var dialog = new SaveFileDialog
        {
            Filter = "Imagem ISO|*.iso",
            FileName = $"{entry.GameId}.{OplNames.Sanitize(entry.Name)}.iso",
            OverwritePrompt = false
        };
        if (dialog.ShowDialog() != true) return;

        _restoring = true;
        RestoreButton.IsEnabled = false;
        var progress = new Progress<ConvertProgress>(p =>
        {
            if (_restoring) Status.Text = $"{p.Stage}: {p.Percent:0}%";
        });
        var destination = dialog.FileName;
        try
        {
            await Task.Run(() => Installer.ExtractUlAsync(device.Root, entry, destination, progress, CancellationToken.None));
            _restoring = false;
            Status.Text = "ISO restaurada em " + destination;
            _state.Log($"ISO restaurada: {entry.Name}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _restoring = false;
            Status.Text = "Falha: " + ex.Message;
        }
        finally { _restoring = false; }
    }
}
