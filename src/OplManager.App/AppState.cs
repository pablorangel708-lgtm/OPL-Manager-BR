using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OplManager.Ui;

/// <summary>Dados compartilhados entre as telas.</summary>
public sealed class AppState
{
    private readonly JsonStore _store;

    public AppData Data { get; }
    public string DataDir => _store.Directory;
    public string CoversDir => Path.Combine(DataDir, "capas");
    public string? Warning => _store.Warning;

    public AppState(string directory)
    {
        _store = new JsonStore(directory);
        Data = _store.Load();
    }

    public void Save() => _store.Save(Data);

    public void Log(string text)
    {
        Data.Activities.Insert(0, new Activity { When = DateTime.Now, Text = text });
        if (Data.Activities.Count > 100) Data.Activities.RemoveRange(100, Data.Activities.Count - 100);
        Save();
    }
}

public static class Dialogs
{
    public static bool Confirm(string message) =>
        MessageBox.Show(Application.Current.MainWindow, message, "Confirmar",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static void Info(string message) =>
        MessageBox.Show(Application.Current.MainWindow, message, "OPL Manager BR",
            MessageBoxButton.OK, MessageBoxImage.Information);

    public static void Error(string message) =>
        MessageBox.Show(Application.Current.MainWindow, message, "Erro",
            MessageBoxButton.OK, MessageBoxImage.Error);
}

public static class Covers
{
    public const string Filter = "Imagens|*.jpg;*.jpeg;*.png;*.bmp";

    /// <summary>Carrega a imagem na memória, sem manter o arquivo bloqueado.</summary>
    public static BitmapImage Load(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        image.UriSource = new Uri(Path.GetFullPath(path));
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>Copia a capa para a pasta do programa e associa ao jogo.</summary>
    public static void Import(AppState state, Game game, string source)
    {
        var image = Load(source);
        Directory.CreateDirectory(state.CoversDir);
        var name = OplNames.IsValidId(game.GameId) ? game.GameId : Guid.NewGuid().ToString("N");
        var target = Path.Combine(state.CoversDir, name + ".jpg");
        SaveJpeg(image, target);
        game.CoverPath = target;
    }

    /// <summary>Grava ART/ID_COV.jpg no tamanho 140x200.</summary>
    public static void Export(Game game, string root, bool overwrite)
    {
        var folder = Path.Combine(root, "ART");
        Directory.CreateDirectory(folder);
        var target = DevicePath(game, root);
        if (File.Exists(target) && !overwrite) throw new IOException("A capa já existe no dispositivo.");
        var image = Load(game.CoverPath!);
        var scaled = new TransformedBitmap(image,
            new ScaleTransform(140.0 / image.PixelWidth, 200.0 / image.PixelHeight));
        SaveJpeg(scaled, target);
    }

    public static string DevicePath(Game game, string root) =>
        Path.Combine(root, "ART", game.GameId + "_COV.jpg");

    private static void SaveJpeg(BitmapSource image, string target)
    {
        var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(target);
        encoder.Save(stream);
    }
}

public sealed class CoverConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path)) return null;
        try { return Covers.Load(path); }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException) { return null; }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
