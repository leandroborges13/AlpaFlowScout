using Scout.Domain;
using Scout.Infrastructure.Provedor;

namespace Scout.Tests;

public class TemporadaComProTests
{
    [Fact]
    public void Junta_a_temporada_do_Pro_com_os_jogos_depois_dela()
    {
        var pro = new EstatisticaTemporada { Jogos = 20, Titular = 18, Minutos = 1700, Gols = 9, Passes = 400, PrecisaoPasses = 80m, PenaltisConvertidos = 2, PosicaoProvedor = "Attacker" };
        var depois = new EstatisticaTemporada { Jogos = 2, Titular = 2, Minutos = 180, Gols = 1, Passes = 100, PrecisaoPasses = 90m };
        var r = TemporadaPelosJogos.Juntar(pro, depois);
        Assert.Equal(22, r.Jogos);
        Assert.Equal(20, r.Titular);
        Assert.Equal(1880, r.Minutos);
        Assert.Equal(10, r.Gols);
        Assert.Equal(500, r.Passes);
        Assert.Equal(82m, r.PrecisaoPasses); // (80*400 + 90*100) / 500
        Assert.Equal(2, r.PenaltisConvertidos);
        Assert.Equal("Attacker", r.PosicaoProvedor);
    }

    [Fact]
    public void Sem_jogo_depois_fica_o_numero_do_Pro()
    {
        var pro = new EstatisticaTemporada { Jogos = 5, Minutos = 400, Passes = 50, PrecisaoPasses = 70m };
        var r = TemporadaPelosJogos.Juntar(pro, TemporadaPelosJogos.Somar([], null));
        Assert.Equal(5, r.Jogos);
        Assert.Equal(400, r.Minutos);
        Assert.Equal(70m, r.PrecisaoPasses);
    }

    [Theory]
    [InlineData("Dynamo Makhachkala", "Dinamo Makhachkala")]
    [InlineData("Dynamo Moscow", "Dynamo")]
    [InlineData("Lokomotiv Moscow", "Lokomotiv")]
    public void Times_russos_da_PitchAPI_ligam_ao_nosso(string pitch, string nosso) =>
        Assert.Equal(PitchApi.Nome(nosso), ColetaPitch.ApelidosPitch[PitchApi.Nome(pitch)]);
}
