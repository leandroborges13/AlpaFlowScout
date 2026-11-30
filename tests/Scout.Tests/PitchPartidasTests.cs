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
