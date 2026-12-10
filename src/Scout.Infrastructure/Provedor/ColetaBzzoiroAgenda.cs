using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scout.Domain;

namespace Scout.Infrastructure.Provedor;

public record ResultadoAgenda(int Criadas, int Placares, int Remarcadas, int SemClube, int Faltando);

/// <summary>
/// Item 9 do backlog (sair do Pro da API-Football): a agenda pela Bzzoiro. A PitchAPI só lista jogo encerrado; a Bzzoiro tem os
/// jogos marcados (com rodada), e é deles que dependem o "próximo jogo", o palpite e a prévia. Também traz o placar das copas,
/// que a PitchAPI não tem.
/// </summary>
public partial class ColetaBzzoiro
{
    /// <summary>Nossas competições (ids da API-Football) → ligas da Bzzoiro. O México tem Apertura e Clausura separados lá.</summary>
    public static readonly IReadOnlyDictionary<int, int[]> LigasDaAgenda = new Dictionary<int, int[]>
    {
        [71] = [9], [72] = [34], [73] = [35], [13] = [32], [11] = [33], [128] = [85], [239] = [80], [242] = [112],
        [94] = [2], [262] = [19, 20], [253] = [18], [307] = [17],
        // Europa (10/12/2026): Inglaterra, Itália, Espanha, França, Alemanha, Holanda, Turquia e Bélgica
        [39] = [1], [135] = [4], [140] = [3], [61] = [6], [78] = [5], [88] = [10], [203] = [11], [144] = [14],
    };
    /// <summary>Nomes da Bzzoiro que não lembram o nosso (nome sem acento e pontuação, como em <see cref="PitchApi.Nome"/>).</summary>
    static readonly Dictionary<string, string> Apelidos = new()
    {
        ["athletico"] = "atleticoparanaense", ["athleticopr"] = "atleticoparanaense",
        ["altaawoun"] = "altaawon", ["alqadsiah"] = "alqadisiyahfc", ["alhazem"] = "alhazm", ["gimnasiayesgrima"] = "gimnasialp",
    };

    // Sem par na Bzzoiro: Série C (75), Rússia (235), Ucrânia (333), Emirados (301) e Catar (305).

    /// <summary>
    /// Jogos da Bzzoiro de <paramref name="diasAtras"/> dias atrás até <paramref name="diasFrente"/> à frente, ligados aos nossos pelo
    /// confronto (mandante e visitante pelo nome). Preenche o placar do jogo encerrado que ficou sem resultado. Com
    /// <paramref name="semPro"/> (SCOUT_SEM_PRO=1), também cria o jogo que falta (id negativo) e acerta a data do remarcado; com o Pro
    /// ativo, quem manda na agenda é ele, e isto só conta e mostra o que faltaria.
    /// </summary>
    public async Task<ResultadoAgenda> ColetarAgenda(int competicaoId, int temporada, int diasAtras, int diasFrente, bool semPro, CancellationToken ct)
    {
        var chave = config["BZZOIRO_KEY"];
        if (string.IsNullOrWhiteSpace(chave) || !LigasDaAgenda.TryGetValue(competicaoId, out var ligas)) return new(0, 0, 0, 0, 0);

        var partidas = await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada).ToListAsync(ct);
        var nomes = await db.Clubes.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        // Os clubes que já jogaram esta competição (nesta temporada ou na anterior: o promovido de 2027 jogou a Série B de 2026 não
        // conta, mas aparece aqui assim que tiver 1 jogo; até lá, fica "sem clube")
        var daLiga = (await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada >= temporada - 1)
                .Select(p => new[] { p.MandanteId, p.VisitanteId }).ToListAsync(ct))
            .SelectMany(x => x).Distinct().Where(nomes.ContainsKey)
            .ToDictionary(id => id, id => (Nome: nomes[id], Curto: (string?)null));
        var ligacao = new Dictionary<int, int?>();
        async Task<int?> Clube(int? idBz, string? nomeBz)
        {
            if (idBz is not { } id) return null;
            if (ligacao.TryGetValue(id, out var c)) return c;
            var nome = nomeBz ?? "";
            var iguais = daLiga.Keys.Where(k => MesmoClube(nomes[k], nome, null)).ToList();
            // a v2 não manda o nome curto no evento: só busca o do time quando o nome inteiro não liga ("Atlético Mineiro")
            if (iguais.Count != 1 && await NomeCurto(id, chave, ct) is { } curto)
                iguais = daLiga.Keys.Where(k => MesmoClube(nomes[k], nome, curto)).ToList();
            var par = iguais.Count == 1 ? iguais[0] : MelhorPar(nome, daLiga);
            if (par is null && Apelidos.TryGetValue(PitchApi.Nome(nome), out var nosso))
                par = daLiga.Keys.Where(k => PitchApi.Nome(nomes[k]) == nosso).Cast<int?>().SingleOrDefault();
            if (par is null) log.LogInformation("  sem par na nossa base: {Time} ({Iguais} parecidos)", nome, iguais.Count);
            return ligacao[id] = par;
        }
        var proximoId = Math.Min(0, await db.Partidas.MinAsync(p => (int?)p.Id, ct) ?? 0) - 1;

        int criadas = 0, placares = 0, remarcadas = 0, semClube = 0, faltando = 0;
        var de = DateTime.UtcNow.AddDays(-diasAtras).ToString("yyyy-MM-dd");
        var ate = DateTime.UtcNow.AddDays(diasFrente).ToString("yyyy-MM-dd");
        foreach (var liga in ligas)
        {
            // a v2 manda só o id da temporada: o ano vem da temporada atual da liga (outra temporada fica de fora)
            var anos = await Buscar($"/api/v2/leagues/{liga}/", chave, ct) is { } dados && dados.TryGetProperty("current_season", out var atual)
                && Int(atual, "id") is { } idAtual && Int(atual, "year") is { } anoAtual
                ? new Dictionary<int, int> { [idAtual] = anoAtual } : [];
            foreach (var ev in await TodasAsPaginas($"/api/v2/events/?league={liga}&date_from={de}&date_to={ate}", chave, ct))
            {
                var jogo = LerJogo(ev, anos);
                // a temporada da Bzzoiro tem o ano em que começa (2026 = "26/27"), como a nossa
                if (jogo is null || jogo.Temporada is { } t && t != temporada) continue;
                var casa = await Clube(Int(ev, "home_team_id"), Texto(ev, "home_team"));
                var fora = await Clube(Int(ev, "away_team_id"), Texto(ev, "away_team"));
                if (casa is null || fora is null) { semClube++; continue; }

                var partida = ColetaPitch.MesmoConfronto(partidas, casa.Value, fora.Value, jogo.Quando);
                if (partida is null)
                {
                    if (jogo.Status is "CANC" or "PST") continue;
                    if (!semPro)
                    {
                        if (faltando++ < 5) log.LogInformation("  faltaria: {Data:dd/MM HH:mm} {Casa} x {Fora}", jogo.Quando, nomes[casa.Value], nomes[fora.Value]);
                        continue;
                    }
                    partida = db.Partidas.Add(new Partida
                    {
                        Id = proximoId--, CompeticaoId = competicaoId, Temporada = temporada, Data = jogo.Quando, Rodada = jogo.Rodada,
                        MandanteId = casa.Value, VisitanteId = fora.Value, Status = jogo.Status,
                        GolsMandante = jogo.GolsCasa, GolsVisitante = jogo.GolsFora, BzzoiroId = Int(ev, "id"),
                        // escalação, treinador e disputa não vêm daqui: marcado como feito para o Importador não buscar no Pro
                        EscalacoesImportadas = true, TreinadoresImportados = true, DisputaImportada = true,
                    }).Entity;
                    partidas.Add(partida);
                    criadas++;
                    continue;
                }
                partida.BzzoiroId ??= Int(ev, "id");
                if (jogo.Encerrado && jogo.GolsCasa is not null && jogo.GolsFora is not null && (!partida.Encerrada || partida.GolsMandante is null))
                {
                    log.LogInformation("  placar pela Bzzoiro: {Id} {Data:dd/MM} {Casa} {GC} x {GF} {Fora} (estava {Status})",
                        partida.Id, partida.Data, nomes[partida.MandanteId], jogo.GolsCasa, jogo.GolsFora, nomes[partida.VisitanteId], partida.Status);
                    partida.Status = jogo.Status;
                    partida.GolsMandante = jogo.GolsCasa;
                    partida.GolsVisitante = jogo.GolsFora;
                    placares++;
                }
                else if (semPro && !partida.Encerrada && (Math.Abs((partida.Data - jogo.Quando).TotalMinutes) >= 1 || partida.Status != jogo.Status))
                {
                    partida.Data = jogo.Quando;
                    partida.Status = jogo.Status;
                    remarcadas++;
                }
            }
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("Bzzoiro agenda {Competicao}/{Temporada}: {Criadas} criados, {Placares} placares, {Remarcadas} remarcados, {SemClube} sem clube ligado, {Faltando} que faltam na base (sem criar)",
            competicaoId, temporada, criadas, placares, remarcadas, semClube, faltando);
        return new(criadas, placares, remarcadas, semClube, faltando);
    }

    public record JogoDaAgenda(DateTime Quando, string Status, int? GolsCasa, int? GolsFora, string? Rodada, int? Temporada)
    {
        public bool Encerrado => Status is "FT" or "AET" or "PEN";
    }

    /// <summary>
    /// Um evento da Bzzoiro no formato da nossa partida: status como o da API-Football (NS, FT, AET, PEN, PST, CANC; em andamento
    /// vira "LIVE"), rodada "Regular Season - N" nas ligas (o mesmo texto do Pro) ou o nome da fase nas copas.
    /// </summary>
    public static JogoDaAgenda? LerJogo(JsonElement ev, IReadOnlyDictionary<int, int>? anoDaTemporada = null)
    {
        if (!DateTime.TryParse(Texto(ev, "event_date"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var quando)) return null;
        var status = (Texto(ev, "status") ?? "").ToLowerInvariant() switch
        {
            "finished" => Tem(ev, "penalty_shootout") ? "PEN" : Tem(ev, "extra_time_score") ? "AET" : "FT",
            "notstarted" => "NS",
            "postponed" => "PST",
            "cancelled" or "canceled" => "CANC",
            "inprogress" or "live" or "halftime" => "LIVE",
            _ => "NS",
        };
        var fase = Texto(ev, "round_name");
        var rodada = !string.IsNullOrWhiteSpace(fase) ? fase : Int(ev, "round_number") is { } n ? $"Regular Season - {n}" : null;
        // v1: "season": {"year": 2026}; v2: "season_id", com o ano pela temporada atual da liga (id desconhecido = outra temporada: 0)
        int? temporada = ev.TryGetProperty("season", out var s) && s.ValueKind == JsonValueKind.Object ? Int(s, "year")
            : Int(ev, "season_id") is { } sid && anoDaTemporada is { Count: > 0 } ? anoDaTemporada.GetValueOrDefault(sid) : null;
        var encerrado = status is "FT" or "AET" or "PEN";
        return new JogoDaAgenda(quando, status, encerrado ? Int(ev, "home_score") : null, encerrado ? Int(ev, "away_score") : null, rodada, temporada);
    }

    static bool Tem(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
}
