using System.Text.Json;
using Scout.Domain;
using Scout.Infrastructure.Provedor;

namespace Scout.Tests;

/// <summary>Temporada do atleta somada jogo a jogo, sem o /players do Pro (backlog item 9, passo 3).</summary>
public class TemporadaPelosJogosTests
{
    static string Bruto(int golsSofridos, int bloqueios, int? amarelos, int? vermelhos)
    {
        var cartoes = amarelos is null ? "null" : "{\"yellow\":" + amarelos + ",\"red\":" + vermelhos + "}";
        return "{\"players\":{\"player\":{\"id\":\"p1\"},\"team_id\":\"t1\",\"stats\":["
            + "{\"title\":\"Top stats\",\"stats\":{\"a\":{\"key\":\"goals_conceded\",\"stat\":{\"value\":" + golsSofridos + "}}}},"
            + "{\"title\":\"Defense\",\"stats\":{\"b\":{\"key\":\"shot_blocks\",\"stat\":{\"value\":" + bloqueios + "}}}}]},"
            + "\"cards\":" + cartoes + "}";
    }

    static DesempenhoAvancado Jogo(int partida, int minutos, int gols, int passes, int certos, string bruto) => new()
    {
        PartidaId = partida, ClubeId = 1062, AtletaId = 7, Fonte = "PitchAPI", Minutos = minutos, Gols = gols, Assistencias = 1,
        Finalizacoes = 3, FinalizacoesNoAlvo = 1, Passes = passes, PassesCertos = certos, ChancesCriadas = 2,
        DuelosGanhos = 4, DuelosPerdidos = 2, Dribles = 3, DriblesCertos = 1, Bruto = bruto,
    };

    [Fact]
    public void Soma_os_jogos_com_titular_pela_escalacao_e_cartoes_pelos_lances()
    {
        var jogos = new List<DesempenhoAvancado>
        {
            Jogo(1, 90, 1, 40, 30, Bruto(2, 1, 1, 0)),
            Jogo(2, 25, 0, 10, 10, Bruto(0, 0, 0, 1)),
            Jogo(3, 90, 2, 50, 40, Bruto(1, 2, null, null)), // jogo coletado antes de guardar os cartões
        };
        var e = TemporadaPelosJogos.Somar(jogos, [1, 3]);

        Assert.Equal(3, e.Jogos);
        Assert.Equal(2, e.Titular);
        Assert.Equal(205, e.Minutos);
        Assert.Equal(3, e.Gols);
        Assert.Equal(3, e.Assistencias);
        Assert.Equal(100, e.Passes);
        Assert.Equal(80m, e.PrecisaoPasses);
        Assert.Equal(6, e.PassesDecisivos);
        Assert.Equal(18, e.Duelos);
        Assert.Equal(12, e.DuelosGanhos);
        Assert.Equal(3, e.GolsSofridos);
        Assert.Equal(3, e.Bloqueios);
        Assert.Equal(1, e.Amarelos);
        Assert.Equal(1, e.Vermelhos);
    }

    [Fact]
    public void Sem_escalacao_ninguem_e_titular()
    {
        var e = TemporadaPelosJogos.Somar([Jogo(1, 90, 0, 0, 0, "{}")], null);
        Assert.Equal(1, e.Jogos);
        Assert.Equal(0, e.Titular);
        Assert.Null(e.PrecisaoPasses);
    }

    [Fact]
    public void Cartoes_pelos_lances_com_segundo_amarelo_como_vermelho_e_sem_a_disputa()
    {
        var lances = JsonDocument.Parse("""
            {"events":[
              {"event_type":"yellowcard","period":"FirstHalf","player":{"id":"p5"}},
              {"event_type":"yellowredcard","period":"SecondHalf","player":{"id":"p5"}},
              {"event_type":"redcard","period":"SecondHalf","player":{"id":"p9"}},
              {"event_type":"yellowcard","period":"PenaltyShootout","player":{"id":"p2"}},
              {"event_type":"goal","period":"FirstHalf","player":{"id":"p11"}}]}
            """).RootElement;
        var c = ColetaPitch.Cartoes(lances)!;
        Assert.Equal((1, 1), c["p5"]);
        Assert.Equal((0, 1), c["p9"]);
        Assert.False(c.ContainsKey("p2"));
        Assert.False(c.ContainsKey("p11"));
        Assert.Null(ColetaPitch.Cartoes(null));
    }
}

/// <summary>Time do jogo na Bzzoiro quando o nome não casa com o nosso (ex.: "Atlético Mineiro" x "Atletico-MG").</summary>
public class TimesDoJogoBzzoiroTests
{
    [Fact]
    public void Quando_so_um_lado_casa_o_outro_nome_e_o_adversario()
    {
        var t = ColetaBzzoiro.TimesDoJogo(["Bahia", "Clube Atlético Mineiro", "Bahia", null], "Bahia", "Atletico-MG");
        Assert.True(t["Bahia"]);
        Assert.False(t["Clube Atlético Mineiro"]);
    }

    [Fact]
    public void Tres_nomes_sem_par_nao_adivinha()
    {
        var t = ColetaBzzoiro.TimesDoJogo(["Bahia", "X", "Y"], "Bahia", "Atletico-MG");
        Assert.Single(t);
    }
}
