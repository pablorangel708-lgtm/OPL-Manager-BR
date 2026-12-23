using System.Text;

namespace OplManager.Core;

/// <summary>Um registro de 64 bytes do ul.cfg (formato USBExtreme).</summary>
public sealed record UlEntry(string Name, string GameId, int Parts, DiscMedia Media, byte[] Raw)
{
    public override string ToString() => $"{Name} ({GameId})";
}

public static class UlCfg
{
    private const int RecordSize = 64;

    public static List<UlEntry> Read(string root)
    {
        var file = System.IO.Path.Combine(root, "ul.cfg");
        var list = new List<UlEntry>();
        if (!File.Exists(file)) return list;
        var bytes = File.ReadAllBytes(file);
        if (bytes.Length % RecordSize != 0)
            throw new InvalidDataException("O ul.cfg deste dispositivo está danificado. Nada foi alterado.");
        for (int offset = 0; offset < bytes.Length; offset += RecordSize)
            list.Add(Parse(bytes.AsSpan(offset, RecordSize).ToArray()));
        return list;
    }

    public static UlEntry Parse(byte[] raw)
    {
        var image = Text(raw, 32, 15);
        return new UlEntry(
            Text(raw, 0, 32),
            image.StartsWith("ul.") ? image[3..] : image,
            raw[47],
            raw[48] == 0x12 ? DiscMedia.CD : DiscMedia.DVD,
            raw);
    }

    public static UlEntry Create(string name, string gameId, int parts, DiscMedia media)
    {
        var raw = new byte[RecordSize];
        Encoding.ASCII.GetBytes(name, 0, Math.Min(name.Length, 32), raw, 0);
        var image = "ul." + gameId;
        Encoding.ASCII.GetBytes(image, 0, Math.Min(image.Length, 15), raw, 32);
        raw[47] = (byte)parts;
        raw[48] = media == DiscMedia.CD ? (byte)0x12 : (byte)0x14;
        raw[53] = 0x08;
        return Parse(raw);
    }

    /// <summary>Regrava o ul.cfg e mantém a versão anterior em ul.cfg.bak.</summary>
    public static void Write(string root, IEnumerable<UlEntry> entries)
    {
        var file = System.IO.Path.Combine(root, "ul.cfg");
        var temp = file + ".tmp";
        File.WriteAllBytes(temp, entries.SelectMany(e => e.Raw).ToArray());
        if (File.Exists(file)) File.Copy(file, file + ".bak", overwrite: true);
        File.Move(temp, file, overwrite: true);
    }

    public static string PartName(string name, string gameId, int part) =>
        $"ul.{OplNames.Crc32(name):X8}.{gameId}.{part:00}";

    public static List<string> PartPaths(string root, UlEntry entry) =>
        Enumerable.Range(0, entry.Parts)
            .Select(i => System.IO.Path.Combine(root, PartName(entry.Name, entry.GameId, i)))
            .ToList();

    private static string Text(byte[] raw, int offset, int length)
    {
        int end = Array.IndexOf(raw, (byte)0, offset, length);
        return Encoding.ASCII.GetString(raw, offset, end < 0 ? length : end - offset);
    }
}
