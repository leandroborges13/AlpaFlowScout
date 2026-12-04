using System.Text.Json;
using Scout.Domain;
using Scout.Infrastructure.Provedor;

namespace Scout.Tests;

/// <summary>Jogos marcados pela Bzzoiro (backlog item 9): o palpite e o "próximo jogo" seguem sem o Pro da API-Football.</summary>
public class AgendaBzzoiroTests
{
    static JsonElement Ev(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Jogo_marcado_vira_NS_com_rodada_do_Pro_e_sem_placar()
    {
        var j = ColetaBzzoiro.LerJogo(Ev("""{"event_date":"2026-12-03T00:30:00Z","status":"notstarted","round_number":38,"round_name":"","home_score":0,"away_score":0,"season":{"year":2026}}"""))!;
        Assert.Equal("NS", j.Status);
        Assert.Equal("Regular Season - 38", j.Rodada);
        Assert.Null(j.GolsCasa); Assert.Null(j.GolsFora);
        Assert.Equal(new DateTime(2026, 12, 3, 0, 30, 0, DateTimeKind.Utc), j.Quando);
        Assert.Equal(DateTimeKind.Utc, j.Quando.Kind);
        Assert.Equal(2026, j.Temporada);
    }

    [Theory]
    [InlineData("""{"event_date":"2026-11-29T00:00:00Z","status":"finished","home_score":1,"away_score":2,"penalty_shootout":null,"extra_time_score":null}""", "FT")]
    [InlineData("""{"event_date":"2026-11-29T00:00:00Z","status":"finished","home_score":1,"away_score":1,"penalty_shootout":{"home":4,"away":3}}""", "PEN")]
    [InlineData("""{"event_date":"2026-11-29T00:00:00Z","status":"postponed"}""", "PST")]
    [InlineData("""{"event_date":"2026-11-29T00:00:00Z","status":"inprogress"}""", "LIVE")]
    public void Status_no_formato_da_API_Football(string json, string esperado) =>
        Assert.Equal(esperado, ColetaBzzoiro.LerJogo(Ev(json))!.Status);

    [Fact]
    public void API_v2_temporada_pelo_id_da_atual_da_liga_e_times_pelos_ids()
    {
        // formato da v2 (04/12/2026, a v1 foi aposentada com 410): season_id em vez de season.year e times sem objeto
        var ev = Ev("""{"id":7373,"season_id":28,"home_team_id":164,"home_team":"Vasco da Gama","away_team_id":157,"away_team":"Vitória","event_date":"2026-12-03T00:30:00+00:00","status":"finished","round_number":38,"round_name":"","home_score":3,"away_score":0,"penalty_shootout":null,"extra_time_score":null}""");
        var atual = new Dictionary<int, int> { [28] = 2026 };
        var j = ColetaBzzoiro.LerJogo(ev, atual)!;
        Assert.Equal(2026, j.Temporada);
        Assert.Equal("FT", j.Status);
        Assert.Equal(3, j.GolsCasa);
        // jogo de outra temporada (id que não é o da atual) não passa como desta
        Assert.Equal(0, ColetaBzzoiro.LerJogo(Ev("""{"season_id":29,"event_date":"2027-01-28T00:00:00Z","status":"notstarted"}"""), atual)!.Temporada);
        Assert.Equal([(164, "Vasco da Gama"), (157, "Vitória")], ColetaBzzoiro.TimesDoEvento(ev).ToList());
    }

    [Fact]
    public void Fase_de_copa_vale_mais_que_o_numero_da_rodada()
    {
        var j = ColetaBzzoiro.LerJogo(Ev("""{"event_date":"2026-12-06T19:00:00Z","status":"notstarted","round_number":7,"round_name":"Final"}"""))!;
        Assert.Equal("Final", j.Rodada);
    }

    [Fact]
    public void Confronto_adiado_e_achado_mesmo_longe_da_data()
    {
        var quando = new DateTime(2026, 12, 2, 0, 30, 0, DateTimeKind.Utc);
        var partidas = new List<Partida>
        {
            new() { Id = 1, MandanteId = 118, VisitanteId = 1062, Data = quando.AddDays(-150), Status = "FT" },   // turno: outro jogo
            new() { Id = 2, MandanteId = 118, VisitanteId = 1062, Data = quando.AddDays(-10), Status = "PST" },  // adiado
            new() { Id = 3, MandanteId = 1062, VisitanteId = 118, Data = quando, Status = "NS" },                // invertido: não é
        };
        Assert.Equal(2, ColetaPitch.MesmoConfronto(partidas, 118, 1062, quando)!.Id);
        Assert.Null(ColetaPitch.MesmoConfronto(partidas.Take(1), 118, 1062, quando));
    }
}
