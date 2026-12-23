namespace OplManager.Core;

public sealed record ImportResult(List<Game> Added, List<string> Errors);

public static class Library
{
    public static Game CreateGame(string path)
    {
        var info = Iso9660.Read(path);
        if (info.Truncated)
            throw new InvalidDataException("A imagem está incompleta (menor que o tamanho declarado no disco).");
        return new Game
        {
            Path = System.IO.Path.GetFullPath(path),
            Title = OplNames.TitleFromFile(path),
            GameId = info.GameId ?? "",
            Media = info.Media,
            Size = info.Size
        };
    }

    public static ImportResult Import(IEnumerable<string> paths, IReadOnlyCollection<string> known)
    {
        var seen = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
        var result = new ImportResult(new List<Game>(), new List<string>());
        foreach (var path in paths)
        {
            try
            {
                if (seen.Add(System.IO.Path.GetFullPath(path)))
                    result.Added.Add(CreateGame(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                result.Errors.Add($"{System.IO.Path.GetFileName(path)}: {ex.Message}");
            }
        }
        return result;
    }

    public static IEnumerable<string> FindIsos(IEnumerable<string> folders)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        return folders.Where(System.IO.Directory.Exists)
            .SelectMany(f => System.IO.Directory.EnumerateFiles(f, "*.iso", options));
    }
}
