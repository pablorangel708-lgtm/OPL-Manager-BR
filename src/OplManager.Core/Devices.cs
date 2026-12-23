namespace OplManager.Core;

public sealed record DeviceInfo(string Root, string Label, string FileSystem, long Total, long Free, bool Removable)
{
    public long Used => Total - Free;
    public double UsedPercent => Total == 0 ? 0 : Used * 100.0 / Total;
    public string Title => $"{Root} {(Label.Length == 0 ? "(sem nome)" : Label)}";

    public string Details =>
        $"{(Removable ? "Removível" : "Disco fixo/externo")} • {FileSystem} • {Format.Size(Free)} livres de {Format.Size(Total)}";

    public string Advice => FileSystem.ToUpperInvariant() switch
    {
        "FAT32" => "Compatível com o OPL. Jogos acima de 4 GB são divididos no formato USBExtreme.",
        "EXFAT" => "Só funciona em versões recentes do OPL. Confira a sua versão antes de usar.",
        "NTFS" => "O OPL não lê NTFS pelo USB. O programa não formata o disco.",
        _ => "Sistema de arquivos sem compatibilidade conhecida com o OPL."
    };

    public override string ToString() => $"{Title} — {FileSystem}, {Format.Size(Free)} livres";
}

/// <summary>Um jogo encontrado no dispositivo.</summary>
public sealed record InstalledGame(string Name, string Where, long Size, string Status, UlEntry? Ul)
{
    public string Details => $"{Where} • {Format.Size(Size)} • {Status}";
}

public static class Devices
{
    public static readonly string[] OplFolders = { "DVD", "CD", "ART", "CFG", "CHT", "VMC", "THM", "APPS" };

    /// <summary>Lista unidades removíveis e fixas. A unidade do Windows fica de fora.</summary>
    public static List<DeviceInfo> List()
    {
        var system = System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "";
        var result = new List<DeviceInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType is not (DriveType.Removable or DriveType.Fixed) || !drive.IsReady) continue;
                if (drive.Name.Equals(system, StringComparison.OrdinalIgnoreCase)) continue;
                result.Add(new DeviceInfo(drive.Name, drive.VolumeLabel, drive.DriveFormat,
                    drive.TotalSize, drive.AvailableFreeSpace, drive.DriveType == DriveType.Removable));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return result;
    }

    /// <summary>Cria as pastas do OPL. Não apaga nem formata nada.</summary>
    public static void Prepare(string root)
    {
        foreach (var folder in OplFolders)
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, folder));
    }

    public static List<InstalledGame> Games(string root)
    {
        var games = new List<InstalledGame>();
        foreach (var folder in new[] { "DVD", "CD" })
        {
            var path = System.IO.Path.Combine(root, folder);
            if (!System.IO.Directory.Exists(path)) continue;
            foreach (var file in System.IO.Directory.GetFiles(path, "*.iso"))
                games.Add(new InstalledGame(System.IO.Path.GetFileNameWithoutExtension(file), folder,
                    new FileInfo(file).Length, "ISO", null));
        }
        foreach (var entry in UlCfg.Read(root))
        {
            var parts = UlCfg.PartPaths(root, entry);
            int missing = parts.Count(p => !File.Exists(p));
            long size = parts.Where(File.Exists).Sum(p => new FileInfo(p).Length);
            var status = missing == 0 ? $"{entry.Parts} parte(s) presentes" : $"INCOMPLETO: faltam {missing} parte(s)";
            games.Add(new InstalledGame($"{entry.GameId} • {entry.Name}", "USBExtreme", size, status, entry));
        }
        return games;
    }
}
