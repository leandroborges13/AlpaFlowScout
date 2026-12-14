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

    [Theory]
    [InlineData("Goalkeeper", 2, 4)] // todos os jogos coletados: vale a soma (3 + 1)
    [InlineData("Goalkeeper", 3, 2)] // falta um jogo na coleta: fica o número do Pro
    [InlineData("Defender", 2, 2)]   // jogador de linha: fica o número do Pro
    public void Gols_sofridos_do_goleiro_pela_soma_dos_jogos(string posicao, int jogosNoPro, int esperado)
    {
        var temporada = new EstatisticaTemporada { Jogos = jogosNoPro, PosicaoProvedor = posicao, GolsSofridos = 2 };
        var jogos = new List<DesempenhoAvancado> { Jogo(1, 90, 0, 20, 10, Bruto(3, 0, 0, 0)), Jogo(2, 90, 0, 20, 10, Bruto(1, 0, 0, 0)) };
        Assert.Equal(esperado, TemporadaPelosJogos.GolsSofridosDoGoleiro(temporada, jogos));
    }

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

/// <summary>Desempenho sem atleta ligado depois da coleta: pelo id da fonte e o goleiro pela escalação.</summary>
public class ReligarDesempenhosTests
{
    [Fact]
    public void Goleiro_so_com_um_nome_liga_pela_escalacao_e_leva_os_outros_jogos_dele()
    {
        var sem = new List<SemLigacao>
        {
            new(1, 100, 133, "PitchAPI", "g1", true),  // "Léo" no jogo 100
            new(2, 101, 133, "PitchAPI", "g1", true),  // "Léo" no jogo 101, sem escalação
            new(3, 100, 133, "PitchAPI", "x9", false), // jogador de linha que ninguém conhece
        };
        var (d, peloId, pelaEscalacao) = ReligarDesempenhos.Decidir(sem, [], [(100, 133, 41169), (100, 1062, 7)], []);
        Assert.Equal(41169, d[1]);
        Assert.Equal(41169, d[2]);
        Assert.False(d.ContainsKey(3));
        Assert.Equal((1, 1), (pelaEscalacao, peloId));
    }

    [Fact]
    public void Pelo_id_so_quando_aponta_para_um_atleta_e_ele_nao_tem_outra_linha_no_jogo()
    {
        var sem = new List<SemLigacao> { new(1, 100, 1, "PitchAPI", "a", false), new(2, 100, 1, "PitchAPI", "b", false), new(3, 100, 1, "Bzzoiro", "a", false) };
        var ligados = new List<(string, string, int)> { ("PitchAPI", "a", 5), ("PitchAPI", "b", 6), ("PitchAPI", "b", 7) };
        var (d, _, _) = ReligarDesempenhos.Decidir(sem, ligados, [], [(100, "PitchAPI", 9)]);
        Assert.Equal(5, d[1]);
        Assert.False(d.ContainsKey(2)); // b aponta para dois atletas
        Assert.False(d.ContainsKey(3)); // o id "a" da Bzzoiro é outro jogador
    }

    [Fact]
    public void Goleiro_ja_ligado_no_jogo_nao_e_repetido()
    {
        var sem = new List<SemLigacao> { new(1, 100, 133, "PitchAPI", "g2", true) };
        var (d, _, _) = ReligarDesempenhos.Decidir(sem, [], [(100, 133, 41169)], [(100, "PitchAPI", 41169)]);
        Assert.Empty(d);
    }

    [Fact]
    public void Reconhece_goleiro_pela_resposta_guardada()
    {
        Assert.True(ReligarDesempenhos.EhGoleiro("PitchAPI", 2, "{}"));
        Assert.True(ReligarDesempenhos.EhGoleiro("Bzzoiro", 0, "{\"player\":{\"position\":\"G\"}}"));
        Assert.False(ReligarDesempenhos.EhGoleiro("Bzzoiro", 0, "{\"player\":{\"position\":\"F\"}}"));
        Assert.False(ReligarDesempenhos.EhGoleiro("PitchAPI", 0, "não é json"));
    }
}

public class AtletasNovosTests
{
    static readonly Dictionary<string, List<(int Id, string Nome, string? Completo)>> Cadastro = ReligarDesempenhos.Indice(
    [
        (1, "T. Cuello", "Tomás Cuello"), (2, "Gabriel Pereira", null), (3, "Gabriel Menino", null), (4, "Léo Jardim", null), (5, "Kaio César", null), (6, "Palacios", null),
    ]);

    [Fact]
    public void Transferencia_liga_so_com_o_nome_igual_e_unico()
    {
        Assert.Equal(("ligar", (int?)5), ReligarDesempenhos.DecidirNovo("Kaio Cesar", Cadastro));
        Assert.Equal("dúvida", ReligarDesempenhos.DecidirNovo("Tomás Cuello", Cadastro).Decisao); // parecido não basta no cadastro inteiro
        Assert.Equal("dúvida", ReligarDesempenhos.DecidirNovo("Yorleys Mena Palacios", Cadastro).Decisao);
    }

    [Fact]
    public void Ninguem_parecido_cria()
        => Assert.Equal(("criar", (int?)null), ReligarDesempenhos.DecidirNovo("Kauã Pascini", Cadastro));

    [Fact]
    public void Nome_que_bate_em_varios_ou_curto_demais_fica_na_duvida()
    {
        Assert.Equal("dúvida", ReligarDesempenhos.DecidirNovo("Gabriel", Cadastro).Decisao);
        Assert.Equal("dúvida", ReligarDesempenhos.DecidirNovo("Neto", Cadastro).Decisao);
        Assert.Equal("dúvida", ReligarDesempenhos.DecidirNovo("Léo", Cadastro).Decisao);
    }

    [Fact]
    public void Gol_de_penalti_pelos_lances_sem_disputa_e_sem_gol_contra()
    {
        // Palmeiras x Santos, 03/12/2026: Andreas Pereira de pênalti nos acréscimos
        var lances = JsonDocument.Parse("""
            {"events":[
              {"event_type":"goal","period":"SecondHalf","player":{"id":"p_0ODQAK"},"is_own_goal":false,"is_penalty":false},
              {"event_type":"goal","period":"SecondHalf","player":{"id":"p_3skj0z"},"is_own_goal":false,"is_penalty":true},
              {"event_type":"goal","period":"PenaltyShootout","player":{"id":"p7"},"is_own_goal":false,"is_penalty":true},
              {"event_type":"goal","period":"FirstHalf","player":{"id":"p8"},"is_own_goal":true,"is_penalty":true}]}
            """).RootElement;
        var g = ColetaPitch.GolsDePenalti(lances)!;
        Assert.Equal(1, g["p_3skj0z"]);
        Assert.Single(g);
        Assert.Null(ColetaPitch.GolsDePenalti(null));
    }
}
