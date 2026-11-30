using System.Text.Json;
using Scout.Infrastructure.Provedor;

namespace Scout.Tests;

/// <summary>Escalação e lances pela PitchAPI no formato da API-Football (backlog item 9: sair do Pro).</summary>
public class DetalhesPelaPitchTests
{
    // Galo x Vasco, 29/11/2026: titulares do Galo com a posição no campo (pitch_y alto = direita)
    const string Escalacao = """
        {"home_team":{"id":"t_galo"},"away_team":{"id":"t_vasco"},
         "home":{"formation":"4-2-3-1","coach":{"name":"Eduardo Domínguez"},"starters":[
           {"player_id":"p1","name":"Everson","pitch_x":0.1,"pitch_y":0.5},
           {"player_id":"p2","name":"Natanael","pitch_x":0.29,"pitch_y":0.88},{"player_id":"p3","name":"Vitão","pitch_x":0.29,"pitch_y":0.63},
           {"player_id":"p4","name":"Ruan","pitch_x":0.29,"pitch_y":0.38},{"player_id":"p5","name":"Renan Lodi","pitch_x":0.29,"pitch_y":0.13},
           {"player_id":"p6","name":"Alan Franco","pitch_x":0.49,"pitch_y":0.7},{"player_id":"p7","name":"Kevin Castaño","pitch_x":0.49,"pitch_y":0.3},
           {"player_id":"p8","name":"Tomás Cuello","pitch_x":0.68,"pitch_y":0.84},{"player_id":"p9","name":"Fred","pitch_x":0.68,"pitch_y":0.5},
           {"player_id":"p10","name":"Bernard","pitch_x":0.68,"pitch_y":0.16},{"player_id":"p11","name":"Victor Hugo","pitch_x":0.87,"pitch_y":0.5}],
           "subs":[{"player_id":"p12","name":"Alexsander","pitch_x":0,"pitch_y":0}]},
         "away":{"formation":"4-1-4-1","coach":{"name":"Pedro Emanuel"},"starters":[],"subs":[]}}
        """;

    const string Lances = """
        {"events":[
          {"event_type":"goal","minute":80,"minute_added":0,"period":"SecondHalf","team_id":"t_vasco","player":{"id":"v9","name":"Alan Lescano"},"is_own_goal":false,"is_penalty":false},
          {"event_type":"substitution","minute":46,"minute_added":0,"period":"SecondHalf","team_id":"t_galo","player":{"id":"p7","name":"Kevin Castaño"},"sub_in_player":{"id":"p12","name":"Alexsander"}},
          {"event_type":"yellowcard","minute":45,"minute_added":2,"period":"FirstHalf","team_id":"t_galo","player":{"id":"p5","name":"Renan Lodi"}},
          {"event_type":"goal","minute":30,"minute_added":0,"period":"FirstHalf","team_id":"t_galo","player":{"id":"p11","name":"Victor Hugo"},"is_own_goal":false,"is_penalty":true},
          {"event_type":"goal","minute":3,"minute_added":0,"period":"PenaltyShootout","team_id":"t_galo","player":{"id":"p9","name":"Fred"}}]}
        """;

    static JsonElement J(string s) => JsonDocument.Parse(s).RootElement;
    static readonly Func<int, string?, string?, int?> Ids = (_, fonte, _) => fonte is { } f && f.StartsWith('p') ? int.Parse(f[1..]) : null;

    [Fact]
    public void Posicao_no_campo_vira_a_funcao_tatica()
    {
        var d = DetalhesPelaPitch.Montar(J(Escalacao), null, null, 1062, 133, "Galo", "Vasco", Ids);
        var galo = d.Lados.Single(l => l.ClubeId == 1062);
        Assert.Equal("4-2-3-1", galo.Esquema);
        Assert.Equal("Eduardo Domínguez", galo.Treinador);
        string Funcao(string nome) => galo.Titulares.Single(j => j.Nome == nome).Funcao!;
        Assert.Equal("Goleiro", Funcao("Everson"));
        Assert.Equal("Lateral esquerdo", Funcao("Renan Lodi"));
        Assert.Equal("Lateral direito", Funcao("Natanael"));
        Assert.Equal("Centroavante", Funcao("Victor Hugo"));
        Assert.Equal(5, galo.Titulares.Single(j => j.Nome == "Renan Lodi").Id);
        Assert.Single(galo.Reservas);
        // o lado sem titulares (escalação não confirmada) entra vazio, sem inventar ninguém
        Assert.Empty(d.Lados.Single(l => l.ClubeId == 133).Titulares);
    }

    [Fact]
    public void Lances_em_ordem_com_quem_saiu_e_quem_entrou()
    {
        var d = DetalhesPelaPitch.Montar(J(Escalacao), J(Lances), null, 1062, 133, "Galo", "Vasco", Ids);
        Assert.Equal(["Gol de pênalti", "Cartão amarelo", "Substituição", "Gol", "Pênalti convertido na disputa"], d.Eventos.Select(e => e.Tipo).ToList());
        var troca = d.Eventos.Single(e => e.Tipo == "Substituição");
        Assert.Equal(("Kevin Castaño", "Alexsander", 7, 12), (troca.Jogador, troca.Outro, troca.JogadorId, troca.OutroId));
        Assert.Equal(2, d.Eventos.Single(e => e.Tipo == "Cartão amarelo").Acrescimo);
        Assert.Equal(133, d.Eventos.Single(e => e.Tipo == "Gol").ClubeId);
    }

    [Fact]
    public void Esquema_que_nao_fecha_com_os_titulares_nao_ganha_grade()
    {
        var lado = J("""{"formation":"4-4-2","starters":[{"name":"A","pitch_x":0.1,"pitch_y":0.5}]}""");
        Assert.All(DetalhesPelaPitch.Grade(lado, "4-4-2"), x => Assert.Null(x.Grade));
    }
}
