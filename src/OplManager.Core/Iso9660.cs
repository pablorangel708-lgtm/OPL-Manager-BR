using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace OplManager.Core;

public sealed record IsoInfo(string? GameId, DiscMedia Media, long Size, bool Truncated);

/// <summary>Leitor mínimo de ISO 9660: valida a imagem e lê o ID do jogo no SYSTEM.CNF.</summary>
public static class Iso9660
{
    private const int Sector = 2048;

    public static IsoInfo Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length < 17L * Sector)
            throw new InvalidDataException("Arquivo pequeno demais para ser uma imagem de disco.");

        var descriptor = ReadAt(stream, 16L * Sector, Sector);
        if (descriptor[0] != 1 || Encoding.ASCII.GetString(descriptor, 1, 5) != "CD001")
            throw new InvalidDataException(
                "Não é uma ISO válida (2048 bytes por setor). Arquivos BIN/CUE precisam ser convertidos para ISO antes.");

        long volumeBytes = (long)U32(descriptor, 80) * Sector;
        long rootOffset = (long)U32(descriptor, 156 + 2) * Sector;
        int rootSize = (int)Math.Min(U32(descriptor, 156 + 10), 1024 * 1024);

        string? gameId = null;
        var root = ReadAt(stream, rootOffset, rootSize);
        int i = 0;
        while (i + 33 < root.Length)
        {
            int length = root[i];
            if (length == 0) { i = (i / Sector + 1) * Sector; continue; }
            int nameLength = root[i + 32];
            if (i + 33 + nameLength > root.Length) break;
            var name = Encoding.ASCII.GetString(root, i + 33, nameLength);
            if (name.Equals("SYSTEM.CNF;1", StringComparison.OrdinalIgnoreCase))
            {
                long offset = (long)U32(root, i + 2) * Sector;
                int size = (int)Math.Min(U32(root, i + 10), 4096);
                gameId = ParseGameId(Encoding.ASCII.GetString(ReadAt(stream, offset, size)));
                break;
            }
            i += length;
        }

        var media = stream.Length > 750_000_000 || HasUdf(stream) ? DiscMedia.DVD : DiscMedia.CD;
        return new IsoInfo(gameId, media, stream.Length, volumeBytes > stream.Length);
    }

    public static string? ParseGameId(string systemCnf)
    {
        var match = Regex.Match(systemCnf, @"BOOT2\s*=.*?([A-Z]{4}_\d{3}\.\d{2})", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }

    private static bool HasUdf(FileStream stream)
    {
        for (int sector = 16; sector < 32 && (sector + 1L) * Sector <= stream.Length; sector++)
        {
            var id = Encoding.ASCII.GetString(ReadAt(stream, sector * (long)Sector + 1, 5));
            if (id is "NSR02" or "NSR03") return true;
        }
        return false;
    }

    private static byte[] ReadAt(FileStream stream, long offset, int count)
    {
        if (offset < 0 || offset + count > stream.Length)
            throw new InvalidDataException("A imagem está incompleta ou danificada.");
        stream.Position = offset;
        var buffer = new byte[count];
        stream.ReadExactly(buffer);
        return buffer;
    }

    private static uint U32(byte[] buffer, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(offset, 4));
}
