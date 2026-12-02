using System.Text.Json;
using Scout.Infrastructure.Provedor;

namespace Scout.Tests;

/// <summary>Estatística do time pela PitchAPI (/stats), para seguir sem o Pro da API-Football (backlog item 9).</summary>
public class PitchPartidasTests
{
    const string Stats = """
        {"match_id":"m_0OLn1u","periods":[
          {"period":"FirstHalf","groups":[{"group_name":"Top stats","items":[{"key":"total_shots","home":"9","away":"2"}]}]},
          {"period":"All","groups":[
            {"group_name":"Top stats","items":[
              {"key":"BallPossesion","home":"27","away":"73"},{"key":"total_shots","home":"16","away":"8"},
              {"key":"ShotsOnTarget","home":"7","away":"3"},{"key":"expected_goals","home":"1.86","away":"0.59"},
              {"key":"accurate_passes","home":"186 (74%)","away":"586 (87%)"},{"key":"corners","home":"2","away":"4"}]},
            {"group_name":"Shots","items":[{"key":"ShotsOnTarget","home":"99","away":"99"},{"key":"shots_inside_box","home":"13","away":"3"}]},
            {"group_name":"Defence","items":[{"key":"keeper_saves","home":"3","away":"5"}]},
            {"group_name":"Discipline","items":[{"key":"fouls","home":"16","away":"12"},{"key":"yellow_cards","home":"2","away":"1"},{"key":"red_cards","home":"0","away":"0"}]},
            {"group_name":"Passes","items":[{"key":"Offsides","home":"5","away":"0"},{"key":"passes","home":"253","away":"673"}]}]}]}
        """;

    [Fact]
    public void Le_o_periodo_inteiro_com_numero_e_porcentagem()
    {
        var (casa, fora) = ColetaPitch.LerEstatisticaDoJogo(JsonDocument.Parse(Stats).RootElement);
        Assert.NotNull(casa); Assert.NotNull(fora);
        Assert.Equal(27, casa!.Posse); Assert.Equal(73, fora!.Posse);
        Assert.Equal(16, casa.Finalizacoes); // do período "All", não do 1º tempo
        Assert.Equal(7, casa.NoAlvo);        // a primeira ocorrência da chave vale
        Assert.Equal(186, casa.PassesCertos); Assert.Equal(253, casa.Passes);
        Assert.Equal(1.86, casa.Xg); Assert.Equal(0.59, fora.Xg);
        Assert.Equal(13, casa.NaArea); Assert.Equal(4, fora.Escanteios); Assert.Equal(5, fora.Defesas);
        Assert.Equal(16, casa.Faltas); Assert.Equal(5, casa.Impedimentos); Assert.Equal(2, casa.Amarelos); Assert.Equal(0, casa.Vermelhos);
    }

    [Fact]
    public void Sem_periodo_inteiro_nao_inventa_numero()
    {
        var (casa, fora) = ColetaPitch.LerEstatisticaDoJogo(JsonDocument.Parse("""{"periods":[]}""").RootElement);
        Assert.Null(casa); Assert.Null(fora);
    }
}

/// <summary>Sem o Pro, o técnico do jogo vem da escalação da PitchAPI só com o nome (backlog item 9).</summary>
public class TecnicoPelaPitchTests
{
    static readonly (int Id, string Nome)[] Todos = [(1, "Rafael Lacerda"), (2, "Lacerda Rafael"), (3, "Abel Ferreira"), (4, "Cuca")];

    [Fact]
    public void Liga_entre_os_do_clube_com_nome_invertido_e_no_empate_fica_o_mais_recente()
    {
        // o Pro tem o mesmo técnico com dois ids; o mais recente vem primeiro
        Assert.Equal(129, Scout.Infrastructure.Provedor.ColetaPitch.EscolherTreinador("Rogério Ceni", [(129, "Rogério Ceni"), (25694, "Ceni Rogerio")], () => Todos));
        Assert.Equal(25694, Scout.Infrastructure.Provedor.ColetaPitch.EscolherTreinador("Rogério Ceni", [(25694, "Ceni Rogerio"), (129, "Rogério Ceni")], () => Todos));
        Assert.Equal(2250, Scout.Infrastructure.Provedor.ColetaPitch.EscolherTreinador("Eduardo Domínguez", [(127, "Jorge Sampaoli"), (2250, "E. Domínguez")], () => Todos));
    }

    [Fact]
    public void Fora_do_clube_so_com_as_mesmas_palavras_e_um_dono()
    {
        Assert.Equal(3, Scout.Infrastructure.Provedor.ColetaPitch.EscolherTreinador("Abel Ferreira", [(10, "Outro Técnico")], () => Todos));
        // dois donos ("Rafael Lacerda" e "Lacerda Rafael"): técnico novo
        Assert.Null(Scout.Infrastructure.Provedor.ColetaPitch.EscolherTreinador("Rafael Lacerda", [], () => Todos));
        // uma palavra só ("Cuca") fora do clube: não arrisca
        Assert.Null(Scout.Infrastructure.Provedor.ColetaPitch.EscolherTreinador("Cuca", [], () => Todos));
    }
}
