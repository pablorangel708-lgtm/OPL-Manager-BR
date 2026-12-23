using System.Text.Json;

namespace OplManager.Core;

/// <summary>Grava os dados do programa em JSON, sem deixar o arquivo pela metade.</summary>
public sealed class JsonStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _file;

    public string Directory { get; }

    /// <summary>Preenchido quando o arquivo anterior estava danificado.</summary>
    public string? Warning { get; private set; }

    public JsonStore(string directory)
    {
        Directory = directory;
        _file = System.IO.Path.Combine(directory, "dados.json");
    }

    public AppData Load()
    {
        System.IO.Directory.CreateDirectory(Directory);
        if (!File.Exists(_file)) return new AppData();
        try
        {
            return JsonSerializer.Deserialize<AppData>(File.ReadAllText(_file)) ?? new AppData();
        }
        catch (JsonException)
        {
            var backup = _file + $".danificado-{DateTime.Now:yyyyMMddHHmmss}";
            File.Move(_file, backup);
            Warning = $"O arquivo de dados estava danificado. Uma cópia foi guardada em:\n{backup}";
            return new AppData();
        }
    }

    public void Save(AppData data)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var temp = _file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
        File.Move(temp, _file, overwrite: true);
    }
}
