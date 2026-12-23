using System.Text;
using OplManager.Core;
using Xunit;

namespace OplManager.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "opl-" + Guid.NewGuid().ToString("N"));

    public CoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    // Valores de referência gerados com o algoritmo em C usado pelo iso2opl.
    [Theory]
    [InlineData("", 0x00000000u)]
    [InlineData("A", 0x935FAD90u)]
    [InlineData("Test Game", 0x1C9B6AE0u)]
    [InlineData("God of War II", 0xBA7BEEF8u)]
    public void Crc_igual_ao_do_opl(string name, uint expected) => Assert.Equal(expected, OplNames.Crc32(name));

    [Fact]
    public void Nome_sem_acentos_e_com_limite()
    {
        Assert.Equal("Acao Final", OplNames.Sanitize("Ação: Final?"));
        Assert.Equal(32, OplNames.Sanitize(new string('x', 50)).Length);
    }

    [Fact]
    public void Le_id_de_uma_iso()
    {
        var info = Iso9660.Read(CreateIso());
        Assert.Equal("SLUS_200.02", info.GameId);
        Assert.Equal(DiscMedia.CD, info.Media);
        Assert.False(info.Truncated);
    }

    [Fact]
    public void Arquivo_qualquer_nao_e_iso()
    {
        var path = Path.Combine(_dir, "falso.iso");
        File.WriteAllBytes(path, new byte[100_000]);
        Assert.Throws<InvalidDataException>(() => Iso9660.Read(path));
    }

    [Fact]
    public async Task Divide_e_restaura_sem_alterar_o_original()
    {
        var iso = CreateIso();
        var original = File.ReadAllBytes(iso);

        var entry = await Installer.InstallUlAsync(iso, _dir, "SLUS_200.02", "Test Game", DiscMedia.DVD,
            true, null, CancellationToken.None, partSize: 20_000);

        Assert.Equal(3, entry.Parts);
        Assert.True(File.Exists(Path.Combine(_dir, "ul.1C9B6AE0.SLUS_200.02.00")));
        Assert.Equal(64, new FileInfo(Path.Combine(_dir, "ul.cfg")).Length);
        Assert.Equal("Test Game", UlCfg.Read(_dir).Single().Name);

        var restored = Path.Combine(_dir, "restaurado.iso");
        await Installer.ExtractUlAsync(_dir, entry, restored, null, CancellationToken.None);
        Assert.Equal(original, File.ReadAllBytes(restored));
        Assert.Equal(original, File.ReadAllBytes(iso));
    }

    [Fact]
    public async Task Nao_sobrescreve_arquivo_existente()
    {
        var iso = CreateIso();
        await Installer.InstallIsoAsync(iso, _dir, "SLUS_200.02", "Test", DiscMedia.DVD, true, null, default);
        await Assert.ThrowsAsync<IOException>(() =>
            Installer.InstallIsoAsync(iso, _dir, "SLUS_200.02", "Test", DiscMedia.DVD, true, null, default));
    }

    [Fact]
    public async Task Cancelamento_nao_deixa_restos()
    {
        var iso = CreateIso();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Installer.InstallUlAsync(iso, _dir, "SLUS_200.02", "Test", DiscMedia.DVD, true, null, cancel.Token));
        Assert.Empty(Directory.GetFiles(_dir, "ul.*"));
        Assert.True(File.Exists(iso));
    }

    /// <summary>Cria uma ISO 9660 mínima com SYSTEM.CNF.</summary>
    private string CreateIso()
    {
        const int sector = 2048;
        var data = new byte[25 * sector];
        int pvd = 16 * sector;
        data[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(data, pvd + 1);
        BitConverter.GetBytes(25).CopyTo(data, pvd + 80);
        BitConverter.GetBytes(18).CopyTo(data, pvd + 158);
        BitConverter.GetBytes(sector).CopyTo(data, pvd + 166);

        var content = Encoding.ASCII.GetBytes("BOOT2 = cdrom0:\\SLUS_200.02;1\r\n");
        int record = 18 * sector;
        data[record] = 46;
        BitConverter.GetBytes(19).CopyTo(data, record + 2);
        BitConverter.GetBytes(content.Length).CopyTo(data, record + 10);
        data[record + 32] = 12;
        Encoding.ASCII.GetBytes("SYSTEM.CNF;1").CopyTo(data, record + 33);
        content.CopyTo(data, 19 * sector);

        var path = Path.Combine(_dir, "jogo.iso");
        File.WriteAllBytes(path, data);
        return path;
    }
}
