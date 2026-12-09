using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scout.Domain;
using Scout.Infrastructure.Dados;

namespace Scout.Infrastructure.Provedor;

public record ResultadoImportacao(string Competicao, int Temporada, int Clubes, int Atletas, int Estatisticas, int Partidas, int PartidasComEscalacao);

/// <summary>Traz uma competição/temporada do provedor para o banco. Pode rodar de novo: atualiza o que mudou.</summary>
public class Importador(ApiFootballClient api, ScoutDbContext db, ILogger<Importador> log)
{
    public async Task<ResultadoImportacao> Importar(int ligaId, int temporada, bool comEscalacoes, CancellationToken ct)
    {
        // Temporada em andamento muda todo dia; encerrada fica guardada para sempre
        TimeSpan? validade = temporada >= DateTime.UtcNow.Year ? TimeSpan.FromHours(20) : null;
        var p = new Dictionary<string, object> { ["league"] = ligaId, ["season"] = temporada };

        var liga = (await api.Consultar("/leagues", new Dictionary<string, object> { ["id"] = ligaId }, TimeSpan.FromDays(7), ct))
            .GetProperty("response").EnumerateArray().First();
        var competicao = await db.Competicoes.FindAsync([ligaId], ct) ?? db.Competicoes.Add(new Competicao { Id = ligaId }).Entity;
        competicao.Nome = Texto(liga, "league", "name") ?? $"Liga {ligaId}";
        competicao.Tipo = Texto(liga, "league", "type") ?? "";
        competicao.Pais = Texto(liga, "country", "name") ?? "";

        var times = (await api.Consultar("/teams", p, validade, ct)).GetProperty("response").EnumerateArray().ToList();
        var clubes = await db.Clubes.ToDictionaryAsync(c => c.Id, ct);
        foreach (var t in times)
        {
            var id = Int(t, "team", "id")!.Value;
            if (!clubes.TryGetValue(id, out var clube)) clubes[id] = clube = db.Clubes.Add(new Clube { Id = id }).Entity;
            clube.Nome = Texto(t, "team", "name") ?? clube.Nome;
            clube.Escudo = Texto(t, "team", "logo");
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("{Competicao} {Temporada}: {Times} clubes", competicao.Nome, temporada, times.Count);

        // Jogadores time a time (cada elenco cabe em poucas páginas)
        var itens = new List<JsonElement>();
        foreach (var t in times)
        {
            var nome = Texto(t, "team", "name");
            var doTime = await api.ConsultarTodasPaginas("/players", new Dictionary<string, object> { ["team"] = Int(t, "team", "id")!.Value, ["season"] = temporada }, validade, ct);
            itens.AddRange(doTime);
            log.LogInformation("  {Clube}: {Jogadores} jogadores", nome, doTime.Count);
        }

        var atletas = await db.Atletas.ToDictionaryAsync(a => a.Id, ct);
        var estatisticas = await db.Estatisticas.Where(e => e.CompeticaoId == ligaId && e.Temporada == temporada)
            .ToDictionaryAsync(e => (e.AtletaId, e.ClubeId), ct);
        var agora = DateTime.UtcNow;
        var vistos = new HashSet<(int, int)>();

        foreach (var item in itens)
        {
            var j = item.GetProperty("player");
            var atletaId = Int(j, "id")!.Value;
            if (!atletas.TryGetValue(atletaId, out var atleta)) atletas[atletaId] = atleta = db.Atletas.Add(new Atleta { Id = atletaId }).Entity;
            atleta.Nome = Texto(j, "name") ?? atleta.Nome;
            atleta.NomeCompleto = string.Join(" ", new[] { Texto(j, "firstname"), Texto(j, "lastname") }.Where(s => !string.IsNullOrWhiteSpace(s)));
            // Data do provedor vale mais que a manual; sem data no provedor, a manual (se houver) fica
            if (DateOnly.TryParse(Texto(j, "birth", "date"), CultureInfo.InvariantCulture, out var nasc)) { atleta.Nascimento = nasc; atleta.FonteNascimento = null; }
            atleta.Nacionalidade = Texto(j, "nationality");
            atleta.AlturaCm = Medida(Texto(j, "height"));
            atleta.PesoKg = Medida(Texto(j, "weight"));
            atleta.Foto = Texto(j, "photo");
            atleta.AtualizadoEm = agora;

            foreach (var s in item.GetProperty("statistics").EnumerateArray())
            {
                if (Int(s, "league", "id") != ligaId) continue;
                var clubeId = Int(s, "team", "id");
                if (clubeId is null || !clubes.ContainsKey(clubeId.Value)) continue;
                var chave = (atletaId, clubeId.Value);
                if (!vistos.Add(chave)) continue; // atleta repetido em dois elencos
                if (!estatisticas.TryGetValue(chave, out var e))
                    estatisticas[chave] = e = db.Estatisticas.Add(new EstatisticaTemporada { AtletaId = atletaId, ClubeId = clubeId.Value, CompeticaoId = ligaId, Temporada = temporada }).Entity;
                Preencher(e, s);
                e.AtualizadoEm = agora;
            }
        }
        await db.SaveChangesAsync(ct);

        // Partidas
        var jogos = (await api.Consultar("/fixtures", p, validade, ct)).GetProperty("response").EnumerateArray().ToList();
        var partidas = await db.Partidas.Where(x => x.CompeticaoId == ligaId && x.Temporada == temporada).ToDictionaryAsync(x => x.Id, ct);
        foreach (var f in jogos)
        {
            var id = Int(f, "fixture", "id")!.Value;
            if (!partidas.TryGetValue(id, out var partida))
                partidas[id] = partida = db.Partidas.Add(new Partida { Id = id, CompeticaoId = ligaId, Temporada = temporada }).Entity;
            partida.Data = DateTime.Parse(Texto(f, "fixture", "date")!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
            partida.Status = Texto(f, "fixture", "status", "short") ?? "";
            partida.Rodada = Texto(f, "league", "round");
            partida.MandanteId = Int(f, "teams", "home", "id") ?? 0;
            partida.VisitanteId = Int(f, "teams", "away", "id") ?? 0;
            partida.GolsMandante = Int(f, "goals", "home");
            partida.GolsVisitante = Int(f, "goals", "away");
        }
        await db.SaveChangesAsync(ct);
        await JuntarJogosCriadosSemPro(partidas, ct);

        if (comEscalacoes)
        {
            await ImportarEscalacoes(partidas.Values.Where(x => x.Encerrada && !x.EscalacoesImportadas).ToList(), null, ct);
            // Partidas com escalação de antes de guardarmos o treinador: a resposta está no cache, não gasta consulta
            await ImportarTreinadores(partidas.Values.Where(x => x.EscalacoesImportadas && !x.TreinadoresImportados).ToList(), ct);
            await ImportarEstatisticasDosJogos(partidas.Values.Where(x => x.Encerrada && !x.EstatisticasImportadas).ToList(), null, ct);
            // Jogos importados antes de lermos o xG: relê as estatísticas guardadas (sem validade = vem do cache, não gasta consulta)
            await ImportarEstatisticasDosJogos(partidas.Values.Where(x => x.EstatisticasImportadas && !x.XgLido).ToList(), null, ct);
            await ImportarDisputas(partidas.Values.Where(x => x.Status == "PEN" && !x.DisputaImportada).ToList(), null, ct);
            // Nos dias seguintes ao jogo o provedor ainda corrige escalação, treinador e estatísticas
            await Revisar(partidas.Values.Where(x => x.EscalacoesImportadas && x.Data > DateTime.UtcNow.AddDays(-3)).ToList(), TimeSpan.FromHours(12), ct);
            await RemoverLinhasDeOutroClube(ligaId, temporada, partidas.Values.ToList(), ct);
        }

        return new ResultadoImportacao(competicao.Nome, temporada, times.Count, vistos.Select(v => v.Item1).Distinct().Count(),
            vistos.Count, partidas.Count, partidas.Values.Count(x => x.EscalacoesImportadas));
    }

    /// <summary>
    /// O /players?team=&amp;season= às vezes devolve o atleta com os números de outro clube (achado em 09/12/2026: Tiquinho com 17 gols
    /// no Botafogo e no Santos em 2023, Dudu no Galo em 2023). Sai a linha com jogo como titular num clube em que o atleta não está
    /// em nenhuma escalação (titulares e reservas) da competição/temporada, desde que o clube tenha escalação em todos os jogos encerrados.
    /// As escalações vêm da resposta guardada: não gasta consulta.
    /// </summary>
    async Task RemoverLinhasDeOutroClube(int ligaId, int temporada, List<Partida> partidas, CancellationToken ct)
    {
        var encerradas = partidas.Where(p => p.Id > 0 && p.Encerrada).ToList();
        var relacionados = new HashSet<(int Clube, int Atleta)>();
        var jogosComEscalacao = new Dictionary<int, int>();
        foreach (var p in encerradas.Where(p => p.EscalacoesImportadas))
        {
            var times = (await api.Consultar("/fixtures/lineups", new Dictionary<string, object> { ["fixture"] = p.Id }, null, ct))
                .GetProperty("response").EnumerateArray().ToList();
            foreach (var (clubeId, atletas) in Relacionados(times))
            {
                jogosComEscalacao[clubeId] = jogosComEscalacao.GetValueOrDefault(clubeId) + 1;
                foreach (var a in atletas) relacionados.Add((clubeId, a));
            }
        }
        var jogosDoClube = encerradas.SelectMany(p => new[] { p.MandanteId, p.VisitanteId }).GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
        var linhas = await db.Estatisticas.Where(e => e.CompeticaoId == ligaId && e.Temporada == temporada && e.Titular > 0).ToListAsync(ct);
        var sair = LinhasDeOutroClube(linhas.Select(e => (e.AtletaId, e.ClubeId, e.Titular)), relacionados, jogosDoClube, jogosComEscalacao);
        if (sair.Count == 0) return;
        db.Estatisticas.RemoveRange(linhas.Where(e => sair.Contains((e.AtletaId, e.ClubeId))));
        await db.SaveChangesAsync(ct);
        log.LogInformation("  {Linhas} linhas de atleta em clube onde não jogou (provedor) removidas", sair.Count);
    }

    /// <summary>Clube → atletas da escalação (titulares e reservas), só de time com titulares informados.</summary>
    public static IEnumerable<(int Clube, List<int> Atletas)> Relacionados(List<JsonElement> times)
    {
        foreach (var t in times)
        {
            if (Int(t, "team", "id") is not { } clubeId || !t.TryGetProperty("startXI", out var tit) || tit.ValueKind != JsonValueKind.Array || tit.GetArrayLength() == 0) continue;
            var atletas = new List<int>();
            foreach (var lista in new[] { "startXI", "substitutes" })
            {
                if (!t.TryGetProperty(lista, out var l) || l.ValueKind != JsonValueKind.Array) continue;
                foreach (var x in l.EnumerateArray())
                    if (x.TryGetProperty("player", out var j) && Int(j, "id") is { } id) atletas.Add(id);
            }
            yield return (clubeId, atletas);
        }
    }

    /// <summary>As linhas (atleta, clube) a remover: titular ali, fora de todas as escalações, e clube com escalação em todo jogo.</summary>
    public static HashSet<(int Atleta, int Clube)> LinhasDeOutroClube(IEnumerable<(int Atleta, int Clube, int Titular)> linhas,
        HashSet<(int Clube, int Atleta)> relacionados, Dictionary<int, int> jogosDoClube, Dictionary<int, int> jogosComEscalacao) =>
        linhas.Where(l => l.Titular > 0
                          && jogosDoClube.GetValueOrDefault(l.Clube) is > 0 and var total
                          && jogosComEscalacao.GetValueOrDefault(l.Clube) >= total
                          && !relacionados.Contains((l.Clube, l.Atleta)))
            .Select(l => (l.Atleta, l.Clube)).ToHashSet();

    /// <summary>
    /// O Pro voltou e trouxe um jogo que a PitchAPI ou a Bzzoiro já tinham criado (id negativo, ver ColetarPartidas e ColetarAgenda):
    /// o que estava no jogo criado (palpite, roteiro, estatística, desempenhos, estilo) passa para o jogo do Pro, e o criado sai.
    /// </summary>
    async Task JuntarJogosCriadosSemPro(Dictionary<int, Partida> partidas, CancellationToken ct)
    {
        foreach (var criada in partidas.Values.Where(p => p.Id < 0).ToList())
        {
            var real = ColetaPitch.MesmoConfronto(partidas.Values.Where(p => p.Id > 0), criada.MandanteId, criada.VisitanteId, criada.Data);
            if (real is null) continue;
            int de = criada.Id, para = real.Id;
            if (!await db.Palpites.AnyAsync(x => x.PartidaId == para, ct)) await db.Palpites.Where(x => x.PartidaId == de).ExecuteUpdateAsync(u => u.SetProperty(x => x.PartidaId, para), ct);
            if (!await db.RoteirosPosJogo.AnyAsync(x => x.PartidaId == para, ct)) await db.RoteirosPosJogo.Where(x => x.PartidaId == de).ExecuteUpdateAsync(u => u.SetProperty(x => x.PartidaId, para), ct);
            if (!await db.EstatisticasPartida.AnyAsync(x => x.PartidaId == para, ct))
            {
                await db.EstatisticasPartida.Where(x => x.PartidaId == de).ExecuteUpdateAsync(u => u.SetProperty(x => x.PartidaId, para), ct);
                real.EstatisticasImportadas = criada.EstatisticasImportadas;
                real.XgLido = criada.XgLido;
            }
            if (!await db.DesempenhosAvancados.AnyAsync(x => x.PartidaId == para, ct))
            {
                await db.DesempenhosAvancados.Where(x => x.PartidaId == de).ExecuteUpdateAsync(u => u.SetProperty(x => x.PartidaId, para), ct);
                real.PitchImportada |= criada.PitchImportada;
            }
            if (!await db.EstilosNoJogo.AnyAsync(x => x.PartidaId == para, ct)) await db.EstilosNoJogo.Where(x => x.PartidaId == de).ExecuteUpdateAsync(u => u.SetProperty(x => x.PartidaId, para), ct);
            real.PitchId ??= criada.PitchId;
            real.BzzoiroId ??= criada.BzzoiroId;
            real.BzzoiroImportada |= criada.BzzoiroImportada;
            // o que não passou (o jogo do Pro já tinha) sai junto com o criado
            await db.Palpites.Where(x => x.PartidaId == de).ExecuteDeleteAsync(ct);
            await db.RoteirosPosJogo.Where(x => x.PartidaId == de).ExecuteDeleteAsync(ct);
            await db.EstatisticasPartida.Where(x => x.PartidaId == de).ExecuteDeleteAsync(ct);
            await db.DesempenhosAvancados.Where(x => x.PartidaId == de).ExecuteDeleteAsync(ct);
            await db.EstilosNoJogo.Where(x => x.PartidaId == de).ExecuteDeleteAsync(ct);
            db.Partidas.Remove(criada);
            await db.SaveChangesAsync(ct);
            partidas.Remove(de);
            log.LogInformation("  jogo criado sem o Pro ({De}) juntado ao do Pro ({Para})", de, para);
        }
    }

    /// <summary>
    /// Só os placares de uma competição/temporada (1 consulta): para medir a força das ligas pelos confrontos de copa de anos
    /// anteriores sem trazer elencos e estatísticas. Cria os clubes que faltarem; não mexe em jogo que já tenha escalação.
    /// </summary>
    public async Task<int> ImportarPlacares(int ligaId, int temporada, CancellationToken ct)
    {
        var liga = (await api.Consultar("/leagues", new Dictionary<string, object> { ["id"] = ligaId }, TimeSpan.FromDays(7), ct))
            .GetProperty("response").EnumerateArray().First();
        var competicao = await db.Competicoes.FindAsync([ligaId], ct) ?? db.Competicoes.Add(new Competicao { Id = ligaId }).Entity;
        competicao.Nome = Texto(liga, "league", "name") ?? $"Liga {ligaId}";
        competicao.Tipo = Texto(liga, "league", "type") ?? "";
        competicao.Pais = Texto(liga, "country", "name") ?? "";
        TimeSpan? validade = temporada >= DateTime.UtcNow.Year ? TimeSpan.FromHours(20) : null;
        var jogos = (await api.Consultar("/fixtures", new Dictionary<string, object> { ["league"] = ligaId, ["season"] = temporada }, validade, ct))
            .GetProperty("response").EnumerateArray().ToList();
        var clubes = await db.Clubes.ToDictionaryAsync(c => c.Id, ct);
        var partidas = await db.Partidas.Where(x => x.CompeticaoId == ligaId && x.Temporada == temporada).ToDictionaryAsync(x => x.Id, ct);
        foreach (var f in jogos)
        {
            foreach (var lado in new[] { "home", "away" })
            {
                var cid = Int(f, "teams", lado, "id") ?? 0;
                if (cid == 0 || clubes.ContainsKey(cid)) continue;
                clubes[cid] = db.Clubes.Add(new Clube { Id = cid, Nome = Texto(f, "teams", lado, "name") ?? $"Clube {cid}", Escudo = Texto(f, "teams", lado, "logo") }).Entity;
            }
            var id = Int(f, "fixture", "id")!.Value;
            if (!partidas.TryGetValue(id, out var partida))
                partidas[id] = partida = db.Partidas.Add(new Partida { Id = id, CompeticaoId = ligaId, Temporada = temporada }).Entity;
            partida.Data = DateTime.Parse(Texto(f, "fixture", "date")!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
            partida.Status = Texto(f, "fixture", "status", "short") ?? "";
            partida.Rodada = Texto(f, "league", "round");
            partida.MandanteId = Int(f, "teams", "home", "id") ?? 0;
            partida.VisitanteId = Int(f, "teams", "away", "id") ?? 0;
            partida.GolsMandante = Int(f, "goals", "home");
            partida.GolsVisitante = Int(f, "goals", "away");
        }
        await db.SaveChangesAsync(ct);
        return jogos.Count;
    }

    /// <summary>Apaga e importa de novo escalações, treinadores e estatísticas (respostas guardadas há mais que `validade` são buscadas de novo).</summary>
    public async Task Revisar(List<Partida> partidas, TimeSpan validade, CancellationToken ct)
    {
        if (partidas.Count == 0) return;
        var ids = partidas.Select(p => p.Id).ToList();
        await db.Escalacoes.Where(e => ids.Contains(e.PartidaId)).ExecuteDeleteAsync(ct);
        await db.TreinadoresNaPartida.Where(t => ids.Contains(t.PartidaId)).ExecuteDeleteAsync(ct);
        await db.EstatisticasPartida.Where(e => ids.Contains(e.PartidaId)).ExecuteDeleteAsync(ct);
        await ImportarEscalacoes(partidas, validade, ct);
        await ImportarEstatisticasDosJogos(partidas, validade, ct);
        // Lances (gols, cartões) também são corrigidos depois do jogo: renova a resposta guardada
        foreach (var p in partidas) await api.Consultar("/fixtures/events", new Dictionary<string, object> { ["fixture"] = p.Id }, validade, ct);
        await ImportarDisputas(partidas.Where(p => p.Status == "PEN").ToList(), validade, ct);
        log.LogInformation("  revisados {Partidas} jogos recentes", partidas.Count);
    }

    /// <summary>Um jogo específico, buscando tudo de novo no provedor (para correções feitas depois do apito final).</summary>
    public async Task ReimportarPartida(int partidaId, CancellationToken ct)
    {
        var partida = await db.Partidas.FirstOrDefaultAsync(p => p.Id == partidaId, ct) ?? throw new ArgumentException($"Partida {partidaId} não está na base");
        await Revisar([partida], TimeSpan.Zero, ct);
    }

    /// <summary>
    /// Placar e status de um jogo direto do provedor (sem esperar a atualização diária) e, se terminou, escalações, estatísticas
    /// e lances. Usado no pós-jogo, logo depois do apito final.
    /// </summary>
    public async Task<Partida?> AtualizarPartida(int partidaId, CancellationToken ct)
    {
        var partida = await db.Partidas.FirstOrDefaultAsync(p => p.Id == partidaId, ct);
        if (partida is null) return null;
        var f = (await api.Consultar("/fixtures", new Dictionary<string, object> { ["id"] = partidaId }, TimeSpan.Zero, ct))
            .GetProperty("response").EnumerateArray().FirstOrDefault();
        if (f.ValueKind != JsonValueKind.Object) return partida;
        partida.Status = Texto(f, "fixture", "status", "short") ?? partida.Status;
        partida.GolsMandante = Int(f, "goals", "home");
        partida.GolsVisitante = Int(f, "goals", "away");
        await db.SaveChangesAsync(ct);
        if (partida.Encerrada) await Revisar([partida], TimeSpan.Zero, ct);
        return partida;
    }

    async Task<int> ImportarEscalacoes(List<Partida> pendentes, TimeSpan? validade, CancellationToken ct)
    {
        var feitas = 0;
        foreach (var partida in pendentes)
        {
            // Partida encerrada fica guardada; jogos recentes são revisados (ver Revisar)
            var times = (await api.Consultar("/fixtures/lineups", new Dictionary<string, object> { ["fixture"] = partida.Id }, validade, ct))
                .GetProperty("response").EnumerateArray().ToList();
            var jaTem = await db.Escalacoes.Where(e => e.PartidaId == partida.Id).Select(e => e.AtletaId).ToListAsync(ct);
            var existentes = jaTem.ToHashSet();

            foreach (var t in times)
            {
                var esquema = Texto(t, "formation") ?? "";
                var clubeId = Int(t, "team", "id") ?? 0;
                if (!t.TryGetProperty("startXI", out var titulares) || titulares.ValueKind != JsonValueKind.Array) continue;
                foreach (var x in titulares.EnumerateArray())
                {
                    var j = x.GetProperty("player");
                    var atletaId = Int(j, "id");
                    if (atletaId is null || !existentes.Add(atletaId.Value)) continue;
                    var grade = Texto(j, "grid");
                    var posicao = FuncaoTatica.Identificar(esquema, grade);
                    if (posicao is null) continue;
                    db.Escalacoes.Add(new Escalacao
                    {
                        PartidaId = partida.Id, ClubeId = clubeId, AtletaId = atletaId.Value, Esquema = esquema, Grade = grade,
                        Setor = posicao.Setor, Lado = posicao.Lado, Funcao = posicao.Funcao,
                    });
                }
            }
            await RegistrarTreinadores(partida, times, ct);
            partida.EscalacoesImportadas = true;
            await db.SaveChangesAsync(ct);
            if (++feitas % 25 == 0) log.LogInformation("  escalações: {Feitas}/{Total}", feitas, pendentes.Count);
        }
        return feitas;
    }

    async Task ImportarTreinadores(List<Partida> pendentes, CancellationToken ct)
    {
        foreach (var partida in pendentes)
        {
            var times = (await api.Consultar("/fixtures/lineups", new Dictionary<string, object> { ["fixture"] = partida.Id }, null, ct))
                .GetProperty("response").EnumerateArray().ToList();
            await RegistrarTreinadores(partida, times, ct);
            await db.SaveChangesAsync(ct);
        }
        if (pendentes.Count > 0) log.LogInformation("  treinadores lidos de {Partidas} partidas", pendentes.Count);
    }

    Dictionary<int, Treinador>? treinadores;

    /// <summary>O treinador vem junto com a escalação de cada time ("coach": {id, name, photo}).</summary>
    async Task RegistrarTreinadores(Partida partida, List<JsonElement> times, CancellationToken ct)
    {
        treinadores ??= await db.Treinadores.ToDictionaryAsync(t => t.Id, ct);
        var jaTem = (await db.TreinadoresNaPartida.Where(t => t.PartidaId == partida.Id).Select(t => t.ClubeId).ToListAsync(ct)).ToHashSet();
        foreach (var t in times)
        {
            // Id 0 = treinador não informado pelo provedor
            if (Int(t, "team", "id") is not { } clubeId || Int(t, "coach", "id") is not ({ } treinadorId and > 0) || !jaTem.Add(clubeId)) continue;
            if (!treinadores.TryGetValue(treinadorId, out var treinador))
                treinadores[treinadorId] = treinador = db.Treinadores.Add(new Treinador { Id = treinadorId }).Entity;
            treinador.Nome = Texto(t, "coach", "name") ?? treinador.Nome;
            treinador.Foto = Texto(t, "coach", "photo") ?? treinador.Foto;
            db.TreinadoresNaPartida.Add(new TreinadorNaPartida { PartidaId = partida.Id, ClubeId = clubeId, TreinadorId = treinadorId });
        }
        partida.TreinadoresImportados = true;
    }

    /// <summary>Posse, finalizações, passes, faltas... de cada time na partida (base da análise de times).</summary>
    async Task ImportarEstatisticasDosJogos(List<Partida> pendentes, TimeSpan? validade, CancellationToken ct)
    {
        var feitas = 0;
        foreach (var partida in pendentes)
        {
            var times = (await api.Consultar("/fixtures/statistics", new Dictionary<string, object> { ["fixture"] = partida.Id }, validade, ct))
                .GetProperty("response").EnumerateArray().ToList();
            var existentes = await db.EstatisticasPartida.Where(e => e.PartidaId == partida.Id).ToDictionaryAsync(e => e.ClubeId, ct);

            foreach (var t in times)
            {
                if (Int(t, "team", "id") is not { } clubeId || !t.TryGetProperty("statistics", out var lista) || lista.ValueKind != JsonValueKind.Array) continue;
                var valores = LerEstatisticas(lista);
                if (valores.Count == 0) continue;
                if (!existentes.TryGetValue(clubeId, out var e))
                    existentes[clubeId] = e = db.EstatisticasPartida.Add(new EstatisticaPartida { PartidaId = partida.Id, ClubeId = clubeId }).Entity;
                int? V(string tipo) => valores.TryGetValue(tipo, out var v) ? v : null;
                e.Posse = V("Ball Possession");
                e.Finalizacoes = V("Total Shots");
                e.FinalizacoesNoAlvo = V("Shots on Goal");
                e.FinalizacoesNaArea = V("Shots insidebox");
                e.Escanteios = V("Corner Kicks");
                e.Faltas = V("Fouls");
                e.Impedimentos = V("Offsides");
                e.Amarelos = V("Yellow Cards");
                e.Vermelhos = V("Red Cards");
                e.Defesas = V("Goalkeeper Saves");
                e.Passes = V("Total passes");
                e.PassesCertos = V("Passes accurate");
                e.Xg = LerXg(lista);
            }
            partida.EstatisticasImportadas = true;
            partida.XgLido = true;
            await db.SaveChangesAsync(ct);
            if (++feitas % 25 == 0) log.LogInformation("  estatísticas dos jogos: {Feitas}/{Total}", feitas, pendentes.Count);
        }
    }

    /// <summary>Cobranças da disputa de pênaltis: nos lances, são gols com o comentário "Penalty Shootout".</summary>
    async Task ImportarDisputas(List<Partida> pendentes, TimeSpan? validade, CancellationToken ct)
    {
        foreach (var partida in pendentes)
        {
            var eventos = (await api.Consultar("/fixtures/events", new Dictionary<string, object> { ["fixture"] = partida.Id }, validade, ct))
                .GetProperty("response").EnumerateArray().ToList();
            await db.CobrancasDisputa.Where(c => c.PartidaId == partida.Id).ExecuteDeleteAsync(ct);
            db.CobrancasDisputa.AddRange(LerDisputa(partida.Id, eventos));
            partida.DisputaImportada = true;
            await db.SaveChangesAsync(ct);
        }
        if (pendentes.Count > 0) log.LogInformation("  disputas de pênaltis: {Jogos} jogos", pendentes.Count);
    }

    public static List<CobrancaDisputa> LerDisputa(int partidaId, List<JsonElement> eventos)
    {
        var ordem = 0;
        return eventos
            .Where(e => string.Equals(Texto(e, "type"), "Goal", StringComparison.OrdinalIgnoreCase)
                        && (Texto(e, "comments") ?? "").Contains("Shootout", StringComparison.OrdinalIgnoreCase))
            .Select(e => new CobrancaDisputa
            {
                PartidaId = partidaId, ClubeId = Int(e, "team", "id") ?? 0, AtletaId = Int(e, "player", "id"),
                Jogador = Texto(e, "player", "name") ?? "?", Ordem = ++ordem,
                Convertida = !string.Equals(Texto(e, "detail"), "Missed Penalty", StringComparison.OrdinalIgnoreCase),
            })
            .ToList();
    }

    /// <summary>{type: "expected_goals", value: "1.37"} → 1.37; nulo quando o provedor não calcula xG para a competição.</summary>
    public static double? LerXg(JsonElement lista)
    {
        foreach (var s in lista.EnumerateArray())
        {
            if (!string.Equals(Texto(s, "type"), "expected_goals", StringComparison.OrdinalIgnoreCase) || Caminho(s, ["value"]) is not { } v) continue;
            if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
            if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) return x;
        }
        return null;
    }

    /// <summary>[{type: "Ball Possession", value: "55%"}, {type: "Fouls", value: 12}] → tipo → número. Sem valor = não informado.</summary>
    public static Dictionary<string, int> LerEstatisticas(JsonElement lista)
    {
        var r = new Dictionary<string, int>();
        foreach (var s in lista.EnumerateArray())
        {
            if (Texto(s, "type") is not { } tipo || Caminho(s, ["value"]) is not { } v) continue;
            int? n = v.ValueKind switch
            {
                JsonValueKind.Number => (int)Math.Round(v.GetDouble()),
                JsonValueKind.String => int.TryParse(v.GetString()!.TrimEnd('%').Trim(), out var i) ? i : null,
                _ => null,
            };
            if (n is not null) r[tipo] = n.Value;
        }
        return r;
    }

    static void Preencher(EstatisticaTemporada e, JsonElement s)
    {
        e.PosicaoProvedor = Texto(s, "games", "position");
        e.Jogos = Int(s, "games", "appearences") ?? Int(s, "games", "lineups") ?? 0;
        e.Titular = Int(s, "games", "lineups") ?? 0;
        e.Minutos = Int(s, "games", "minutes") ?? 0;
        e.Gols = Int(s, "goals", "total") ?? 0;
        e.Assistencias = Int(s, "goals", "assists") ?? 0;
        e.GolsSofridos = Int(s, "goals", "conceded") ?? 0;
        e.Defesas = Int(s, "goals", "saves") ?? 0;
        e.Finalizacoes = Int(s, "shots", "total") ?? 0;
        e.FinalizacoesNoAlvo = Int(s, "shots", "on") ?? 0;
        e.Passes = Int(s, "passes", "total") ?? 0;
        e.PassesDecisivos = Int(s, "passes", "key") ?? 0;
        e.PrecisaoPasses = Int(s, "passes", "accuracy");
        e.Desarmes = Int(s, "tackles", "total") ?? 0;
        e.Bloqueios = Int(s, "tackles", "blocks") ?? 0;
        e.Interceptacoes = Int(s, "tackles", "interceptions") ?? 0;
        e.Duelos = Int(s, "duels", "total") ?? 0;
        e.DuelosGanhos = Int(s, "duels", "won") ?? 0;
        e.DriblesTentados = Int(s, "dribbles", "attempts") ?? 0;
        e.DriblesCertos = Int(s, "dribbles", "success") ?? 0;
        e.FaltasCometidas = Int(s, "fouls", "committed") ?? 0;
        e.FaltasSofridas = Int(s, "fouls", "drawn") ?? 0;
        e.Amarelos = Int(s, "cards", "yellow") ?? 0;
        e.Vermelhos = (Int(s, "cards", "red") ?? 0) + (Int(s, "cards", "yellowred") ?? 0);
        e.PenaltisConvertidos = Int(s, "penalty", "scored") ?? 0;
        e.PenaltisPerdidos = Int(s, "penalty", "missed") ?? 0;
        e.PenaltisDefendidos = Int(s, "penalty", "saved") ?? 0;
        e.PenaltisSofridos = Int(s, "penalty", "won") ?? 0;
        e.PenaltisCometidos = Int(s, "penalty", "commited") ?? 0;
    }

    static JsonElement? Caminho(JsonElement e, string[] caminho)
    {
        foreach (var parte in caminho)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(parte, out e)) return null;
        }
        return e.ValueKind == JsonValueKind.Null ? null : e;
    }

    static string? Texto(JsonElement e, params string[] caminho) => Caminho(e, caminho) is { } v
        ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText()
        : null;

    static int? Int(JsonElement e, params string[] caminho) => Caminho(e, caminho) switch
    {
        { ValueKind: JsonValueKind.Number } v => v.TryGetInt32(out var i) ? i : (int)Math.Round(v.GetDouble()),
        { ValueKind: JsonValueKind.String } v => int.TryParse(v.GetString(), out var i) ? i : null,
        _ => null,
    };

    /// <summary>"180 cm" → 180.</summary>
    static int? Medida(string? texto) =>
        int.TryParse(new string((texto ?? "").TakeWhile(char.IsDigit).ToArray()), out var v) && v > 0 ? v : null;
}
