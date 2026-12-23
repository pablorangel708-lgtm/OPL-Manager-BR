using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OplManager.Core;

/// <summary>Regras de nomes usadas pelo Open PS2 Loader.</summary>
public static class OplNames
{
    public const int MaxTitle = 32;

    private static readonly (uint[] Table, uint Seed) Crc = BuildCrc();

    /// <summary>CRC do USBExtreme/OPL. Difere do CRC32 comum; o byte zero final entra na conta.</summary>
    public static uint Crc32(string name)
    {
        uint crc = Crc.Seed;
        foreach (byte value in Encoding.ASCII.GetBytes(name + "\0"))
            crc = Crc.Table[value ^ (crc >> 24)] ^ (crc << 8);
        return crc;
    }

    private static (uint[], uint) BuildCrc()
    {
        var table = new uint[256];
        uint crc = 0;
        for (int index = 0; index < 256; index++)
        {
            crc = (uint)index << 24;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 0x80000000) != 0 ? crc << 1 : (crc << 1) ^ 0x04C11DB7;
            table[255 - index] = crc;
        }
        return (table, crc);
    }

    public static bool IsValidId(string id) => Regex.IsMatch(id, @"^[A-Z]{4}_\d{3}\.\d{2}$");

    /// <summary>Remove acentos e caracteres proibidos e limita a 32 caracteres.</summary>
    public static string Sanitize(string title)
    {
        var builder = new StringBuilder();
        foreach (char c in title.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c >= 32 && c < 127 && "\\/:*?\"<>|".IndexOf(c) < 0) builder.Append(c);
        }
        var result = builder.ToString().Trim();
        if (result.Length > MaxTitle) result = result[..MaxTitle].Trim();
        return result.Length == 0 ? "JOGO" : result;
    }

    public static string TitleFromFile(string path)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        return Regex.Replace(name, @"^[A-Z]{4}_\d{3}\.\d{2}\.", "", RegexOptions.IgnoreCase);
    }

    public static string Region(string id)
    {
        var prefix = id.Length >= 4 ? id[..4] : "";
        return prefix switch
        {
            "SLUS" or "SCUS" => "América do Norte (NTSC-U)",
            "SLES" or "SCES" => "Europa (PAL)",
            "SLPM" or "SLPS" or "SCPS" => "Japão (NTSC-J)",
            "SLKA" or "SCKA" or "SCAJ" or "SLAJ" => "Ásia",
            _ => "Desconhecida"
        };
    }
}
