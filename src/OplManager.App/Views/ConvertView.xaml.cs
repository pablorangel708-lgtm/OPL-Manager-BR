using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace OplManager.Ui.Views;

public partial class ConvertView : UserControl, IPage
{
    private sealed record Target(string Root, string FileSystem, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly AppState _state;
    private readonly List<Target> _folders = new();
    private CancellationTokenSource? _cancel;
    private bool _loading;

    public bool IsBusy => _cancel != null;

    /// <summary>Operação em andamento, usada ao fechar a janela.</summary>
    public Task Current { get; private set; } = Task.CompletedTask;

    public ConvertView(AppState state)
    {
        InitializeComponent();
        _state = state;
        _loading = true;
        FormatBox.ItemsSource = new[] { "Automático", "ISO (pasta DVD/CD)", "USBExtreme (UL)" };
        FormatBox.SelectedIndex = 0;
        Verify.IsChecked = state.Data.Settings.VerifyAfterConvert;
        _loading = false;
    }

    public void Refresh()
    {
        if (IsBusy) return;
        _loading = true;
        var game = GameBox.SelectedItem as Game;
        var games = _state.Data.Games.OrderBy(g => g.Title).ToList();
        GameBox.ItemsSource = games;
        GameBox.SelectedItem = game != null && games.Contains(game) ? game : games.FirstOrDefault();

        var root = (TargetBox.SelectedItem as Target)?.Root;
        var targets = Devices.List().Select(d => new Target(d.Root, d.FileSystem, d.ToString()))
            .Concat(_folders).ToList();
        TargetBox.ItemsSource = targets;
        // Nenhum destino é escolhido automaticamente.
        TargetBox.SelectedItem = targets.FirstOrDefault(t => t.Root == root);
        _loading = false;
        UpdateSummary();
    }

    public void Select(Game game)
    {
        if (!IsBusy) GameBox.SelectedItem = game;
    }

    public void Cancel() => _cancel?.Cancel();

    private void OnFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Pasta de destino (raiz no formato OPL)" };
        if (dialog.ShowDialog() != true) return;
        var fileSystem = "desconhecido";
        try { fileSystem = new DriveInfo(Path.GetPathRoot(dialog.FolderName)!).DriveFormat; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
        var target = new Target(dialog.FolderName, fileSystem, $"Pasta: {dialog.FolderName} ({fileSystem})");
        _folders.Add(target);
        Refresh();
        TargetBox.SelectedItem = ((IEnumerable<Target>)TargetBox.ItemsSource).FirstOrDefault(t => t.Root == target.Root);
    }

    private void OnChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && _state != null) UpdateSummary();
    }

    private InstallFormat ResolveFormat(Game game, Target target) => FormatBox.SelectedIndex switch
    {
        1 => InstallFormat.Iso,
        2 => InstallFormat.Ul,
        _ => Installer.ChooseFormat(game.Size, target.FileSystem)
    };

    private void UpdateSummary()
    {
        if (GameBox.SelectedItem is not Game game) Summary.Text = "Adicione um jogo na Biblioteca.";
        else if (TargetBox.SelectedItem is not Target target) Summary.Text = "Escolha um destino.";
        else
        {
            var format = ResolveFormat(game, target);
            var problem = Problem(game, target, format);
            Summary.Text = problem ??
                $"{game.Title} • {Format.Size(game.Size)} • {game.Media} • formato {(format == InstallFormat.Ul ? "USBExtreme" : "ISO")}";
        }
    }

    private static string? Problem(Game game, Target target, InstallFormat format)
    {
        if (!OplNames.IsValidId(game.GameId)) return "Este jogo não tem um ID válido. Preencha o ID na Biblioteca.";
        if (!File.Exists(game.Path)) return "O arquivo original não foi encontrado.";
        if (format == InstallFormat.Iso && game.Size > Installer.Fat32Limit &&
            target.FileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase))
            return "FAT32 não aceita arquivos acima de 4 GB. Use USBExtreme.";
        if (target.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase) && target.Root.Length <= 3)
            return "O OPL não lê NTFS pelo USB. Use um dispositivo FAT32.";
        return null;
    }

    private void OnStart(object sender, RoutedEventArgs e)
    {
        if (IsBusy) return;
        if (GameBox.SelectedItem is not Game game || TargetBox.SelectedItem is not Target target)
        {
            Dialogs.Info("Escolha o jogo e o destino.");
            return;
        }
        var format = ResolveFormat(game, target);
        if (Problem(game, target, format) is { } problem)
        {
            Dialogs.Error(problem);
            return;
        }
        var name = OplNames.Sanitize(game.Title);
        if (!Dialogs.Confirm($"Instalar \"{name}\" em {target.Root}\nFormato: {(format == InstallFormat.Ul ? "USBExtreme" : "ISO")}?"))
            return;
        Current = RunAsync(game, target, format);
    }

    private async Task RunAsync(Game game, Target target, InstallFormat format)
    {
        var cancel = _cancel = new CancellationTokenSource();
        bool verify = Verify.IsChecked == true;
        SetBusy(true);
        var progress = new Progress<ConvertProgress>(p =>
        {
            if (_cancel != cancel) return;
            Bar.Value = p.Percent;
            Status.Text = $"{p.Stage}: {p.Percent:0}%";
        });
        string result;
        try
        {
            string source = game.Path, id = game.GameId, title = game.Title;
            var media = game.Media;
            await Task.Run(async () =>
            {
                if (format == InstallFormat.Ul)
                    await Installer.InstallUlAsync(source, target.Root, id, title, media, verify, progress, cancel.Token);
                else
                    await Installer.InstallIsoAsync(source, target.Root, id, title, media, verify, progress, cancel.Token);
            });
            Bar.Value = 100;
            result = verify ? "Concluído e verificado." : "Concluído (sem verificação).";
            _state.Log($"Jogo instalado em {target.Root}: {game.Title}");
            if (game.CoverPath != null && File.Exists(game.CoverPath))
            {
                try { Covers.Export(game, target.Root, overwrite: false); result += " Capa copiada."; }
                catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
                {
                    result += " Capa não copiada: " + ex.Message;
                }
            }
            result += " Ejete o dispositivo com segurança antes de retirar.";
        }
        catch (OperationCanceledException)
        {
            Bar.Value = 0;
            result = "Cancelado. Os arquivos incompletos foram removidos.";
        }
        catch (Exception ex)
        {
            Bar.Value = 0;
            result = "Falha: " + ex.Message;
            _state.Log($"Falha ao instalar {game.Title}");
        }
        finally
        {
            _cancel = null;
            cancel.Dispose();
            SetBusy(false);
        }
        Status.Text = result;
    }

    private void SetBusy(bool busy)
    {
        Form.IsEnabled = !busy;
        StartButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Cancel();
}
