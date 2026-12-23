using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace OplManager.Ui.Views;

public partial class CoversView : UserControl, IPage
{
    private readonly AppState _state;

    public CoversView(AppState state)
    {
        InitializeComponent();
        _state = state;
    }

    public void Refresh()
    {
        DeviceBox.ItemsSource = Devices.List();
        Status.Text = $"{_state.Data.Games.Count(g => File.Exists(g.CoverPath))} de {_state.Data.Games.Count} jogos com capa.";
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Pasta com as capas" };
        if (dialog.ShowDialog() != true) return;
        int imported = 0, failed = 0;
        try
        {
            var images = Directory.GetFiles(dialog.FolderName)
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp")
                .ToList();
            foreach (var game in _state.Data.Games.Where(g => OplNames.IsValidId(g.GameId)))
            {
                var matches = images
                    .Where(f => Path.GetFileName(f).Contains(game.GameId, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                // Prefere o arquivo _COV quando há também fundo, ícone etc.
                var image = matches.FirstOrDefault(f => f.Contains("_COV", StringComparison.OrdinalIgnoreCase))
                            ?? (matches.Count == 1 ? matches[0] : null);
                if (image == null) continue;
                try { Covers.Import(_state, game, image); imported++; }
                catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException) { failed++; }
            }
            _state.Log($"{imported} capa(s) importada(s)");
            Refresh();
            Status.Text = $"{imported} capa(s) importada(s), {failed} com erro.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.Error(ex.Message);
        }
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (DeviceBox.SelectedItem is not DeviceInfo device)
        {
            Dialogs.Info("Escolha um dispositivo.");
            return;
        }
        bool overwrite = Overwrite.IsChecked == true;
        if (!Dialogs.Confirm($"Gravar capas em {device.Root}ART?" +
                             (overwrite ? "\nCapas existentes serão substituídas." : "")))
            return;
        int sent = 0, skipped = 0, failed = 0;
        foreach (var game in _state.Data.Games.Where(g => File.Exists(g.CoverPath) && OplNames.IsValidId(g.GameId)))
        {
            try
            {
                if (!overwrite && File.Exists(Covers.DevicePath(game, device.Root))) { skipped++; continue; }
                Covers.Export(game, device.Root, overwrite);
                sent++;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException) { failed++; }
        }
        _state.Log($"{sent} capa(s) enviada(s) para {device.Root}");
        Status.Text = $"{sent} enviada(s), {skipped} já existiam, {failed} com erro.";
    }
}
