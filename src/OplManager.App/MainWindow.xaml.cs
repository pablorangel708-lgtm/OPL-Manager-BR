using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using OplManager.Ui.Views;

namespace OplManager.Ui;

public interface IPage
{
    void Refresh();
}

public partial class MainWindow : Window
{
    private readonly ConvertView _convert;
    private readonly Dictionary<RadioButton, UserControl> _pages;

    public MainWindow(AppState state)
    {
        InitializeComponent();
        Appearance.Apply(state.Data.Settings.Accent);
        _convert = new ConvertView(state);
        _pages = new Dictionary<RadioButton, UserControl>
        {
            [NavDashboard] = new DashboardView(state),
            [NavLibrary] = new LibraryView(state, OpenConvert),
            [NavConvert] = _convert,
            [NavUsb] = new UsbView(state),
            [NavCovers] = new CoversView(state),
            [NavSettings] = new SettingsView(state)
        };
        NavDashboard.IsChecked = true;
    }

    private void OpenConvert(Game game)
    {
        NavConvert.IsChecked = true;
        _convert.Select(game);
    }

    private void OnNavigate(object sender, RoutedEventArgs e)
    {
        if (_pages == null || sender is not RadioButton button) return;
        var page = _pages[button];
        ((IPage)page).Refresh();
        Host.Content = page;
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
    }

    /// <summary>Abre todas as telas (usado no teste automático).</summary>
    public void VisitAllPages()
    {
        foreach (var button in _pages.Keys.ToList())
        {
            button.IsChecked = true;
            UpdateLayout();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_convert.IsBusy)
        {
            e.Cancel = true;
            if (Dialogs.Confirm("Há uma operação em andamento. Cancelar e fechar?"))
                CancelThenClose();
        }
        base.OnClosing(e);
    }

    /// <summary>Espera a limpeza dos arquivos incompletos antes de fechar.</summary>
    private async void CancelThenClose()
    {
        _convert.Cancel();
        await _convert.Current;
        _ = Dispatcher.BeginInvoke(new Action(Close));
    }
}
