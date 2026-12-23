using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace OplManager.Ui.Views;

public partial class LibraryView : UserControl, IPage
{
    private const string AllCategories = "Todas as categorias";

    private readonly AppState _state;
    private readonly Action<Game> _install;
    private bool _loading;

    private Game? Selected => Games.SelectedItem as Game;

    public LibraryView(AppState state, Action<Game> install)
    {
        InitializeComponent();
        _state = state;
        _install = install;
        _loading = true;
        Sort.ItemsSource = new[] { "Nome", "Tamanho", "Mais recentes" };
        Sort.SelectedIndex = 0;
        MediaBox.ItemsSource = new[] { DiscMedia.DVD, DiscMedia.CD };
        _loading = false;
    }

    public void Refresh()
    {
        _loading = true;
        var current = Category.SelectedItem as string ?? AllCategories;
        var categories = _state.Data.Games.Select(g => g.Category).Distinct().OrderBy(c => c).ToList();
        categories.Insert(0, AllCategories);
        Category.ItemsSource = categories;
        Category.SelectedItem = categories.Contains(current) ? current : AllCategories;
        _loading = false;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var selected = Selected;
        var text = Search.Text.Trim();
        var category = Category.SelectedItem as string ?? AllCategories;
        IEnumerable<Game> games = _state.Data.Games.Where(g =>
            (category == AllCategories || g.Category == category) &&
            (g.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
             g.GameId.Contains(text, StringComparison.OrdinalIgnoreCase)));
        games = Sort.SelectedIndex switch
        {
            1 => games.OrderByDescending(g => g.Size),
            2 => games.OrderByDescending(g => g.AddedAt),
            _ => games.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)
        };
        var list = games.ToList();
        Games.ItemsSource = list;
        if (selected != null && list.Contains(selected)) Games.SelectedItem = selected;
        Empty.Text = _state.Data.Games.Count == 0
            ? "Sua biblioteca está vazia. Clique em \"Adicionar ISOs\"."
            : list.Count == 0 ? "Nenhum jogo encontrado." : "";
    }

    private void OnFilter(object sender, RoutedEventArgs e)
    {
        if (!_loading && _state != null) ApplyFilter();
    }

    private async void OnAdd(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Imagens ISO|*.iso", Multiselect = true };
        if (dialog.ShowDialog() != true) return;
        await ImportAsync(dialog.FileNames);
    }

    private async void OnScan(object sender, RoutedEventArgs e)
    {
        var folders = _state.Data.Settings.GameFolders.ToList();
        if (folders.Count == 0)
        {
            Dialogs.Info("Adicione primeiro uma pasta de jogos em Configurações.");
            return;
        }
        ScanButton.IsEnabled = false;
        try
        {
            var files = await Task.Run(() => Library.FindIsos(folders).ToList());
            await ImportAsync(files);
        }
        catch (IOException ex) { Dialogs.Error(ex.Message); }
        finally { ScanButton.IsEnabled = true; }
    }

    private async Task ImportAsync(IReadOnlyList<string> files)
    {
        var known = _state.Data.Games.Select(g => g.Path).ToList();
        var result = await Task.Run(() => Library.Import(files, known));
        var added = result.Added
            .Where(g => _state.Data.Games.All(x => !x.Path.Equals(g.Path, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        _state.Data.Games.AddRange(added);
        if (added.Count > 0) _state.Log($"{added.Count} jogo(s) adicionado(s) à biblioteca");
        Refresh();

        var message = $"{added.Count} jogo(s) adicionado(s).";
        if (result.Errors.Count > 0)
            message += $"\n\n{result.Errors.Count} arquivo(s) recusado(s):\n" + string.Join("\n", result.Errors.Take(10));
        Dialogs.Info(message);
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        var game = Selected;
        Details.Visibility = game == null ? Visibility.Collapsed : Visibility.Visible;
        if (game == null) return;
        TitleBox.Text = game.Title;
        IdBox.Text = game.GameId;
        CategoryBox.Text = game.Category;
        MediaBox.SelectedItem = game.Media;
        VerifyText.Text = "";
        Info.Text = $"Região: {OplNames.Region(game.GameId)}\nTamanho: {Format.Size(game.Size)}\n" +
                    $"Adicionado em {game.AddedAt:dd/MM/yyyy}\n{game.Path}";
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } game) return;
        var id = IdBox.Text.Trim().ToUpperInvariant();
        if (id.Length > 0 && !OplNames.IsValidId(id))
        {
            Dialogs.Error("ID inválido. Use o formato SLUS_123.45.");
            return;
        }
        var title = TitleBox.Text.Trim();
        if (title.Length == 0)
        {
            Dialogs.Error("O título não pode ficar vazio.");
            return;
        }
        game.Title = title;
        game.GameId = id;
        game.Category = CategoryBox.Text.Trim().Length == 0 ? "Sem categoria" : CategoryBox.Text.Trim();
        game.Media = (DiscMedia)MediaBox.SelectedItem;
        _state.Save();
        Refresh();
    }

    private void OnCover(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } game) return;
        var dialog = new OpenFileDialog { Filter = Covers.Filter };
        if (dialog.ShowDialog() != true) return;
        try
        {
            Covers.Import(_state, game, dialog.FileName);
            _state.Log($"Capa importada: {game.Title}");
            Refresh();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            Dialogs.Error("Não foi possível importar a imagem: " + ex.Message);
        }
    }

    private async void OnVerify(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } game) return;
        VerifyButton.IsEnabled = false;
        var progress = new Progress<ConvertProgress>(p =>
        {
            if (Selected == game) VerifyText.Text = $"{p.Stage}: {p.Percent:0}%";
        });
        try
        {
            var result = await Task.Run(async () =>
            {
                var info = Iso9660.Read(game.Path);
                var hash = await Installer.Sha256Async(game.Path, progress, CancellationToken.None);
                return (info, hash);
            });
            var status = result.info.Truncated ? "ATENÇÃO: imagem incompleta." : "Estrutura ISO válida e tamanho coerente.";
            _state.Log($"Integridade verificada: {game.Title}");
            if (Selected == game)
                VerifyText.Text = $"{status}\nSHA-256:\n{result.hash}\n\nCompare com uma fonte confiável para ter certeza do conteúdo.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            VerifyText.Text = "Falha: " + ex.Message;
        }
        finally { VerifyButton.IsEnabled = true; }
    }

    private void OnInstall(object sender, RoutedEventArgs e)
    {
        if (Selected is { } game) _install(game);
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } game) return;
        if (!Dialogs.Confirm($"Remover \"{game.Title}\" da biblioteca?\nO arquivo ISO não será apagado.")) return;
        _state.Data.Games.Remove(game);
        _state.Log($"Removido da biblioteca: {game.Title}");
        Games.SelectedItem = null;
        Refresh();
    }
}
