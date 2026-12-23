using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace OplManager.Ui.Views;

public partial class SettingsView : UserControl, IPage
{
    private readonly AppState _state;
    private bool _loading;

    public SettingsView(AppState state)
    {
        InitializeComponent();
        _state = state;
        _loading = true;
        Accent.ItemsSource = Appearance.Names;
        _loading = false;
        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
        VersionText.Text = "OPL Manager BR " + version;
    }

    public void Refresh()
    {
        _loading = true;
        Folders.ItemsSource = _state.Data.Settings.GameFolders.ToList();
        Accent.SelectedItem = _state.Data.Settings.Accent;
        Verify.IsChecked = _state.Data.Settings.VerifyAfterConvert;
        _loading = false;
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Pasta com arquivos ISO" };
        if (dialog.ShowDialog() != true) return;
        if (!_state.Data.Settings.GameFolders.Contains(dialog.FolderName, StringComparer.OrdinalIgnoreCase))
            _state.Data.Settings.GameFolders.Add(dialog.FolderName);
        _state.Save();
        Refresh();
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Folders.SelectedItem is not string folder) return;
        _state.Data.Settings.GameFolders.Remove(folder);
        _state.Save();
        Refresh();
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || _state == null) return;
        _state.Data.Settings.Accent = Accent.SelectedItem as string ?? Appearance.Names[0];
        _state.Data.Settings.VerifyAfterConvert = Verify.IsChecked == true;
        Appearance.Apply(_state.Data.Settings.Accent);
        _state.Save();
    }

    private void OnOpenData(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(_state.DataDir) { UseShellExecute = true });
}
