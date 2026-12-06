using Scout.Application.Consultas;

namespace Scout.Tests;

public class NotasPorJogoTests
{
    [Fact]
    public void Media_conta_so_os_jogos_com_nota()
    {
        var jogos = new List<NotaNoJogo>
        {
            new(1, "2026-11-01", "Time A", true, "2 x 0", 90, 70, 1, 0),
            new(2, "2026-11-08", "Time B", false, "1 x 1", 15, null, 0, 0), // entrou no fim: sem nota
            new(3, "2026-11-15", "Time C", true, "0 x 1", 90, 50, 0, 0),
        };
        var r = ObterNotasPorJogoHandler.Montar(10, "Série A", 2026, jogos);
        Assert.Equal(60, r.Media);
        Assert.Equal(3, r.Jogos.Count);
    }

    [Fact]
    public void Sem_nenhuma_nota_a_media_fica_nula()
    {
        var r = ObterNotasPorJogoHandler.Montar(10, "Série A", 2026, [new(1, "2026-11-01", "Time A", true, "2 x 0", 10, null, 0, 0)]);
        Assert.Null(r.Media);
    }
}
