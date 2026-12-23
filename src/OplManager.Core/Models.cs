namespace OplManager.Core;

public enum DiscMedia { CD, DVD }

/// <summary>Um jogo da biblioteca. O arquivo original nunca é alterado pelo programa.</summary>
public sealed class Game
{
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public string GameId { get; set; } = "";
    public DiscMedia Media { get; set; } = DiscMedia.DVD;
    public long Size { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.Now;
    public string Category { get; set; } = "Sem categoria";
    public string? CoverPath { get; set; }

    public override string ToString() => Title;
}

public sealed class Settings
{
    public List<string> GameFolders { get; set; } = new();
    public string Accent { get; set; } = "Azul e roxo";
    public bool VerifyAfterConvert { get; set; } = true;
}

public sealed class Activity
{
    public DateTime When { get; set; }
    public string Text { get; set; } = "";
}

public sealed class AppData
{
    public Settings Settings { get; set; } = new();
    public List<Game> Games { get; set; } = new();
    public List<Activity> Activities { get; set; } = new();
}

public static class Format
{
    public static string Size(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:0.##} {units[unit]}";
    }
}
