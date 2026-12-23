using System.Security.Cryptography;

namespace OplManager.Core;

public enum InstallFormat { Automatico, Iso, Ul }

public sealed record ConvertProgress(double Percent, string Stage);

/// <summary>
/// Instala jogos no dispositivo. A origem é aberta somente para leitura.
/// Arquivos existentes nunca são sobrescritos, e uma falha remove apenas o que esta operação criou.
/// </summary>
public static class Installer
{
    public const long PartSize = 1L << 30;
    public const long Fat32Limit = uint.MaxValue;
    private const int BufferSize = 4 * 1024 * 1024;

    public static InstallFormat ChooseFormat(long size, string fileSystem) =>
        size > Fat32Limit && fileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase)
            ? InstallFormat.Ul
            : InstallFormat.Iso;

    public static string IsoDestination(string root, string gameId, string title, DiscMedia media) =>
        System.IO.Path.Combine(root, media.ToString(), $"{gameId}.{OplNames.Sanitize(title)}.iso");

    public static async Task<string> InstallIsoAsync(
        string source, string root, string gameId, string title, DiscMedia media, bool verify,
        IProgress<ConvertProgress>? progress, CancellationToken token)
    {
        RequireId(gameId);
        var target = IsoDestination(root, gameId, title, media);
        if (File.Exists(target))
            throw new IOException($"Já existe um arquivo no destino:\n{target}");
        long size = new FileInfo(source).Length;
        RequireSpace(root, size);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
        await CopyAsync(source, new[] { target }, long.MaxValue, verify, null, progress, token);
        return target;
    }

    public static async Task<UlEntry> InstallUlAsync(
        string source, string root, string gameId, string title, DiscMedia media, bool verify,
        IProgress<ConvertProgress>? progress, CancellationToken token, long partSize = PartSize)
    {
        RequireId(gameId);
        var name = OplNames.Sanitize(title);
        var entries = UlCfg.Read(root);
        if (entries.Any(e => e.GameId == gameId))
            throw new IOException($"Já existe um jogo com o ID {gameId} no ul.cfg.");

        long size = new FileInfo(source).Length;
        long parts = (size + partSize - 1) / partSize;
        if (parts is < 1 or > 99)
            throw new InvalidDataException("Tamanho de arquivo não suportado pelo formato USBExtreme.");
        RequireSpace(root, size);

        var entry = UlCfg.Create(name, gameId, (int)parts, media);
        var targets = UlCfg.PartPaths(root, entry);
        var existing = targets.FirstOrDefault(File.Exists);
        if (existing != null)
            throw new IOException($"Já existe um arquivo no destino:\n{existing}");

        await CopyAsync(source, targets, partSize, verify, () =>
        {
            entries.Add(entry);
            UlCfg.Write(root, entries);
        }, progress, token);
        return entry;
    }

    /// <summary>Junta as partes USBExtreme de volta em uma ISO.</summary>
    public static async Task ExtractUlAsync(
        string root, UlEntry entry, string destination,
        IProgress<ConvertProgress>? progress, CancellationToken token)
    {
        var parts = UlCfg.PartPaths(root, entry);
        var missing = parts.FirstOrDefault(p => !File.Exists(p));
        if (parts.Count == 0 || missing != null)
            throw new FileNotFoundException($"Falta uma parte do jogo: {missing}");
        if (File.Exists(destination))
            throw new IOException("O arquivo de destino já existe. Escolha outro nome.");

        long total = parts.Sum(p => new FileInfo(p).Length);
        RequireSpace(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(destination))!, total);
        var temp = destination + ".parcial";
        if (File.Exists(temp))
            throw new IOException($"Existe um arquivo incompleto de uma operação anterior:\n{temp}");

        var buffer = new byte[BufferSize];
        long done = 0;
        bool created = false;
        try
        {
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                created = true;
                foreach (var part in parts)
                {
                    await using var input = File.OpenRead(part);
                    int read;
                    while ((read = await input.ReadAsync(buffer, token)) > 0)
                    {
                        await output.WriteAsync(buffer.AsMemory(0, read), token);
                        done += read;
                        progress?.Report(new ConvertProgress(done * 100.0 / total, "Restaurando ISO"));
                    }
                }
                output.Flush(true);
            }
            File.Move(temp, destination);
        }
        catch
        {
            if (created) TryDelete(temp);
            throw;
        }
    }

    public static async Task<string> Sha256Async(
        string path, IProgress<ConvertProgress>? progress, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var stream = File.OpenRead(path);
        var buffer = new byte[BufferSize];
        int read;
        long done = 0;
        while ((read = await stream.ReadAsync(buffer, token)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            done += read;
            progress?.Report(new ConvertProgress(done * 100.0 / Math.Max(1, stream.Length), "Calculando SHA-256"));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static async Task CopyAsync(
        string source, IReadOnlyList<string> targets, long partSize, bool verify, Action? commit,
        IProgress<ConvertProgress>? progress, CancellationToken token)
    {
        var temps = targets.Select(t => t + ".parcial").ToList();
        var leftover = temps.FirstOrDefault(File.Exists);
        if (leftover != null)
            throw new IOException($"Existe um arquivo incompleto de uma operação anterior. Apague-o e tente de novo:\n{leftover}");

        var created = new List<string>();
        var buffer = new byte[BufferSize];
        try
        {
            using var sourceHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var input = File.OpenRead(source))
            {
                long total = input.Length, done = 0;
                for (int i = 0; i < temps.Count; i++)
                {
                    await using var output = new FileStream(temps[i], FileMode.CreateNew, FileAccess.Write);
                    created.Add(temps[i]);
                    long left = Math.Min(partSize, total - done);
                    while (left > 0)
                    {
                        int read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), token);
                        if (read == 0) throw new EndOfStreamException("O arquivo de origem terminou antes do esperado.");
                        await output.WriteAsync(buffer.AsMemory(0, read), token);
                        sourceHash.AppendData(buffer, 0, read);
                        left -= read;
                        done += read;
                        progress?.Report(new ConvertProgress(done * (verify ? 50.0 : 100.0) / total, "Copiando"));
                    }
                    output.Flush(true);
                }
            }

            if (verify)
            {
                using var copyHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long total = temps.Sum(t => new FileInfo(t).Length), done = 0;
                foreach (var temp in temps)
                {
                    await using var check = File.OpenRead(temp);
                    int read;
                    while ((read = await check.ReadAsync(buffer, token)) > 0)
                    {
                        copyHash.AppendData(buffer, 0, read);
                        done += read;
                        progress?.Report(new ConvertProgress(50 + done * 50.0 / total, "Verificando cópia"));
                    }
                }
                if (!sourceHash.GetHashAndReset().AsSpan().SequenceEqual(copyHash.GetHashAndReset()))
                    throw new IOException("A verificação falhou: a cópia é diferente do original.");
            }

            for (int i = 0; i < temps.Count; i++)
            {
                File.Move(temps[i], targets[i]);
                created[i] = targets[i];
            }
            commit?.Invoke();
        }
        catch
        {
            created.ForEach(TryDelete);
            throw;
        }
    }

    private static void RequireId(string gameId)
    {
        if (!OplNames.IsValidId(gameId))
            throw new InvalidDataException("ID do jogo inválido. Use o formato SLUS_123.45.");
    }

    private static void RequireSpace(string path, long needed)
    {
        long free;
        try
        {
            var drive = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(path))!);
            free = drive.AvailableFreeSpace;
        }
        catch (ArgumentException)
        {
            return; // Caminho de rede: o sistema informará se faltar espaço.
        }
        if (free < needed)
            throw new IOException($"Espaço insuficiente. Necessário: {Format.Size(needed)}; livre: {Format.Size(free)}.");
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
