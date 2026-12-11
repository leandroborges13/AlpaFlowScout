using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Scout.Application.Consultas;
using Scout.Domain;
using Scout.Infrastructure.Dados;

namespace Scout.Infrastructure.Provedor;

public record ResultadoColetaPitch(int Jogos, int Atletas, int Ligados, int SemPar);

/// <summary>
/// Desempenho avançado dos atletas jogo a jogo pela PitchAPI (grátis): /v1/matches/{id}/players e /advanced/players, 2 consultas
/// por jogo. Liga o jogo da PitchAPI ao nosso pela data e pelo nome dos times, e o atleta pelo nome entre os do clube
/// (<see cref="LigarNomes"/>). Jogo já coletado não é buscado de novo. A PitchAPI não publica cota: vai devagar e para no 429.
/// </summary>
public partial class ColetaPitch(HttpClient http, ScoutDbContext db, IConfiguration config, ILogger<ColetaPitch> log, DetalhesPelaPitch detalhes)
{
    const int IntervaloMs = 800;

    public async Task<ResultadoColetaPitch> Coletar(int competicaoId, int temporada, int maxJogos, CancellationToken ct)
    {
        var chave = config["PITCHAPI_KEY"];
        if (string.IsNullOrWhiteSpace(chave) || !PitchApi.Ligas.TryGetValue(competicaoId, out var liga)) return new(0, 0, 0, 0);

        var lista = await Buscar($"/v1/leagues/{liga}/matches?season={Uri.EscapeDataString(PitchApi.Temporada(competicaoId, temporada))}", chave, ct);
        if (lista is null) return new(0, 0, 0, 0);
        var partidas = await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada).ToListAsync(ct);
        var clubes = await db.Clubes.ToDictionaryAsync(c => c.Id, c => PitchApi.Nome(c.Nome), ct);

        int jogos = 0, atletas = 0, ligados = 0, semPar = 0, semDados = 0;
        var finalizados = lista.Value.GetProperty("matches").EnumerateArray()
            .Where(m => Texto(m, "status") == "finished")
            .OrderByDescending(m => Texto(m, "time_utc"));
        foreach (var m in finalizados)
        {
            if (jogos >= maxJogos) break;
            // o jogo que a coleta de jogos já ligou pelo id da PitchAPI (nome do time diferente do nosso: "Al Wahda" x "Al Wahda FC")
            var partida = partidas.FirstOrDefault(p => p.PitchId == Texto(m, "id")) ?? Achar(m, partidas, clubes);
            if (partida is null) { semPar++; continue; }
            if (partida.PitchImportada || !partida.Encerrada) continue;

            var id = Texto(m, "id")!;
            var basico = await Buscar($"/v1/matches/{id}/players", chave, ct);
            if (basico is null)
            {
                if (naoAchou) { semDados++; continue; } // a PitchAPI não tem este jogo: segue para o próximo
                break; // freio (429) ou falha: continua amanhã
            }
            var avancado = await Buscar($"/v1/matches/{id}/advanced/players", chave, ct);
            if (avancado is null)
            {
                if (!naoAchou) break;
                avancado = SemAvancado; // sem a parte avançada (xT, VAEP...): grava o básico do jogo
            }

            // cartões só vêm nos lances (o /players não tem): sem os lances, o jogo é gravado sem cartão
            var lances = await Buscar($"/v1/matches/{id}/events", chave, ct);

            var times = new Dictionary<string, int>
            {
                [Texto(m, "home_team", "id") ?? "casa"] = partida.MandanteId,
                [Texto(m, "away_team", "id") ?? "fora"] = partida.VisitanteId,
            };
            var (n, l) = await Gravar(partida, basico.Value, avancado.Value, times, Cartoes(lances), GolsDePenalti(lances), ct);
            partida.PitchId = id;
            partida.PitchImportada = true;
            await db.SaveChangesAsync(ct);
            jogos++; atletas += n; ligados += l;
            if (jogos % 20 == 0) log.LogInformation("  PitchAPI: {Jogos} jogos, {Ligados}/{Atletas} atletas ligados", jogos, ligados, atletas);
        }
        log.LogInformation("PitchAPI {Competicao}/{Temporada}: {Jogos} jogos novos, {Ligados}/{Atletas} atletas ligados, {SemPar} jogos sem par na nossa base, {SemDados} sem dados na PitchAPI",
            competicaoId, temporada, jogos, ligados, atletas, semPar, semDados);
        return new(jogos, atletas, ligados, semPar);
    }

    /// <summary>
    /// Métricas de time jogo a jogo (/v1/matches/{id}/advanced, 1 consulta por jogo): pressão, recuperações altas, contrapressão,
    /// altura da defesa, field tilt e estilo de ataque (<see cref="EstiloNoJogo"/>). Separada da coleta dos atletas para trazer
    /// também os jogos que já tinham sido coletados antes desta tabela existir.
    /// </summary>
    public async Task<int> ColetarEstilos(int competicaoId, int temporada, int maxJogos, CancellationToken ct)
    {
        var chave = config["PITCHAPI_KEY"];
        if (string.IsNullOrWhiteSpace(chave) || !PitchApi.Ligas.TryGetValue(competicaoId, out var liga)) return 0;
        var lista = await Buscar($"/v1/leagues/{liga}/matches?season={Uri.EscapeDataString(PitchApi.Temporada(competicaoId, temporada))}", chave, ct);
        if (lista is null) return 0;
        var partidas = await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada).ToListAsync(ct);
        var clubes = await db.Clubes.ToDictionaryAsync(c => c.Id, c => PitchApi.Nome(c.Nome), ct);
        var feitos = (await db.EstilosNoJogo.Where(e => e.Fonte == "PitchAPI").Select(e => e.PartidaId).Distinct().ToListAsync(ct)).ToHashSet();

        int jogos = 0;
        foreach (var m in lista.Value.GetProperty("matches").EnumerateArray()
                     .Where(m => Texto(m, "status") == "finished").OrderByDescending(m => Texto(m, "time_utc")))
        {
            if (jogos >= maxJogos) break;
            var partida = Achar(m, partidas, clubes);
            if (partida is null || !partida.Encerrada || feitos.Contains(partida.Id)) continue;
            var id = Texto(m, "id")!;
            var adv = await Buscar($"/v1/matches/{id}/advanced", chave, ct);
            if (adv is null)
            {
                if (naoAchou) continue; // a PitchAPI não tem este jogo
                break; // freio (429) ou falha: continua amanhã
            }
            var times = new Dictionary<string, int>
            {
                [Texto(m, "home_team", "id") ?? "casa"] = partida.MandanteId,
                [Texto(m, "away_team", "id") ?? "fora"] = partida.VisitanteId,
            };
            foreach (var t in adv.Value.GetProperty("teams").EnumerateArray())
            {
                if (!times.TryGetValue(Texto(t, "team", "id") ?? "", out var clubeId)) continue;
                db.EstilosNoJogo.Add(LerEstilo(t, partida.Id, clubeId));
            }
            partida.PitchId ??= id;
            await db.SaveChangesAsync(ct);
            jogos++;
        }
        log.LogInformation("PitchAPI estilos {Competicao}/{Temporada}: {Jogos} jogos novos", competicaoId, temporada, jogos);
        return jogos;
    }

    /// <summary>Um time do /advanced da PitchAPI como <see cref="EstiloNoJogo"/>.</summary>
    public static EstiloNoJogo LerEstilo(JsonElement t, int partidaId, int clubeId) => new()
    {
        PartidaId = partidaId, ClubeId = clubeId, Fonte = "PitchAPI",
        Posse = Num(t, "territory", "possession_pct"), FieldTilt = Num(t, "territory", "field_tilt"),
        Ppda = Num(t, "defending", "ppda"), RecuperacoesAltas = (int)(Num(t, "defending", "high_turnovers") ?? 0),
        RecuperacoesEm5s = (int)(Num(t, "defending", "counterpress_regains_5s") ?? 0), AlturaDefesa = Num(t, "defending", "avg_defensive_action_x"),
        AtaquesDiretos = (int)(Num(t, "tempo", "direct_attacks") ?? 0), AtaquesConstruidos = (int)(Num(t, "tempo", "buildup_attacks") ?? 0),
        PassesProgressivos = (int)(Num(t, "passing", "progressive_passes") ?? 0),
        EntradasTercoFinal = (int)(Num(t, "territory", "final_third_entries") ?? 0), EntradasArea = (int)(Num(t, "territory", "box_entries") ?? 0),
        Xt = Num(t, "possession_value", "xt_total"),
        Bruto = t.GetRawText(),
    };

    /// <summary>O nosso jogo com horário até 3 h do da PitchAPI e o mandante ou o visitante com o mesmo nome.</summary>
    static Partida? Achar(JsonElement m, List<Partida> partidas, Dictionary<int, string> clubes)
    {
        if (!DateTime.TryParse(Texto(m, "time_utc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var quando)) return null;
        var casa = PitchApi.Nome(Texto(m, "home_team", "name"));
        var fora = PitchApi.Nome(Texto(m, "away_team", "name"));
        return partidas.FirstOrDefault(p => Math.Abs((p.Data - quando).TotalHours) <= 3
            && (clubes.GetValueOrDefault(p.MandanteId) == casa || clubes.GetValueOrDefault(p.VisitanteId) == fora));
    }

    /// <summary>
    /// Cartões (e gols de pênalti) dos jogos coletados antes de a coleta buscar os lances (01/12/2026 e 11/12/2026): uma consulta
    /// (/events) por jogo, só onde o desempenho ainda não tem "penalty_goals" no Bruto.
    /// </summary>
    public async Task<int> ColetarCartoes(int competicaoId, int temporada, int maxJogos, CancellationToken ct)
    {
        var chave = config["PITCHAPI_KEY"];
        if (string.IsNullOrWhiteSpace(chave)) return 0;
        var semCartao = await db.DesempenhosAvancados
            .Where(d => d.Fonte == "PitchAPI" && db.Partidas.Any(p => p.Id == d.PartidaId && p.CompeticaoId == competicaoId && p.Temporada == temporada))
            .ToListAsync(ct);
        var pitchIds = await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada && p.PitchId != null)
            .ToDictionaryAsync(p => p.Id, p => p.PitchId!, ct);
        var datas = await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada).ToDictionaryAsync(p => p.Id, p => p.Data, ct);
        // sem "penalty_goals" (11/12/2026) também refaz: o gol de pênalti vem dos mesmos lances; os mais recentes primeiro
        var porJogo = semCartao.Where(d => !d.Bruto.Contains("\"penalty_goals\"")).GroupBy(d => d.PartidaId)
            .OrderByDescending(g => datas.GetValueOrDefault(g.Key)).ToList();
        int jogos = 0;
        foreach (var g in porJogo)
        {
            if (jogos >= maxJogos || !pitchIds.TryGetValue(g.Key, out var id)) continue;
            var lances = await Buscar($"/v1/matches/{id}/events", chave, ct);
            var cartoes = Cartoes(lances);
            if (cartoes is null) { if (naoAchou) continue; break; }
            var penaltis = GolsDePenalti(lances);
            foreach (var d in g)
            {
                var bruto = JsonNode.Parse(d.Bruto) as JsonObject ?? new JsonObject();
                bruto["cards"] = DosLances(cartoes, penaltis, d.JogadorFonteId);
                d.Bruto = bruto.ToJsonString();
            }
            await db.SaveChangesAsync(ct);
            jogos++;
        }
        log.LogInformation("PitchAPI cartões {Competicao}/{Temporada}: {Jogos} jogos", competicaoId, temporada, jogos);
        return jogos;
    }

    /// <summary>
    /// Cartões de cada jogador (id da PitchAPI) pelos lances do jogo: o segundo amarelo conta como vermelho, como no Pro.
    /// Nulo quando não vieram os lances (não dá para dizer que foram zero).
    /// </summary>
    public static Dictionary<string, (int Amarelos, int Vermelhos)>? Cartoes(JsonElement? lances)
    {
        if (lances is not { } l || !l.TryGetProperty("events", out var lista) || lista.ValueKind != JsonValueKind.Array) return null;
        var r = new Dictionary<string, (int Amarelos, int Vermelhos)>();
        foreach (var ev in lista.EnumerateArray())
        {
            if ((Texto(ev, "period") ?? "").Contains("Penalt", StringComparison.OrdinalIgnoreCase)) continue;
            var tipo = (Texto(ev, "event_type") ?? "").ToLowerInvariant();
            if (Texto(ev, "player", "id") is not { } pid) continue;
            var (a, v) = r.GetValueOrDefault(pid);
            if (tipo == "yellowcard") r[pid] = (a + 1, v);
            else if (tipo is "redcard" or "yellowredcard" or "secondyellow") r[pid] = (a, v + 1);
        }
        return r;
    }

    /// <summary>
    /// Gol de pênalti de cada jogador (id da PitchAPI) pelos lances ("is_penalty"), sem a disputa por pênaltis nem gol contra:
    /// o /players só dá o gol junto (backlog item 9). Nulo quando não vieram os lances.
    /// </summary>
    public static Dictionary<string, int>? GolsDePenalti(JsonElement? lances)
    {
        if (lances is not { } l || !l.TryGetProperty("events", out var lista) || lista.ValueKind != JsonValueKind.Array) return null;
        var r = new Dictionary<string, int>();
        foreach (var ev in lista.EnumerateArray())
        {
            if ((Texto(ev, "period") ?? "").Contains("Penalt", StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(Texto(ev, "event_type"), "goal", StringComparison.OrdinalIgnoreCase)) continue;
            if (!Verdade(ev, "is_penalty") || Verdade(ev, "is_own_goal")) continue;
            if (Texto(ev, "player", "id") is { } pid) r[pid] = r.GetValueOrDefault(pid) + 1;
        }
        return r;
    }

    static bool Verdade(JsonElement e, string campo) => e.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>O "cards" do Bruto: cartões e gols de pênalti do jogador no jogo (sem os lances, nulo).</summary>
    static JsonObject? DosLances(Dictionary<string, (int Amarelos, int Vermelhos)>? cartoes, Dictionary<string, int>? penaltis, string pid) =>
        cartoes is null ? null : new JsonObject
        {
            ["yellow"] = cartoes.GetValueOrDefault(pid).Amarelos,
            ["red"] = cartoes.GetValueOrDefault(pid).Vermelhos,
            ["penalty_goals"] = penaltis?.GetValueOrDefault(pid) ?? 0,
        };

    async Task<(int Atletas, int Ligados)> Gravar(Partida partida, JsonElement basico, JsonElement avancado, Dictionary<string, int> times,
        Dictionary<string, (int Amarelos, int Vermelhos)>? cartoes, Dictionary<string, int>? penaltis, CancellationToken ct)
    {
        var avancados = avancado.GetProperty("players").EnumerateArray()
            .Where(a => Texto(a, "player", "id") is not null)
            .ToDictionary(a => Texto(a, "player", "id")!);
        // Candidatos: quem tem estatística pelo clube na temporada (qualquer competição) e quem foi escalado neste jogo
        var clubeIds = times.Values.ToList();
        var candidatos = (await db.Estatisticas
                .Where(e => clubeIds.Contains(e.ClubeId) && e.Temporada == partida.Temporada)
                .Select(e => new { e.ClubeId, e.AtletaId, e.Atleta.Nome, e.Atleta.NomeCompleto }).ToListAsync(ct))
            .Concat(await db.Escalacoes.Where(e => e.PartidaId == partida.Id)
                .Join(db.Atletas, e => e.AtletaId, a => a.Id, (e, a) => new { e.ClubeId, e.AtletaId, a.Nome, a.NomeCompleto }).ToListAsync(ct))
            .GroupBy(c => c.ClubeId)
            .ToDictionary(g => g.Key, g => g.Select(c => (c.AtletaId, c.Nome, c.NomeCompleto)).Distinct().ToList());

        await db.DesempenhosAvancados.Where(d => d.PartidaId == partida.Id && d.Fonte == "PitchAPI").ExecuteDeleteAsync(ct);
        int n = 0, ligados = 0;
        foreach (var item in basico.EnumerateArray())
        {
            var pid = Texto(item, "player", "id");
            if (pid is null || !times.TryGetValue(Texto(item, "team_id") ?? "", out var clubeId)) continue;
            var s = Valores(item);
            var minutos = Inteiro(s, "minutes_played");
            if (minutos <= 0) continue; // reserva que não entrou
            avancados.TryGetValue(pid, out var adv);
            var nome = Texto(item, "player", "name") ?? "?";
            var atletaId = candidatos.TryGetValue(clubeId, out var lista) ? LigarNomes.Ligar(nome, lista) : null;
            var d = new DesempenhoAvancado
            {
                PartidaId = partida.Id, ClubeId = clubeId, AtletaId = atletaId, Fonte = "PitchAPI", JogadorFonteId = pid, Nome = nome, Minutos = minutos,
                Nota = Numero(s, "rating_title"), Gols = Inteiro(s, "goals"), Assistencias = Inteiro(s, "assists"),
                Xg = Numero(s, "expected_goals"), Xa = Numero(s, "expected_assists"),
                Finalizacoes = Inteiro(s, "total_shots"), FinalizacoesNoAlvo = Inteiro(s, "ShotsOnTarget"),
                Toques = Inteiro(s, "touches"), ToquesNaArea = Inteiro(s, "touches_opp_box"),
                Passes = Total(s, "accurate_passes"), PassesCertos = Inteiro(s, "accurate_passes"),
                PassesTercoFinal = Inteiro(s, "passes_into_final_third"),
                BolasLongas = Total(s, "long_balls_accurate"), BolasLongasCertas = Inteiro(s, "long_balls_accurate"),
                Cruzamentos = Total(s, "accurate_crosses"), CruzamentosCertos = Inteiro(s, "accurate_crosses"),
                ChancesCriadas = Inteiro(s, "chances_created"),
                Dribles = Total(s, "dribbles_succeeded"), DriblesCertos = Inteiro(s, "dribbles_succeeded"),
                Desarmes = Inteiro(s, "matchstats.headers.tackles"), Interceptacoes = Inteiro(s, "interceptions"),
                Recuperacoes = Inteiro(s, "recoveries"), Cortes = Inteiro(s, "clearances"),
                DuelosGanhos = Inteiro(s, "duel_won"), DuelosPerdidos = Inteiro(s, "duel_lost"),
                Aereos = Total(s, "aerials_won"), AereosGanhos = Inteiro(s, "aerials_won"),
                FaltasCometidas = Inteiro(s, "fouls"), FaltasSofridas = Inteiro(s, "was_fouled"), PerdasDePosse = Inteiro(s, "dispossessed"),
                Defesas = Inteiro(s, "saves"), GolsEvitados = Numero(s, "goals_prevented"),
                Bruto = new JsonObject
                {
                    ["players"] = JsonNode.Parse(item.GetRawText()),
                    ["advanced"] = adv.ValueKind == JsonValueKind.Object ? JsonNode.Parse(adv.GetRawText()) : null,
                    ["cards"] = DosLances(cartoes, penaltis, pid),
                }.ToJsonString(),
            };
            if (adv.ValueKind == JsonValueKind.Object)
            {
                d.PassesProgressivos = (int)(Num(adv, "passing", "progressive_passes") ?? 0);
                d.PassesNaArea = (int)(Num(adv, "passing", "passes_into_box") ?? 0);
                d.ConducoesProgressivas = (int)(Num(adv, "carrying", "progressive_carries") ?? 0);
                d.ConducoesTercoFinal = (int)(Num(adv, "carrying", "carries_into_final_third") ?? 0);
                d.Sca = (int)(Num(adv, "creation", "sca") ?? 0);
                d.Gca = (int)(Num(adv, "creation", "gca") ?? 0);
                d.XgChain = Num(adv, "creation", "xg_chain");
                d.Xt = Num(adv, "possession_value", "xt_total");
                d.Vaep = Num(adv, "possession_value", "vaep_total");
            }
            db.DesempenhosAvancados.Add(d);
            n++;
            if (atletaId is not null) ligados++;
        }
        return (n, ligados);
    }

    /// <summary>Os blocos de /players (top_stats, attack, defense, duels...) achatados: chave → (valor, total).</summary>
    public static Dictionary<string, (double Valor, double? Total)> Valores(JsonElement item)
    {
        var r = new Dictionary<string, (double, double?)>();
        if (!item.TryGetProperty("stats", out var grupos) || grupos.ValueKind != JsonValueKind.Array) return r;
        foreach (var g in grupos.EnumerateArray())
        {
            if (!g.TryGetProperty("stats", out var stats) || stats.ValueKind != JsonValueKind.Object) continue;
            foreach (var p in stats.EnumerateObject())
            {
                var chave = Texto(p.Value, "key");
                if (string.IsNullOrEmpty(chave) || r.ContainsKey(chave) || !p.Value.TryGetProperty("stat", out var st)) continue;
                if (Num(st, "value") is not { } v) continue;
                r[chave] = (v, Num(st, "total"));
            }
        }
        return r;
    }

    static int Inteiro(Dictionary<string, (double Valor, double? Total)> s, string k) => s.TryGetValue(k, out var v) ? (int)Math.Round(v.Valor) : 0;
    static double? Numero(Dictionary<string, (double Valor, double? Total)> s, string k) => s.TryGetValue(k, out var v) ? v.Valor : null;
    static int Total(Dictionary<string, (double Valor, double? Total)> s, string k) => s.TryGetValue(k, out var v) && v.Total is { } t ? (int)Math.Round(t) : 0;

    DateTime ultima = DateTime.MinValue;
    /// <summary>A última busca deu 404: a PitchAPI não tem aquele jogo (comum em liga menor). Não é freio: a coleta segue.</summary>
    bool naoAchou;
    static readonly JsonElement SemAvancado = JsonDocument.Parse("{\"players\":[]}").RootElement.Clone();

    /// <summary>GET com intervalo entre chamadas; nulo no 429 (freio), em falha ou no 404 (com <see cref="naoAchou"/>).</summary>
    async Task<JsonElement?> Buscar(string caminho, string chave, CancellationToken ct)
    {
        naoAchou = false;
        var espera = ultima.AddMilliseconds(IntervaloMs) - DateTime.UtcNow;
        if (espera > TimeSpan.Zero) await Task.Delay(espera, ct);
        ultima = DateTime.UtcNow;
        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, caminho);
            pedido.Headers.Add("X-API-KEY", chave);
            using var r = await http.SendAsync(pedido, ct);
            if (r.StatusCode == HttpStatusCode.TooManyRequests) { log.LogWarning("PitchAPI pediu para esperar (429) em {Caminho}", caminho); return null; }
            if (r.StatusCode == HttpStatusCode.NotFound) { naoAchou = true; log.LogInformation("PitchAPI sem dados em {Caminho} (404): pulando", caminho); return null; }
            r.EnsureSuccessStatusCode();
            return (await r.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("data").Clone();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "PitchAPI falhou em {Caminho}", caminho);
            return null;
        }
    }

    static JsonElement? No(JsonElement e, string[] caminho)
    {
        foreach (var p in caminho)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        return e;
    }
    static string? Texto(JsonElement e, params string[] caminho) => No(e, caminho) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
    static double? Num(JsonElement e, params string[] caminho) => No(e, caminho) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
}
