using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Scout.Application.Consultas;
using Scout.Domain;
using Scout.Infrastructure.Dados;

namespace Scout.Infrastructure.Provedor;

/// <summary>
/// Escalação, lances e números dos atletas de um jogo pela PitchAPI (/lineups, /events, /players), no mesmo formato que vinha
/// da API-Football (item 9: sair do Pro). Usada quando o Pro não tem o jogo (vencido, jogo criado sem ele) e pela coleta, para
/// gravar a escalação. O atleta é ligado ao nosso pelo desempenho já coletado do jogo e, se não houver, pelo nome entre os do clube.
/// </summary>
/// <summary>Titulares do jogo e o nome do técnico de cada lado (clube → nome), como a PitchAPI informa.</summary>
public record EscalacaoPelaPitch(List<Escalacao> Linhas, IReadOnlyDictionary<int, string> Tecnicos);

public class DetalhesPelaPitch(HttpClient http, IConfiguration config, ScoutDbContext db, ILogger<DetalhesPelaPitch> log)
{
    public async Task<DetalhesDoProvedor?> Obter(int partidaId, CancellationToken ct)
    {
        var chave = config["PITCHAPI_KEY"];
        if (string.IsNullOrWhiteSpace(chave)) return null;
        var partida = await db.Partidas.AsNoTracking().FirstOrDefaultAsync(p => p.Id == partidaId, ct);
        if (partida is null || !partida.Encerrada || !PitchApi.Ligas.TryGetValue(partida.CompeticaoId, out var liga)) return null;
        try
        {
            var pitchId = partida.PitchId ?? await AcharNaLista(partida, liga, chave, ct);
            if (pitchId is null) return null;
            var escalacao = await Buscar($"/v1/matches/{pitchId}/lineups", chave, ct);
            var lances = await Buscar($"/v1/matches/{pitchId}/events", chave, ct);
            if (escalacao is null && lances is null) return null;
            JsonElement? jogadores = null;
            try { jogadores = await Buscar($"/v1/matches/{pitchId}/players", chave, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogInformation("Sem /players na PitchAPI para {Partida}", partidaId); }

            var nomes = await db.Clubes.AsNoTracking().Where(c => c.Id == partida.MandanteId || c.Id == partida.VisitanteId).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
            var ids = await IdsDosAtletas(partida, ct);
            return Montar(escalacao, lances, jogadores, partida.MandanteId, partida.VisitanteId,
                nomes.GetValueOrDefault(partida.MandanteId, "?"), nomes.GetValueOrDefault(partida.VisitanteId, "?"), ids);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "Detalhes da partida {Partida} indisponíveis na PitchAPI", partidaId);
            return null;
        }
    }

    /// <summary>
    /// Escalação (titulares, com a função tática) de um jogo encerrado, para a tabela de escalações. Só quem foi ligado ao nosso
    /// cadastro entra (sem id não há onde gravar). Nulo se a PitchAPI não tem.
    /// </summary>
    public async Task<EscalacaoPelaPitch?> Escalacoes(Partida partida, string pitchId, CancellationToken ct)
    {
        var chave = config["PITCHAPI_KEY"];
        if (string.IsNullOrWhiteSpace(chave)) return null;
        var escalacao = await Buscar($"/v1/matches/{pitchId}/lineups", chave, ct);
        if (escalacao is null) return null;
        var ids = await IdsDosAtletas(partida, ct);
        var r = new List<Escalacao>();
        var tecnicos = new Dictionary<int, string>();
        foreach (var (lado, clubeId) in new[] { ("home", partida.MandanteId), ("away", partida.VisitanteId) })
        {
            if (!escalacao.Value.TryGetProperty(lado, out var t) || t.ValueKind != JsonValueKind.Object) continue;
            // o técnico vem só com o nome ("coach": {"name": ...}); a coleta liga ao nosso cadastro (ColetaPitch.GravarTecnicos)
            if (Texto(t, "coach", "name") is { Length: > 0 } tecnico) tecnicos[clubeId] = tecnico;
            var esquema = Texto(t, "formation") ?? "";
            foreach (var (j, grade) in Grade(t, esquema))
            {
                if (ids(clubeId, Texto(j, "player_id"), Texto(j, "name")) is not { } atletaId || r.Any(e => e.AtletaId == atletaId)) continue;
                if (FuncaoTatica.Identificar(esquema, grade) is not { } pos) continue;
                r.Add(new Escalacao { PartidaId = partida.Id, ClubeId = clubeId, AtletaId = atletaId, Esquema = esquema, Grade = grade, Setor = pos.Setor, Lado = pos.Lado, Funcao = pos.Funcao });
            }
        }
        return new EscalacaoPelaPitch(r, tecnicos);
    }

    /// <summary>(clube, id do atleta na PitchAPI, nome) → o nosso atleta: pelo desempenho já ligado do jogo, senão pelo nome.</summary>
    async Task<Func<int, string?, string?, int?>> IdsDosAtletas(Partida partida, CancellationToken ct)
    {
        var porFonte = (await db.DesempenhosAvancados.AsNoTracking()
                .Where(d => d.PartidaId == partida.Id && d.Fonte == "PitchAPI" && d.AtletaId != null)
                .Select(d => new { d.JogadorFonteId, d.AtletaId }).ToListAsync(ct))
            .GroupBy(d => d.JogadorFonteId).ToDictionary(g => g.Key, g => g.First().AtletaId);
        var clubes = new[] { partida.MandanteId, partida.VisitanteId };
        var candidatos = (await db.Estatisticas.AsNoTracking()
                .Where(e => clubes.Contains(e.ClubeId) && e.Temporada == partida.Temporada)
                .Select(e => new { e.ClubeId, e.AtletaId, e.Atleta.Nome, e.Atleta.NomeCompleto }).ToListAsync(ct))
            .GroupBy(c => c.ClubeId)
            .ToDictionary(g => g.Key, g => g.Select(c => (c.AtletaId, c.Nome, c.NomeCompleto)).Distinct().ToList());
        return (clube, fonteId, nome) =>
            fonteId is not null && porFonte.TryGetValue(fonteId, out var id) ? id
            : nome is not null && candidatos.TryGetValue(clube, out var lista) ? LigarNomes.Ligar(nome, lista) : null;
    }

    async Task<string?> AcharNaLista(Partida partida, string liga, string chave, CancellationToken ct)
    {
        var lista = await Buscar($"/v1/leagues/{liga}/matches?season={Uri.EscapeDataString(PitchApi.Temporada(partida.CompeticaoId, partida.Temporada))}", chave, ct);
        if (lista is null) return null;
        var nomes = await db.Clubes.AsNoTracking().Where(c => c.Id == partida.MandanteId || c.Id == partida.VisitanteId).ToDictionaryAsync(c => c.Id, c => PitchApi.Nome(c.Nome), ct);
        foreach (var m in lista.Value.GetProperty("matches").EnumerateArray())
        {
            if (!DateTime.TryParse(Texto(m, "time_utc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var quando)
                || Math.Abs((quando - partida.Data).TotalHours) > 3) continue;
            if (PitchApi.Nome(Texto(m.GetProperty("home_team"), "name")) == nomes.GetValueOrDefault(partida.MandanteId)
                || PitchApi.Nome(Texto(m.GetProperty("away_team"), "name")) == nomes.GetValueOrDefault(partida.VisitanteId))
                return Texto(m, "id");
        }
        return null;
    }

    /// <summary>
    /// Titulares na grade da API-Football ("linha:coluna"): o goleiro é a linha 1; os demais, em ordem de pitch_x (do próprio gol
    /// para o ataque), são repartidos pelo esquema (4-2-3-1 = 4, 2, 3, 1); na linha, a coluna 1 é a esquerda (menor pitch_y).
    /// Sem esquema ou com titulares a mais ou a menos, ninguém ganha grade.
    /// </summary>
    public static List<(JsonElement Jogador, string? Grade)> Grade(JsonElement lado, string? esquema)
    {
        var titulares = lado.TryGetProperty("starters", out var s) && s.ValueKind == JsonValueKind.Array ? s.EnumerateArray().ToList() : [];
        var linhas = (esquema ?? "").Split('-').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        if (titulares.Count != 11 || linhas.Length < 2 || linhas.Any(n => n <= 0) || linhas.Sum() != 10)
            return titulares.Select(j => (j, (string?)null)).ToList();
        var ordem = titulares.OrderBy(j => Num(j, "pitch_x") ?? 0).ThenBy(j => Num(j, "pitch_y") ?? 0).ToList();
        var r = new List<(JsonElement, string?)> { (ordem[0], "1:1") };
        var i = 1;
        for (var l = 0; l < linhas.Length; l++)
        {
            var naLinha = ordem.Skip(i).Take(linhas[l]).OrderBy(j => Num(j, "pitch_y") ?? 0).ToList();
            for (var c = 0; c < naLinha.Count; c++) r.Add((naLinha[c], $"{l + 2}:{c + 1}"));
            i += linhas[l];
        }
        return r;
    }

    /// <summary>As três respostas da PitchAPI no formato dos detalhes da partida (o mesmo que a tela e o pós-jogo já leem).</summary>
    public static DetalhesDoProvedor Montar(JsonElement? escalacao, JsonElement? lances, JsonElement? jogadores, int casaId, int foraId,
        string casaNome, string foraNome, Func<int, string?, string?, int?> idDoAtleta)
    {
        // o id do time na PitchAPI → o nosso
        var times = new Dictionary<string, int>();
        if (escalacao is { } esc)
        {
            if (Texto(esc, "home_team", "id") is { } h) times[h] = casaId;
            if (Texto(esc, "away_team", "id") is { } a) times[a] = foraId;
        }

        var lados = new List<LadoDaPartida>();
        foreach (var (lado, clubeId, nome) in new[] { ("home", casaId, casaNome), ("away", foraId, foraNome) })
        {
            if (escalacao is not { } e || !e.TryGetProperty(lado, out var t) || t.ValueKind != JsonValueKind.Object) continue;
            var esquema = Texto(t, "formation");
            var titulares = Grade(t, esquema).Select(x =>
            {
                var ponto = FuncaoTatica.Coordenadas(esquema, x.Grade);
                return new JogadorNaPartida(idDoAtleta(clubeId, Texto(x.Jogador, "player_id"), Texto(x.Jogador, "name")), Texto(x.Jogador, "name") ?? "?",
                    FuncaoTatica.Identificar(esquema, x.Grade)?.Funcao, ponto?.X, ponto?.Y);
            }).ToList();
            var reservas = t.TryGetProperty("subs", out var subs) && subs.ValueKind == JsonValueKind.Array
                ? subs.EnumerateArray().Select(j => new JogadorNaPartida(idDoAtleta(clubeId, Texto(j, "player_id"), Texto(j, "name")), Texto(j, "name") ?? "?", null)).ToList()
                : [];
            lados.Add(new LadoDaPartida(clubeId, nome, esquema, null, Texto(t, "coach", "name"), titulares, reservas));
        }

        // números por atleta (para a nota do jogo) e quem deu assistência
        var numeros = new List<EstatisticaDoJogador>();
        var assistencias = new Dictionary<int, List<(string Nome, string? Fonte, int Qtd)>>();
        if (jogadores is { ValueKind: JsonValueKind.Array } js)
            foreach (var item in js.EnumerateArray())
            {
                if (!times.TryGetValue(Texto(item, "team_id") ?? "", out var clube)) continue;
                var v = ColetaPitch.Valores(item);
                int N(string k) => v.TryGetValue(k, out var x) ? (int)Math.Round(x.Valor) : 0;
                int T(string k) => v.TryGetValue(k, out var x) && x.Total is { } t ? (int)Math.Round(t) : 0;
                var nome = Texto(item, "player", "name");
                var fonte = Texto(item, "player", "id");
                if (N("assists") > 0 && nome is not null) (assistencias.TryGetValue(clube, out var l) ? l : assistencias[clube] = []).Add((nome, fonte, N("assists")));
                if (N("minutes_played") <= 0 || idDoAtleta(clube, fonte, nome) is not { } atletaId) continue;
                numeros.Add(new EstatisticaDoJogador(atletaId, clube, N("minutes_played"), null,
                    N("goals"), N("assists"), N("goals_conceded"), N("saves"), N("total_shots"), N("ShotsOnTarget"),
                    T("accurate_passes"), N("chances_created"), N("accurate_passes"), N("matchstats.headers.tackles"), N("shot_blocks"), N("interceptions"),
                    N("duel_won") + N("duel_lost"), N("duel_won"), T("dribbles_succeeded"), N("dribbles_succeeded"), N("fouls"), N("was_fouled"),
                    N("yellow_cards"), N("red_cards")));
            }

        var eventos = new List<EventoDaPartida>();
        var gols = new Dictionary<int, int>();
        if (lances is { } l2 && l2.TryGetProperty("events", out var lista) && lista.ValueKind == JsonValueKind.Array)
        {
            foreach (var ev in lista.EnumerateArray())
                if (Texto(ev, "event_type") == "goal" && !Logico(ev, "is_own_goal") && times.TryGetValue(Texto(ev, "team_id") ?? "", out var c)
                    && !(Texto(ev, "period") ?? "").Contains("Penalt", StringComparison.OrdinalIgnoreCase))
                    gols[c] = gols.GetValueOrDefault(c) + 1;
            foreach (var ev in lista.EnumerateArray().OrderBy(Periodo).ThenBy(e => Num(e, "minute") ?? 0).ThenBy(e => Num(e, "minute_added") ?? 0))
            {
                if (!times.TryGetValue(Texto(ev, "team_id") ?? "", out var clube)) continue;
                var disputa = (Texto(ev, "period") ?? "").Contains("Penalt", StringComparison.OrdinalIgnoreCase);
                var tipo = (Texto(ev, "event_type") ?? "").ToLowerInvariant() switch
                {
                    "goal" when disputa => "Pênalti convertido na disputa",
                    "missedpenalty" or "penaltymissed" when disputa => "Pênalti perdido na disputa",
                    "goal" when Logico(ev, "is_own_goal") => "Gol contra",
                    "goal" when Logico(ev, "is_penalty") => "Gol de pênalti",
                    "goal" => "Gol",
                    "missedpenalty" or "penaltymissed" => "Pênalti perdido",
                    "yellowcard" => "Cartão amarelo",
                    "redcard" or "yellowredcard" or "secondyellow" => "Cartão vermelho",
                    "substitution" => "Substituição",
                    "var" => "VAR",
                    _ => null,
                };
                if (tipo is null) continue;
                var jogador = Texto(ev, "player", "name");
                var jogadorId = idDoAtleta(clube, Texto(ev, "player", "id"), jogador);
                string? outro = null; int? outroId = null;
                if (tipo == "Substituição")
                {
                    outro = Texto(ev, "sub_in_player", "name");
                    outroId = idDoAtleta(clube, Texto(ev, "sub_in_player", "id"), outro);
                }
                // A PitchAPI não diz quem deu o passe: só quando o time fez 1 gol e 1 atleta (outro que não o autor) tem assistência
                else if (tipo is "Gol" && gols.GetValueOrDefault(clube) == 1 && assistencias.TryGetValue(clube, out var a)
                         && a.Count == 1 && a[0].Qtd == 1 && a[0].Nome != jogador)
                {
                    outro = a[0].Nome;
                    outroId = idDoAtleta(clube, a[0].Fonte, a[0].Nome);
                }
                var minuto = (int)(Num(ev, "minute") ?? 0);
                var acrescimo = (int)(Num(ev, "minute_added") ?? 0);
                eventos.Add(new EventoDaPartida(minuto, acrescimo > 0 ? acrescimo : null, clube, tipo, jogador, outro,
                    (Texto(ev, "event_type") ?? "").ToLowerInvariant() == "yellowredcard" ? "segundo amarelo" : null, jogadorId, outroId));
            }
        }
        return new DetalhesDoProvedor(lados, eventos, numeros);
    }

    /// <summary>A disputa de pênaltis vem com minuto próprio (1, 2, 3...): vai para o fim, depois do jogo e da prorrogação.</summary>
    static int Periodo(JsonElement e) => (Texto(e, "period") ?? "") switch
    {
        var p when p.Contains("Penalt", StringComparison.OrdinalIgnoreCase) => 3,
        var p when p.Contains("Extra", StringComparison.OrdinalIgnoreCase) => 2,
        _ => 1,
    };

    DateTime ultima = DateTime.MinValue;
    async Task<JsonElement?> Buscar(string caminho, string chave, CancellationToken ct)
    {
        var espera = ultima.AddMilliseconds(400) - DateTime.UtcNow;
        if (espera > TimeSpan.Zero) await Task.Delay(espera, ct);
        ultima = DateTime.UtcNow;
        using var pedido = new HttpRequestMessage(HttpMethod.Get, caminho);
        pedido.Headers.Add("X-API-KEY", chave);
        using var r = await http.SendAsync(pedido, ct);
        if (!r.IsSuccessStatusCode) return null;
        return (await r.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("data").Clone();
    }

    static JsonElement? No(JsonElement e, string[] caminho)
    {
        foreach (var p in caminho)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        return e;
    }
    static string? Texto(JsonElement e, params string[] caminho) => No(e, caminho) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
    static double? Num(JsonElement e, params string[] caminho) => No(e, caminho) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
    static bool Logico(JsonElement e, params string[] caminho) => No(e, caminho) is { ValueKind: JsonValueKind.True };
}
