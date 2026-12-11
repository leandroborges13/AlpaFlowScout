using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Scout.Application.Consultas;
using Scout.Infrastructure.Dados;

namespace Scout.Infrastructure.Provedor;

public record ResultadoNascimentos(int Clubes, int ClubesLigados, int SemData, int Preenchidos, int Duvidosos);

/// <summary>
/// Bzzoiro Sports Data (sports.bzzoiro.com, grátis, chave em BZZOIRO_KEY, header "Authorization: Token ..."). Cobre o que a
/// PitchAPI não tem: copas, elencos e data de nascimento (backlog itens 9 e 11). Primeiro uso: completar a data de nascimento de
/// quem o provedor principal deixou sem (sem data, o atleta fica fora das análises pela regra dos 18 anos).
/// Os ids são outros: o clube é ligado pelo nome e o atleta pelo nome entre os do clube (<see cref="LigarNomes"/>).
/// </summary>
public partial class ColetaBzzoiro(HttpClient http, ScoutDbContext db, IConfiguration config, ILogger<ColetaBzzoiro> log)
{
    public const string Fonte = "Bzzoiro (sports.bzzoiro.com)";
    /// <summary>Série A, Série B, Copa do Brasil, Libertadores e Sul-Americana na Bzzoiro.</summary>
    static readonly int[] Ligas = [9, 34, 35, 32, 33];

    public async Task<ResultadoNascimentos> PreencherNascimentos(int temporada, CancellationToken ct)
    {
        var chave = config["BZZOIRO_KEY"];
        if (string.IsNullOrWhiteSpace(chave)) return new(0, 0, 0, 0, 0);

        // Quem está sem data, por clube (estatística na temporada)
        var semData = (await db.Estatisticas.AsNoTracking()
                .Where(e => e.Temporada == temporada && e.Atleta.Nascimento == null)
                .Select(e => new { e.ClubeId, Clube = e.Clube.Nome, e.AtletaId, e.Atleta.Nome, e.Atleta.NomeCompleto })
                .ToListAsync(ct))
            .GroupBy(x => (x.ClubeId, x.Clube))
            .ToDictionary(g => g.Key, g => g.Select(x => (x.AtletaId, x.Nome, x.NomeCompleto)).Distinct().ToList());
        if (semData.Count == 0) return new(0, 0, 0, 0, 0);

        // Os times da Bzzoiro vêm dos jogos dos últimos 60 dias das nossas competições
        var times = new Dictionary<int, (string Nome, string? Curto)>();
        var de = DateTime.UtcNow.AddDays(-60).ToString("yyyy-MM-dd");
        var ate = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
        foreach (var liga in Ligas)
            foreach (var ev in await TodasAsPaginas($"/api/v2/events/?league={liga}&date_from={de}&date_to={ate}", chave, ct))
                foreach (var (id, nome) in TimesDoEvento(ev)) times[id] = (nome, null);

        int ligados = 0, preenchidos = 0, duvidosos = 0;
        foreach (var ((clubeId, clube), candidatos) in semData)
        {
            var bz = times.Where(t => MesmoClube(clube, t.Value.Nome, t.Value.Curto)).Select(t => t.Key).ToList();
            if (bz.Count != 1 && times.Values.Any(t => t.Curto is null))
            {
                await CompletarCurtos(times, chave, ct);
                bz = times.Where(t => MesmoClube(clube, t.Value.Nome, t.Value.Curto)).Select(t => t.Key).ToList();
            }
            if (bz.Count != 1) continue;
            ligados++;
            var elenco = await TodasAsPaginas($"/api/v2/players/?team_id={bz[0]}", chave, ct);
            // Cada atleta nosso → as datas que a Bzzoiro tem para ele (duplicata com datas diferentes = dúvida, não usa)
            var datas = new Dictionary<int, HashSet<DateOnly>>();
            foreach (var p in elenco)
            {
                if (!DateOnly.TryParse(Texto(p, "date_of_birth"), out var nasc) || !Confiavel(nasc)) continue;
                var nosso = LigarNomes.Ligar(Texto(p, "name") ?? "", candidatos) ?? LigarNomes.Ligar(Texto(p, "short_name") ?? "", candidatos);
                if (nosso is { } id) (datas.TryGetValue(id, out var s) ? s : datas[id] = []).Add(nasc);
            }
            foreach (var (atletaId, conjunto) in datas)
            {
                if (conjunto.Count != 1) { duvidosos++; continue; }
                var atleta = await db.Atletas.FindAsync([atletaId], ct);
                if (atleta is null || atleta.Nascimento is not null) continue;
                atleta.Nascimento = conjunto.First();
                atleta.FonteNascimento = Fonte;
                preenchidos++;
                log.LogInformation("  nascimento de {Atleta} ({Clube}): {Data:dd/MM/yyyy} pela Bzzoiro", atleta.Nome, clube, atleta.Nascimento);
            }
            await db.SaveChangesAsync(ct);
        }
        var total = semData.Sum(g => g.Value.Count);
        log.LogInformation("Bzzoiro: {Preenchidos} de {SemData} atletas sem data preenchidos ({Ligados}/{Clubes} clubes ligados, {Duvidosos} com datas conflitantes)",
            preenchidos, total, ligados, semData.Count, duvidosos);
        return new(semData.Count, ligados, total, preenchidos, duvidosos);
    }

    /// <summary>Copas na Bzzoiro → nossas competições (ids da API-Football): Copa do Brasil, Libertadores e Sul-Americana.</summary>
    static readonly Dictionary<int, int> Copas = new() { [35] = 73, [32] = 13, [33] = 11 };

    /// <summary>
    /// Desempenho dos atletas nos jogos de copa (que a PitchAPI não tem): /api/player-stats/?event={id}, uma consulta por jogo.
    /// Só jogos com time da Série A (o foco do Scout) e que já estão na nossa base; ligados pela data e pelo nome dos times.
    /// </summary>
    public async Task<ResultadoColetaPitch> ColetarCopas(int temporada, int maxJogos, CancellationToken ct)
    {
        var chave = config["BZZOIRO_KEY"];
        if (string.IsNullOrWhiteSpace(chave)) return new(0, 0, 0, 0);

        var clubes = await db.Clubes.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        var daSerieA = (await db.Estatisticas.Where(e => e.CompeticaoId == 71 && e.Temporada == temporada).Select(e => e.ClubeId).Distinct().ToListAsync(ct)).ToHashSet();
        var nossas = Copas.Values.ToList();
        var partidas = await db.Partidas.Where(p => nossas.Contains(p.CompeticaoId) && p.Temporada == temporada).ToListAsync(ct);

        int jogos = 0, atletas = 0, ligados = 0, semPar = 0;
        var de = $"{temporada}-01-01";
        var ate = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
        foreach (var (ligaBz, competicao) in Copas)
        {
            var eventos = (await TodasAsPaginas($"/api/v2/events/?league={ligaBz}&date_from={de}&date_to={ate}", chave, ct))
                .Where(e => Texto(e, "status") == "finished")
                .OrderByDescending(e => Texto(e, "event_date"));
            foreach (var ev in eventos)
            {
                if (jogos >= maxJogos) break;
                if (!DateTime.TryParse(Texto(ev, "event_date"), System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AdjustToUniversal, out var quando) || Int(ev, "id") is not { } idBz) continue;
                var casa = Texto(ev, "home_team") ?? "";
                var fora = Texto(ev, "away_team") ?? "";
                var partida = partidas.FirstOrDefault(p => p.CompeticaoId == competicao && Math.Abs((p.Data - quando).TotalHours) <= 3
                    && (MesmoClubeNoJogo(clubes.GetValueOrDefault(p.MandanteId, ""), casa) || MesmoClubeNoJogo(clubes.GetValueOrDefault(p.VisitanteId, ""), fora)));
                if (partida is null) { semPar++; continue; }
                if (partida.BzzoiroImportada || !partida.Encerrada || !(daSerieA.Contains(partida.MandanteId) || daSerieA.Contains(partida.VisitanteId))) continue;

                var stats = await TodasAsPaginas($"/api/v2/events/{idBz}/player-stats/", chave, ct);
                if (stats.Count == 0) continue; // jogo sem números por atleta (ou freio da Bzzoiro): tenta de novo amanhã
                var (n, l) = await GravarCopa(partida, ev, stats, chave, ct);
                partida.BzzoiroId = idBz;
                partida.BzzoiroImportada = true;
                await db.SaveChangesAsync(ct);
                jogos++; atletas += n; ligados += l;
            }
        }
        log.LogInformation("Bzzoiro copas {Temporada}: {Jogos} jogos novos, {Ligados}/{Atletas} atletas ligados, {SemPar} jogos sem par na nossa base",
            temporada, jogos, ligados, atletas, semPar);
        return new(jogos, atletas, ligados, semPar);
    }

    /// <summary>
    /// Jogos de liga que a PitchAPI não tem (ex.: Série A 2026 de 16/07 a 09/08, 38 jogos): o desempenho dos atletas pela Bzzoiro,
    /// para a temporada somada pelos jogos (<see cref="TemporadaPelosJogos"/>) não ficar com buraco. Uma consulta por jogo.
    /// </summary>
    public async Task<ResultadoColetaPitch> ColetarBuracos(int competicaoId, int temporada, int maxJogos, CancellationToken ct)
    {
        var chave = config["BZZOIRO_KEY"];
        if (string.IsNullOrWhiteSpace(chave) || !LigasDaAgenda.TryGetValue(competicaoId, out var ligasBz)) return new(0, 0, 0, 0);
        var faltam = await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada
            && (p.Status == "FT" || p.Status == "AET" || p.Status == "PEN") && !p.BzzoiroImportada
            // a PitchAPI às vezes devolve o jogo sem nenhum atleta: conta como buraco também
            && (!p.PitchImportada || !db.DesempenhosAvancados.Any(d => d.PartidaId == p.Id))).ToListAsync(ct);
        if (faltam.Count == 0) return new(0, 0, 0, 0);
        var clubes = await db.Clubes.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Nome, ct);

        int jogos = 0, atletas = 0, ligados = 0, semPar = 0;
        var de = faltam.Min(p => p.Data).AddDays(-1).ToString("yyyy-MM-dd");
        var ate = faltam.Max(p => p.Data).AddDays(1).ToString("yyyy-MM-dd");
        foreach (var ligaBz in ligasBz)
        {
            var eventos = (await TodasAsPaginas($"/api/v2/events/?league={ligaBz}&date_from={de}&date_to={ate}", chave, ct))
                .Where(e => Texto(e, "status") == "finished").ToList();
            foreach (var partida in faltam.Where(p => !p.BzzoiroImportada).OrderByDescending(p => p.Data))
            {
                if (jogos >= maxJogos) break;
                var ev = eventos.FirstOrDefault(e =>
                    DateTime.TryParse(Texto(e, "event_date"), System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AdjustToUniversal, out var quando)
                    && Math.Abs((partida.Data - quando).TotalHours) <= 3
                    && (MesmoClubeNoJogo(clubes.GetValueOrDefault(partida.MandanteId, ""), Texto(e, "home_team") ?? "")
                        || MesmoClubeNoJogo(clubes.GetValueOrDefault(partida.VisitanteId, ""), Texto(e, "away_team") ?? "")));
                if (ev.ValueKind != JsonValueKind.Object || Int(ev, "id") is not { } idBz) { semPar++; continue; }
                var stats = await TodasAsPaginas($"/api/v2/events/{idBz}/player-stats/", chave, ct);
                if (stats.Count == 0) continue;
                var (n, l) = await GravarCopa(partida, ev, stats, chave, ct);
                partida.BzzoiroId = idBz;
                partida.BzzoiroImportada = true;
                await db.SaveChangesAsync(ct);
                jogos++; atletas += n; ligados += l;
            }
        }
        log.LogInformation("Bzzoiro buracos da PitchAPI {Competicao}/{Temporada}: {Jogos} de {Faltam} jogos, {Ligados}/{Atletas} atletas ligados, {SemPar} sem par",
            competicaoId, temporada, jogos, faltam.Count, ligados, atletas, semPar);
        return new(jogos, atletas, ligados, semPar);
    }

    /// <summary>
    /// Grava o desempenho por atleta de um jogo (API v2: /api/v2/events/{id}/player-stats/). A v2 traz só os ids do atleta e do time:
    /// o lado sai do time do evento (o jogo foi ligado com o mandante da Bzzoiro = o nosso) e o nome, do elenco dos dois times
    /// (/api/v2/players/?team_id=), com /api/v2/players/{id}/ para quem não está mais no elenco.
    /// </summary>
    async Task<(int Atletas, int Ligados)> GravarCopa(Domain.Partida partida, JsonElement ev, List<JsonElement> stats, string chave, CancellationToken ct)
    {
        var casaBz = Int(ev, "home_team_id");
        var foraBz = Int(ev, "away_team_id");
        int? Clube(int? time) => time is null ? null : time == casaBz ? partida.MandanteId : time == foraBz ? partida.VisitanteId : null;
        var nomesBz = new Dictionary<int, (string Nome, string? Curto)>();
        foreach (var t in new[] { casaBz, foraBz }.OfType<int>())
            foreach (var p in await TodasAsPaginas($"/api/v2/players/?team_id={t}", chave, ct))
                if (Int(p, "id") is { } id) nomesBz[id] = (Texto(p, "name") ?? "?", Texto(p, "short_name"));
        var ids = new[] { partida.MandanteId, partida.VisitanteId };
        var candidatos = (await db.Estatisticas.Where(e => ids.Contains(e.ClubeId) && e.Temporada == partida.Temporada)
                .Select(e => new { e.ClubeId, e.AtletaId, e.Atleta.Nome, e.Atleta.NomeCompleto }).ToListAsync(ct))
            .GroupBy(c => c.ClubeId)
            .ToDictionary(g => g.Key, g => g.Select(c => (c.AtletaId, c.Nome, c.NomeCompleto)).Distinct().ToList());

        await db.DesempenhosAvancados.Where(d => d.PartidaId == partida.Id && d.Fonte == "Bzzoiro").ExecuteDeleteAsync(ct);
        int n = 0, ligados = 0;
        var vistos = new HashSet<string>();
        foreach (var s in stats)
        {
            if (Int(s, "player_id") is not { } pid || !vistos.Add(pid.ToString())) continue;
            if (Clube(Int(s, "team_id")) is not { } clubeId) continue;
            var minutos = (int)(Num(s, "minutes_played") ?? 0);
            if (minutos <= 0) continue;
            if (!nomesBz.TryGetValue(pid, out var nomeBz) && await Buscar($"/api/v2/players/{pid}/", chave, ct) is { } avulso)
                nomesBz[pid] = nomeBz = (Texto(avulso, "name") ?? "?", Texto(avulso, "short_name"));
            var nome = nomeBz.Nome ?? "?";
            var atletaId = candidatos.TryGetValue(clubeId, out var lista)
                ? LigarNomes.Ligar(nome, lista) ?? LigarNomes.Ligar(nomeBz.Curto ?? "", lista)
                : null;
            int I(string k) => (int)Math.Round(Num(s, k) ?? 0);
            db.DesempenhosAvancados.Add(new Domain.DesempenhoAvancado
            {
                PartidaId = partida.Id, ClubeId = clubeId, AtletaId = atletaId, Fonte = "Bzzoiro", JogadorFonteId = pid.ToString(), Nome = nome,
                Minutos = minutos, Nota = Num(s, "rating"), Gols = I("goals"), Assistencias = I("goal_assist"),
                Xg = Num(s, "expected_goals"), Xa = Num(s, "expected_assists"),
                Finalizacoes = I("total_shots"), FinalizacoesNoAlvo = I("shots_on_target"), Toques = I("touches"),
                Passes = I("total_pass"), PassesCertos = I("accurate_pass"), ChancesCriadas = I("key_pass"),
                BolasLongas = I("total_long_balls"), BolasLongasCertas = I("accurate_long_balls"),
                Cruzamentos = I("total_cross"), CruzamentosCertos = I("accurate_cross"),
                Dribles = I("total_contest"), DriblesCertos = I("won_contest"), // na v1: dribble_attempted e dribble_won
                Desarmes = I("total_tackle"), Interceptacoes = I("interception"), Recuperacoes = I("ball_recovery"), Cortes = I("total_clearance"),
                DuelosGanhos = I("duel_won"), DuelosPerdidos = I("duel_lost"),
                Aereos = I("aerial_won") + I("aerial_lost"), AereosGanhos = I("aerial_won"),
                FaltasCometidas = I("fouls"), FaltasSofridas = I("was_fouled"), PerdasDePosse = I("dispossessed"), Defesas = I("saves"),
                Bruto = s.GetRawText(),
            });
            n++;
            if (atletaId is not null) ligados++;
        }
        return (n, ligados);
    }

    /// <summary>Nossas ligas (ids da API-Football) → ligas da Bzzoiro, para o valor de mercado. Rússia, Ucrânia, Catar e Emirados não têm.</summary>
    public static readonly Dictionary<int, int> LigasDeValor = new()
    {
        [71] = 9, [72] = 34, [128] = 85, [239] = 80, [242] = 112, [94] = 2, [262] = 19, [253] = 18, [307] = 17,
        [39] = 1, [140] = 3, [135] = 4, [78] = 5, [61] = 6, [203] = 11, [88] = 10, [144] = 14,
    };

    public record ResultadoValores(int Clubes, int ClubesLigados, int Atletas, int ComValor, int Nascimentos = 0);

    /// <summary>
    /// Valor de mercado e fim de contrato (backlog 23.3, "realidade financeira do futebol brasileiro"): elenco de cada clube das
    /// nossas ligas na Bzzoiro (/api/players/?team=), ligado pelo nome entre os atletas do clube. Relê um clube só depois de 7 dias.
    /// `maxClubes` limita a rodada (a Bzzoiro pede calma: meio segundo entre consultas).
    /// O mesmo elenco traz a data de nascimento: quem está sem data ganha a da Bzzoiro (só data confiável e única para o atleta),
    /// porque sem data o atleta fica fora das análises (regra dos 18). Era o caso dos atletas de liga de fora (ex.: Y. Arce, Liga
    /// Pro), que o <see cref="PreencherNascimentos"/> não alcança: ele só lê clubes das ligas brasileiras e das copas.
    /// `semData`: relê, mesmo dentro dos 7 dias, os clubes que têm atleta sem data (para completar de uma vez).
    /// </summary>
    public async Task<ResultadoValores> PreencherValores(int maxClubes, CancellationToken ct, bool semData = false)
    {
        var chave = config["BZZOIRO_KEY"];
        if (string.IsNullOrWhiteSpace(chave)) return new(0, 0, 0, 0);
        var limite = DateTime.UtcNow.AddDays(-7);
        int clubes = 0, ligados = 0, atletas = 0, comValor = 0, nascimentos = 0;
        var de = DateTime.UtcNow.AddDays(-120).ToString("yyyy-MM-dd");
        var ate = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");

        foreach (var (nossa, liga) in LigasDeValor)
        {
            if (clubes >= maxClubes) break;
            var temporada = await db.Estatisticas.AsNoTracking().Where(e => e.CompeticaoId == nossa).Select(e => (int?)e.Temporada).MaxAsync(ct);
            if (temporada is null) continue;
            // Clubes com algum atleta sem valor lido nos últimos 7 dias
            var doClube = (await db.Estatisticas.AsNoTracking()
                    .Where(e => e.CompeticaoId == nossa && e.Temporada == temporada && e.Minutos > 0)
                    .Select(e => new { e.ClubeId, Clube = e.Clube.Nome, e.AtletaId, e.Atleta.Nome, e.Atleta.NomeCompleto, e.Atleta.ValorLidoEm, e.Atleta.Nascimento })
                    .ToListAsync(ct))
                .GroupBy(x => (x.ClubeId, x.Clube))
                .Where(g => semData ? g.Any(x => x.Nascimento is null) : g.Any(x => x.ValorLidoEm is null || x.ValorLidoEm < limite))
                .ToDictionary(g => g.Key, g => g.Select(x => (x.AtletaId, x.Nome, x.NomeCompleto)).Distinct().ToList());
            if (doClube.Count == 0) continue;

            var times = new Dictionary<int, (string Nome, string? Curto)>();
            foreach (var ev in await TodasAsPaginas($"/api/v2/events/?league={liga}&date_from={de}&date_to={ate}", chave, ct))
                foreach (var (id, nome) in TimesDoEvento(ev)) times[id] = (nome, null);

            foreach (var ((clubeId, clube), candidatos) in doClube)
            {
                if (clubes++ >= maxClubes) break;
                var bz = times.Where(t => MesmoClube(clube, t.Value.Nome, t.Value.Curto)).Select(t => t.Key).ToList();
                if (bz.Count != 1 && times.Values.Any(t => t.Curto is null))
                {
                    await CompletarCurtos(times, chave, ct);
                    bz = times.Where(t => MesmoClube(clube, t.Value.Nome, t.Value.Curto)).Select(t => t.Key).ToList();
                }
                if (bz.Count != 1 && MelhorPar(clube, times) is { } par) bz = [par];
                if (bz.Count != 1) { log.LogInformation("  valor: {Clube} sem par único na Bzzoiro ({N})", clube, bz.Count); continue; }
                ligados++;
                var datas = new Dictionary<int, HashSet<DateOnly>>(); // atleta nosso → datas da Bzzoiro (duas diferentes = dúvida, não usa)
                foreach (var p in await TodasAsPaginas($"/api/v2/players/?team_id={bz[0]}", chave, ct))
                {
                    var nosso = LigarNomes.Ligar(Texto(p, "name") ?? "", candidatos) ?? LigarNomes.Ligar(Texto(p, "short_name") ?? "", candidatos);
                    if (nosso is not { } atletaId || await db.Atletas.FindAsync([atletaId], ct) is not { } atleta) continue;
                    if (DateOnly.TryParse(Texto(p, "date_of_birth"), out var nasc) && Confiavel(nasc))
                        (datas.TryGetValue(atletaId, out var s) ? s : datas[atletaId] = []).Add(nasc);
                    atleta.ValorMercado = Num(p, "market_value_eur") is { } v && v > 0 ? (long)v : null;
                    atleta.ContratoAte = DateOnly.TryParse(Texto(p, "contract_until"), out var fim) ? fim : null;
                    atleta.ValorLidoEm = DateTime.UtcNow;
                    atletas++;
                    if (atleta.ValorMercado is not null) comValor++;
                }
                foreach (var (atletaId, conjunto) in datas)
                {
                    if (conjunto.Count != 1 || await db.Atletas.FindAsync([atletaId], ct) is not { Nascimento: null } atleta) continue;
                    atleta.Nascimento = conjunto.First();
                    atleta.FonteNascimento = Fonte;
                    nascimentos++;
                    log.LogInformation("  nascimento de {Atleta} ({Clube}): {Data:dd/MM/yyyy} pela Bzzoiro", atleta.Nome, clube, atleta.Nascimento);
                }
                await db.SaveChangesAsync(ct);
            }
        }
        log.LogInformation("Bzzoiro valores: {ComValor} de {Atletas} atletas com valor ({Ligados}/{Clubes} clubes ligados), {Nascimentos} datas de nascimento completadas",
            comValor, atletas, ligados, clubes, nascimentos);
        return new(clubes, ligados, atletas, comValor, nascimentos);
    }

    static readonly HashSet<string> Genericas =
    [
        "fc", "sc", "ec", "cf", "ac", "afc", "club", "clube", "de", "del", "la", "el", "do", "da", "the", "saudi", "united", "city",
        "sporting", "real", "atletico", "athletic", "deportivo", "deportes", "cd", "ca", "sd", "ud", "rc", "al", "fk", "sk", "sv", "bsc",
        "esporte", "futebol", "football", "calcio", "us", "as", "ss", "cordoba", "santiago", "recife", "ssc", "y",
    ];

    static string[] Palavras(string nome) => (nome ?? "").Normalize(System.Text.NormalizationForm.FormD)
        .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
        .Aggregate(new System.Text.StringBuilder(), (s, c) => s.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ')).ToString()
        .Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length >= 3 && !Genericas.Contains(p)).ToArray();

    /// <summary>
    /// Segunda tentativa quando o nome não bate inteiro ("Independ. Rivadavia" x "Independiente Rivadavia", "Bayern München" x
    /// "Bayern Munich", "Al-Hilal Saudi FC" x "Al Hilal"): quantas palavras distintivas nossas aparecem no nome de lá (igual ou
    /// prefixo, com 4+ letras). Escolhe o time com mais acertos, só se for único.
    /// </summary>
    public static int? MelhorPar(string nosso, IReadOnlyDictionary<int, (string Nome, string? Curto)> times)
    {
        var nossas = Palavras(nosso);
        if (nossas.Length == 0) return null;
        static bool Casa(string a, string b) => a == b || (Math.Min(a.Length, b.Length) >= 4 && (a.StartsWith(b) || b.StartsWith(a)));
        var pontos = times.Select(t => (t.Key, n: nossas.Count(p => Palavras($"{t.Value.Nome} {t.Value.Curto}").Any(q => Casa(p, q)))))
            .Where(x => x.n > 0).OrderByDescending(x => x.n).ToList();
        if (pontos.Count == 0 || (pontos.Count > 1 && pontos[0].n == pontos[1].n)) return null;
        return pontos[0].Key;
    }

    /// <summary>"Atletico-MG" = "Atlético Mineiro"/"Atlético-MG"; "RB Bragantino" = "Red Bull Bragantino"/"Bragantino".</summary>
    /// <summary>
    /// Nome do time na Bzzoiro → mandante (true) ou visitante (false). Quando só um lado casa pelo nome (ex.: "Atlético Mineiro" x
    /// "Atletico-MG" não casa), o outro nome do jogo é o do outro lado.
    /// </summary>
    public static Dictionary<string, bool> TimesDoJogo(IEnumerable<string?> nomes, string mandante, string visitante)
    {
        var distintos = nomes.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).Distinct().ToList();
        var r = new Dictionary<string, bool>();
        foreach (var n in distintos)
        {
            if (MesmoClube(mandante, n, null)) r[n] = true;
            else if (MesmoClube(visitante, n, null)) r[n] = false;
        }
        if (distintos.Count == 2 && r.Count == 1)
        {
            var (achado, lado) = r.First();
            r[distintos.First(n => n != achado)] = !lado;
        }
        return r;
    }

    readonly Dictionary<int, string?> curtos = [];

    /// <summary>Nome curto do time na v2 (/api/v2/teams/{id}/: "Vasco"), que o evento não traz. Uma consulta por time, guardada.</summary>
    async Task<string?> NomeCurto(int id, string chave, CancellationToken ct)
    {
        if (curtos.TryGetValue(id, out var c)) return c;
        return curtos[id] = await Buscar($"/api/v2/teams/{id}/", chave, ct) is { } t ? Texto(t, "short_name") : null;
    }

    /// <summary>Completa o nome curto dos times (para ligar o clube quando o nome inteiro não basta).</summary>
    async Task CompletarCurtos(Dictionary<int, (string Nome, string? Curto)> times, string chave, CancellationToken ct)
    {
        foreach (var id in times.Where(t => t.Value.Curto is null).Select(t => t.Key).ToList())
            times[id] = (times[id].Nome, await NomeCurto(id, chave, ct));
    }

    /// <summary>Os dois times de um evento da v2 (home_team_id/home_team e away_team_id/away_team). Público para os testes.</summary>
    public static IEnumerable<(int Id, string Nome)> TimesDoEvento(JsonElement ev)
    {
        foreach (var lado in new[] { "home", "away" })
            if (Int(ev, $"{lado}_team_id") is { } id) yield return (id, Texto(ev, $"{lado}_team") ?? "");
    }

    public static bool MesmoClube(string nosso, string nome, string? curto)
    {
        var n = PitchApi.Nome(nosso);
        if (n == PitchApi.Nome(nome) || (curto is not null && n == PitchApi.Nome(curto))) return true;
        return LigarNomes.Forca(nome, nosso, null) >= 2 || (curto is not null && LigarNomes.Forca(curto, nosso, null) >= 2);
    }

    /// <summary>
    /// Para casar o jogo (mesma liga e ±3 h já filtram): o mesmo clube, ou as palavras do nome sem as genéricas de um contidas no
    /// outro ("Al-Hilal Saudi FC" x "Al-Hilal", "Al-Ahli Jeddah" x "Al-Ahli", "NEOM" x "Neom SC"). Sem isso, 29 jogos da Arábia
    /// ficavam sem par (11/12/2026).
    /// </summary>
    public static bool MesmoClubeNoJogo(string nosso, string nome)
    {
        if (MesmoClube(nosso, nome, null)) return true;
        var a = Palavras(nosso).ToHashSet();
        var b = Palavras(nome).ToHashSet();
        return a.Count > 0 && b.Count > 0 && (a.IsSubsetOf(b) || b.IsSubsetOf(a));
    }

    /// <summary>1º de janeiro é a data que as bases usam quando só sabem o ano: não serve para a regra dos 18.</summary>
    public static bool Confiavel(DateOnly d) => !(d.Month == 1 && d.Day == 1) && d.Year > 1960;

    async Task<List<JsonElement>> TodasAsPaginas(string caminho, string chave, CancellationToken ct)
    {
        var itens = new List<JsonElement>();
        string? proxima = caminho;
        for (var pagina = 0; proxima is not null && pagina < 30; pagina++)
        {
            var raiz = await Buscar(proxima, chave, ct);
            if (raiz is null) break;
            // listas vêm em "results"; o desempenho por jogo da v2 vem em "player_stats"
            if (raiz.Value.TryGetProperty("results", out var r) || raiz.Value.TryGetProperty("player_stats", out r))
                itens.AddRange(r.EnumerateArray().Select(x => x.Clone()));
            proxima = Texto(raiz.Value, "next");
        }
        return itens;
    }

    DateTime ultima = DateTime.MinValue;

    async Task<JsonElement?> Buscar(string caminho, string chave, CancellationToken ct)
    {
        var espera = ultima.AddMilliseconds(500) - DateTime.UtcNow;
        if (espera > TimeSpan.Zero) await Task.Delay(espera, ct);
        ultima = DateTime.UtcNow;
        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, caminho);
            pedido.Headers.Add("Authorization", $"Token {chave}");
            using var r = await http.SendAsync(pedido, ct);
            if (r.StatusCode == HttpStatusCode.TooManyRequests) { log.LogWarning("Bzzoiro pediu para esperar (429)"); return null; }
            r.EnsureSuccessStatusCode();
            return await r.Content.ReadFromJsonAsync<JsonElement>(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "Bzzoiro falhou em {Caminho}", caminho);
            return null;
        }
    }

    static string? Texto(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static double? Num(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    static int? Int(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
}
