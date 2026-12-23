using System.Windows;
using System.Windows.Threading;

namespace OplManager.Ui;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool smoke = e.Args.Contains("--smoke-test");
        var dataDir = smoke
            ? Path.Combine(Path.GetTempPath(), "opl-smoke-" + Guid.NewGuid().ToString("N"))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OPLManagerBR");

        if (!smoke) DispatcherUnhandledException += OnError;

        try
        {
            var state = new AppState(dataDir);
            var window = new MainWindow(state);
            MainWindow = window;
            window.Show();

            if (smoke)
            {
                // Usado pelo GitHub Actions: abre todas as telas e encerra.
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
                {
                    try { window.VisitAllPages(); Shutdown(0); }
                    catch (Exception ex) { Fail(ex); }
                });
            }
            else if (state.Warning != null)
            {
                MessageBox.Show(window, state.Warning, "OPL Manager BR", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            if (smoke) Fail(ex);
            else
            {
                MessageBox.Show("Não foi possível iniciar:\n" + ex.Message, "OPL Manager BR",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
        }
    }

    private void Fail(Exception ex)
    {
        File.WriteAllText("smoke-erro.txt", ex.ToString());
        Shutdown(1);
    }

    private void OnError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        MessageBox.Show("Ocorreu um erro:\n" + e.Exception.Message, "OPL Manager BR",
            MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
