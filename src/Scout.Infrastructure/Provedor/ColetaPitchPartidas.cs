using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scout.Application.Consultas;
using Scout.Domain;

namespace Scout.Infrastructure.Provedor;

public record ResultadoPartidasPitch(int Criadas, int Atualizadas, int ComEstatistica, int SemClube, int Faltando = 0);

/// <summary>Números de um time num jogo da PitchAPI (/v1/matches/{id}/stats), no formato da nossa <see cref="EstatisticaPartida"/>.</summary>
public record EstatisticaPitch(int? Posse, int? Finalizacoes, int? NoAlvo, int? NaArea, int? Escanteios, int? Faltas, int? Impedimentos,
    int? Amarelos, int? Vermelhos, int? Defesas, int? Passes, int? PassesCertos, double? Xg);

/// <summary>
/// Item 9 do backlog (sair do Pro da API-Football): placar e estatística do time pela PitchAPI. A PitchAPI só lista jogos
/// encerrados, então isto não traz a tabela de jogos futuros; serve para o resultado e os números do jogo seguirem entrando
/// quando o Pro não tiver (vencido, ou liga que ele não cobre). Com o Pro ativo, só completa o que faltar.
/// </summary>
public partial class ColetaPitch
{
    /// <summary>
    /// Para cada jogo encerrado da PitchAPI: acha o nosso (data + nome); se não houver, cria (id negativo, para não bater com os da
    /// API-Football); se o nosso estiver sem placar, preenche; e grava a estatística do time quando ainda não tiver (1 consulta por
    /// jogo, até <paramref name="maxJogos"/>). Só cria jogo com <paramref name="criar"/> (SCOUT_SEM_PRO=1 na atualização diária):
    /// com o Pro ativo, um jogo que falta é sinal de ligação errada, então só conta e mostra (Faltando).
    /// </summary>
    public async Task<ResultadoPartidasPitch> ColetarPartidas(int competicaoId, int temporada, int maxJogos, CancellationToken ct, bool criar = false)
    {
        var chave = config["PITCHAPI_KEY"];
        if (string.IsNullOrWhiteSpace(chave) || !PitchApi.Ligas.TryGetValue(competicaoId, out var liga)) return new(0, 0, 0, 0);
        var lista = await Buscar($"/v1/leagues/{liga}/matches?season={Uri.EscapeDataString(PitchApi.Temporada(competicaoId, temporada))}", chave, ct);
        if (lista is null) return new(0, 0, 0, 0);

        var partidas = await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada).ToListAsync(ct);
        var nomes = await db.Clubes.ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        var clubes = nomes.ToDictionary(c => c.Key, c => PitchApi.Nome(c.Value));
        // Para ligar o time da PitchAPI ao nosso: só os clubes que já jogaram esta competição (nesta temporada ou na anterior)
        var daLiga = (await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada >= temporada - 1)
                .Select(p => new[] { p.MandanteId, p.VisitanteId }).ToListAsync(ct))
            .SelectMany(x => x).Distinct().Where(nomes.ContainsKey)
            .ToDictionary(id => id, id => (Nome: nomes[id], Curto: (string?)null));
        var proximoId = Math.Min(0, await db.Partidas.MinAsync(p => (int?)p.Id, ct) ?? 0) - 1;
        var ligacao = new Dictionary<string, int?>();
        int? Clube(JsonElement time)
        {
            var id = Texto(time, "id") ?? "";
            if (ligacao.TryGetValue(id, out var c)) return c;
            var nome = Texto(time, "name") ?? "";
            var normal = PitchApi.Nome(nome);
            if (ApelidosPitch.TryGetValue(normal, out var apelido)) normal = apelido;
            var exato = daLiga.Keys.Where(k => clubes[k] == normal).ToList();
            return ligacao[id] = exato.Count == 1 ? exato[0] : ColetaBzzoiro.MelhorPar(nome, daLiga);
        }

        int criadas = 0, atualizadas = 0, comEstatistica = 0, semClube = 0, faltando = 0, escalacoes = 0, tecnicos = 0;
        foreach (var m in lista.Value.GetProperty("matches").EnumerateArray()
                     .Where(m => Texto(m, "status") == "finished").OrderByDescending(m => Texto(m, "time_utc")))
        {
            if (!DateTime.TryParse(Texto(m, "time_utc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var quando)) continue;
            var casa = Clube(m.GetProperty("home_team"));
            var fora = Clube(m.GetProperty("away_team"));
            var partida = Achar(m, partidas, clubes)
                ?? (casa is null || fora is null ? null
                    : MesmoConfronto(partidas, casa.Value, fora.Value, quando));
            if (partida is null)
            {
                if (casa is null || fora is null) { semClube++; continue; }
                if (!criar)
                {
                    if (faltando++ < 5) log.LogInformation("  faltaria: {Data:dd/MM} {Casa} x {Fora}", quando, nomes[casa.Value], nomes[fora.Value]);
                    continue;
                }
                partida = db.Partidas.Add(new Partida
                {
                    Id = proximoId--, CompeticaoId = competicaoId, Temporada = temporada, Data = quando,
                    MandanteId = casa.Value, VisitanteId = fora.Value, Status = "FT",
                    GolsMandante = Inteiro(m, "score_home"), GolsVisitante = Inteiro(m, "score_away"),
                    // o resto (escalação, treinador, disputa) não vem da PitchAPI: marcado como feito para o Importador não buscar
                    EscalacoesImportadas = true, TreinadoresImportados = true, DisputaImportada = true,
                }).Entity;
                partidas.Add(partida);
                criadas++;
            }
            else if ((!partida.Encerrada || partida.GolsMandante is null) && Inteiro(m, "score_home") is not null && Inteiro(m, "score_away") is not null)
            {
                // o nosso está "a jogar" (o Pro não atualizou): o placar vem da PitchAPI, no lado certo
                var invertido = casa is not null && casa == partida.VisitanteId;
                partida.GolsMandante = Inteiro(m, invertido ? "score_away" : "score_home");
                partida.GolsVisitante = Inteiro(m, invertido ? "score_home" : "score_away");
                partida.Status = "FT";
                atualizadas++;
            }
            partida.PitchId ??= Texto(m, "id");

            if (!partida.EstatisticasImportadas && comEstatistica < maxJogos)
            {
                var stats = await Buscar($"/v1/matches/{Texto(m, "id")}/stats", chave, ct);
                if (stats is null)
                {
                    if (!naoAchou) break; // freio (429) ou falha: continua amanhã
                }
                else
                {
                    var (eCasa, eFora) = LerEstatisticaDoJogo(stats.Value);
                    var invertido = casa is not null && casa == partida.VisitanteId;
                    await db.EstatisticasPartida.Where(e => e.PartidaId == partida.Id).ExecuteDeleteAsync(ct);
                    if (eCasa is not null) db.EstatisticasPartida.Add(Nova(partida.Id, invertido ? partida.VisitanteId : partida.MandanteId, eCasa));
                    if (eFora is not null) db.EstatisticasPartida.Add(Nova(partida.Id, invertido ? partida.MandanteId : partida.VisitanteId, eFora));
                    partida.EstatisticasImportadas = true;
                    partida.XgLido = true;
                    comEstatistica++;
                }
            }
            // Escalação: só sem o Pro (jogo criado sem ele, ou SCOUT_SEM_PRO=1 e o Importador não trouxe) e se ainda não há nenhuma
            if (partida.Encerrada && (partida.Id < 0 || (criar && !partida.EscalacoesImportadas)) && escalacoes < maxJogos
                && !await db.Escalacoes.AnyAsync(e => e.PartidaId == partida.Id, ct))
            {
                await db.SaveChangesAsync(ct); // o jogo criado precisa existir antes
                if (await detalhes.Escalacoes(partida, Texto(m, "id")!, ct) is { Linhas.Count: > 0 } doJogo)
                {
                    db.Escalacoes.AddRange(doJogo.Linhas);
                    partida.EscalacoesImportadas = true;
                    escalacoes++;
                    tecnicos += await GravarTecnicos(partida, doJogo.Tecnicos, ct);
                }
            }
            await db.SaveChangesAsync(ct);
        }
        log.LogInformation("PitchAPI escalações {Competicao}/{Temporada}: {Escalacoes} jogos, {Tecnicos} técnicos gravados", competicaoId, temporada, escalacoes, tecnicos);
        log.LogInformation("PitchAPI jogos {Competicao}/{Temporada}: {Criadas} criados, {Atualizadas} com placar novo, {Estatistica} com estatística, {SemClube} sem clube ligado, {Faltando} que faltam na base (sem criar)",
            competicaoId, temporada, criadas, atualizadas, comEstatistica, semClube, faltando);
        return new(criadas, atualizadas, comEstatistica, semClube, faltando);
    }

    /// <summary>
    /// Sem o Pro, o técnico de cada lado vem da escalação da PitchAPI, só com o nome. Liga ao nosso cadastro (ids do Pro) e grava
    /// quem comandou o time no jogo; quem não existe (técnico novo) é criado com id negativo, como o jogo e o atleta.
    /// Devolve quantos lados foram gravados.
    /// </summary>
    async Task<int> GravarTecnicos(Partida partida, IReadOnlyDictionary<int, string> tecnicos, CancellationToken ct)
    {
        if (tecnicos.Count == 0) return 0;
        var jaTem = await db.TreinadoresNaPartida.Where(t => t.PartidaId == partida.Id).Select(t => t.ClubeId).ToListAsync(ct);
        var desde = partida.Temporada - 1;
        int gravados = 0;
        foreach (var (clubeId, nome) in tecnicos.Where(t => !jaTem.Contains(t.Key)))
        {
            // os técnicos do clube nesta temporada e na anterior, o que dirigiu o time por último primeiro
            var doClube = (await (from tp in db.TreinadoresNaPartida
                                  join p in db.Partidas on tp.PartidaId equals p.Id
                                  join t in db.Treinadores on tp.TreinadorId equals t.Id
                                  where tp.ClubeId == clubeId && p.Temporada >= desde
                                  group p.Data by new { t.Id, t.Nome } into g
                                  select new { g.Key.Id, g.Key.Nome, Ultimo = g.Max() }).ToListAsync(ct))
                .OrderByDescending(t => t.Ultimo).ToList();
            var id = EscolherTreinador(nome, doClube.Select(t => (t.Id, t.Nome)).ToList(),
                () => db.Treinadores.Select(t => new { t.Id, t.Nome }).AsEnumerable().Select(t => (t.Id, t.Nome)).ToList());
            if (id is null)
            {
                var novo = Math.Min(0, await db.Treinadores.MinAsync(t => (int?)t.Id, ct) ?? 0) - 1;
                db.Treinadores.Add(new Treinador { Id = novo, Nome = nome });
                await db.SaveChangesAsync(ct);
                id = novo;
                log.LogInformation("  técnico novo: {Nome} (clube {Clube}, id {Id})", nome, clubeId, novo);
            }
            db.TreinadoresNaPartida.Add(new TreinadorNaPartida { PartidaId = partida.Id, ClubeId = clubeId, TreinadorId = id.Value });
            gravados++;
        }
        return gravados;
    }

    /// <summary>
    /// O nosso técnico para o nome da PitchAPI. Primeiro entre os do clube (<paramref name="doClube"/>, o mais recente primeiro;
    /// poucos: aceita a ligação mais fraca). Empate fica com o mais recente: o Pro tem o mesmo técnico com dois ids ("Cuca" 2417 e
    /// 28282). Depois, no cadastro inteiro, só com as mesmas palavras e um único dono. As mesmas palavras em outra ordem contam como nome igual: o Pro guarda
    /// "Ceni Rogerio" e a PitchAPI manda "Rogério Ceni". Nulo = ninguém serve (técnico novo). Público para os testes.
    /// </summary>
    public static int? EscolherTreinador(string nome, IReadOnlyList<(int Id, string Nome)> doClube, Func<IReadOnlyList<(int Id, string Nome)>> todos)
    {
        var tokens = LigarNomes.Tokens(nome).Order().ToArray();
        bool MesmasPalavras(string outro) => tokens.Length > 0 && LigarNomes.Tokens(outro).Order().SequenceEqual(tokens);
        int Forca(string outro) => MesmasPalavras(outro) ? 3 : LigarNomes.Forca(nome, outro, null);
        var pontos = doClube.Select(t => (t.Id, F: Forca(t.Nome))).Where(x => x.F > 0).ToList();
        if (pontos.Count > 0)
        {
            var melhor = pontos.Max(x => x.F);
            return pontos.First(x => x.F == melhor).Id;
        }
        if (tokens.Length < 2) return null;
        var iguais = todos().Where(t => MesmasPalavras(t.Nome)).Select(t => t.Id).Distinct().ToList();
        return iguais.Count == 1 ? iguais[0] : null;
    }

    /// <summary>
    /// Os últimos <paramref name="n"/> jogos que o Pro já trouxe, lado a lado com a PitchAPI (sem gravar nada): placar,
    /// finalizações, no alvo, escanteios, posse e xG. Para decidir se dá para desligar o Pro.
    /// </summary>
    public async Task<List<string>> Comparar(int competicaoId, int temporada, int n, CancellationToken ct)
    {
        var r = new List<string>();
        var chave = config["PITCHAPI_KEY"];
        if (string.IsNullOrWhiteSpace(chave) || !PitchApi.Ligas.TryGetValue(competicaoId, out var liga)) return ["Liga sem PitchAPI"];
        var lista = await Buscar($"/v1/leagues/{liga}/matches?season={Uri.EscapeDataString(PitchApi.Temporada(competicaoId, temporada))}", chave, ct);
        if (lista is null) return ["PitchAPI não respondeu"];
        var partidas = await db.Partidas.Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada && p.Id > 0).ToListAsync(ct);
        var nomes = await db.Clubes.ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        var clubes = nomes.ToDictionary(c => c.Key, c => PitchApi.Nome(c.Value));
        int jogos = 0, placarIgual = 0;
        var difs = new Dictionary<string, List<double>>();
        foreach (var m in lista.Value.GetProperty("matches").EnumerateArray()
                     .Where(m => Texto(m, "status") == "finished").OrderByDescending(m => Texto(m, "time_utc")))
        {
            if (jogos >= n) break;
            var p = Achar(m, partidas, clubes);
            if (p is null || !p.EstatisticasImportadas) continue;
            var nossas = await db.EstatisticasPartida.Where(e => e.PartidaId == p.Id).ToDictionaryAsync(e => e.ClubeId, ct);
            if (!nossas.TryGetValue(p.MandanteId, out var nc) || !nossas.TryGetValue(p.VisitanteId, out var nf)) continue;
            var stats = await Buscar($"/v1/matches/{Texto(m, "id")}/stats", chave, ct);
            if (stats is null) { if (naoAchou) continue; break; }
            var (pc, pf) = LerEstatisticaDoJogo(stats.Value);
            if (pc is null || pf is null) continue;
            jogos++;
            var mesmoPlacar = Inteiro(m, "score_home") == p.GolsMandante && Inteiro(m, "score_away") == p.GolsVisitante;
            if (mesmoPlacar) placarIgual++;
            void Dif(string k, double? a, double? b) { if (a is not null && b is not null) (difs.TryGetValue(k, out var l) ? l : difs[k] = []).Add(Math.Abs(a.Value - b.Value)); }
            foreach (var (nosso, deles) in new[] { (nc, pc), (nf, pf) })
            {
                Dif("finalizações", nosso.Finalizacoes, deles.Finalizacoes); Dif("no alvo", nosso.FinalizacoesNoAlvo, deles.NoAlvo);
                Dif("escanteios", nosso.Escanteios, deles.Escanteios); Dif("posse", nosso.Posse, deles.Posse);
                Dif("faltas", nosso.Faltas, deles.Faltas); Dif("xG", nosso.Xg, deles.Xg);
            }
            r.Add($"{p.Data:dd/MM} {nomes.GetValueOrDefault(p.MandanteId)} {p.GolsMandante}x{p.GolsVisitante} {nomes.GetValueOrDefault(p.VisitanteId)}"
                  + $"{(mesmoPlacar ? "" : $"  PLACAR DIFERENTE na PitchAPI: {Inteiro(m, "score_home")}x{Inteiro(m, "score_away")}")}"
                  + $" | final. {nc.Finalizacoes}-{nf.Finalizacoes} x {pc.Finalizacoes}-{pf.Finalizacoes}"
                  + $" | escanteios {nc.Escanteios}-{nf.Escanteios} x {pc.Escanteios}-{pf.Escanteios}"
                  + $" | xG {nc.Xg:0.00}-{nf.Xg:0.00} x {pc.Xg:0.00}-{pf.Xg:0.00}");
        }
        r.Add($"{jogos} jogos comparados, placar igual em {placarIgual}. Diferença média por time (Pro x PitchAPI):");
        r.AddRange(difs.Select(d => $"  {d.Key}: {d.Value.Average():0.0#} (iguais em {d.Value.Count(v => v < 0.005)} de {d.Value.Count})"));
        return r;
    }

    /// <summary>O nosso jogo com o mesmo mandante e visitante: perto da data (36 h) ou ainda sem resultado (jogo adiado).</summary>
    /// <summary>
    /// Times da PitchAPI que o pareamento por palavras não acha (empate entre "Moscow" de vários clubes, "Dynamo" de dois):
    /// nome da PitchAPI → o nosso (os dois sem acento e pontuação, como em <see cref="PitchApi.Nome"/>).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ApelidosPitch = new Dictionary<string, string>
    {
        ["dynamomakhachkala"] = "dinamomakhachkala", ["dynamomoscow"] = "dynamo", ["lokomotivmoscow"] = "lokomotiv",
    };

    public static Partida? MesmoConfronto(IEnumerable<Partida> partidas, int casa, int fora, DateTime quando) =>
        partidas.Where(p => p.MandanteId == casa && p.VisitanteId == fora && (Math.Abs((p.Data - quando).TotalHours) <= 36 || !p.Encerrada))
            .OrderBy(p => Math.Abs((p.Data - quando).TotalHours)).FirstOrDefault();

    static EstatisticaPartida Nova(int partidaId, int clubeId, EstatisticaPitch s) => new()
    {
        PartidaId = partidaId, ClubeId = clubeId, Posse = s.Posse, Finalizacoes = s.Finalizacoes, FinalizacoesNoAlvo = s.NoAlvo,
        FinalizacoesNaArea = s.NaArea, Escanteios = s.Escanteios, Faltas = s.Faltas, Impedimentos = s.Impedimentos, Amarelos = s.Amarelos,
        Vermelhos = s.Vermelhos, Defesas = s.Defesas, Passes = s.Passes, PassesCertos = s.PassesCertos, Xg = s.Xg,
    };

    /// <summary>
    /// O período "All" do /stats: grupos de itens {key, home, away} com texto ("186 (74%)", "1.86"). Nulo para o lado sem nenhum
    /// número (jogo sem estatística).
    /// </summary>
    public static (EstatisticaPitch? Casa, EstatisticaPitch? Fora) LerEstatisticaDoJogo(JsonElement stats)
    {
        var casa = new Dictionary<string, string>();
        var fora = new Dictionary<string, string>();
        if (!stats.TryGetProperty("periods", out var periodos) || periodos.ValueKind != JsonValueKind.Array) return (null, null);
        var todos = periodos.EnumerateArray().FirstOrDefault(p => Texto(p, "period") == "All");
        if (todos.ValueKind != JsonValueKind.Object || !todos.TryGetProperty("groups", out var grupos)) return (null, null);
        foreach (var g in grupos.EnumerateArray())
            foreach (var i in g.GetProperty("items").EnumerateArray())
            {
                if (Texto(i, "key") is not { } k) continue;
                if (Texto(i, "home") is { } h) casa.TryAdd(k, h);
                if (Texto(i, "away") is { } a) fora.TryAdd(k, a);
            }
        return (Montar(casa), Montar(fora));
    }

    static EstatisticaPitch? Montar(Dictionary<string, string> v)
    {
        if (v.Count == 0) return null;
        int? I(string k) => v.TryGetValue(k, out var s) && int.TryParse(new string(s.Trim().TakeWhile(char.IsDigit).ToArray()), out var n) ? n : null;
        double? D(string k) => v.TryGetValue(k, out var s) && double.TryParse(s.Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : null;
        return new EstatisticaPitch(I("BallPossesion"), I("total_shots"), I("ShotsOnTarget"), I("shots_inside_box"), I("corners"), I("fouls"),
            I("Offsides"), I("yellow_cards"), I("red_cards"), I("keeper_saves"), I("passes"), I("accurate_passes"), D("expected_goals"));
    }

    static int? Inteiro(JsonElement e, string campo) => e.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
}
