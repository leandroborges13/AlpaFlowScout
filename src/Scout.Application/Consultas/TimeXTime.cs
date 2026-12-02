using Microsoft.EntityFrameworkCore;
using Scout.Application.Analise;
using Scout.Domain;

namespace Scout.Application.Consultas;

// ---------- Time x time nos números do ano (backlog item 20: "Galo x Cruzeiro em 2026") ----------

/// <summary>
/// Um lado da comparação: o resumo do time na liga (posição, pontos, campanha, gols), o xG por jogo feito e sofrido (somado dos
/// atletas na PitchAPI, só nos jogos em que os dois times têm xG) e o melhor jogador pela nota, entre quem segue no elenco.
/// </summary>
public record LadoTimeXTime(ResumoTime Time, double? XgPorJogo, double? XgSofridoPorJogo, int JogosComXg, ResumoAtleta? Melhor);

/// <summary>Os dois times na mesma liga e temporada, os confrontos entre eles no ano (todas as competições) e o estilo de cada um.</summary>
public record TimeXTime(LadoTimeXTime A, LadoTimeXTime B, IReadOnlyList<ResumoPartida> Confrontos, EstiloNaLiga? EstiloA, EstiloNaLiga? EstiloB);

/// <summary>Sem competição/temporada: a liga do primeiro time (a mesma regra do painel do time).</summary>
public record ObterTimeXTime(int A, int B, int? CompeticaoId = null, int? Temporada = null) : IQuery<TimeXTime?>;

public class ObterTimeXTimeHandler(IScoutDb db, MotorDeAnalise motor, IQueryHandler<ObterTime, DetalheTime?> times,
    IQueryHandler<ObterEstiloNaLiga, EstiloNaLiga?> estilos) : IQueryHandler<ObterTimeXTime, TimeXTime?>
{
    /// <summary>Melhor jogador só entre quem jogou pelo menos isso dos minutos do mais usado do time (a nota de quem jogou pouco oscila).</summary>
    public const double MinutosMinimos = 0.4;

    public async Task<TimeXTime?> Handle(ObterTimeXTime q, CancellationToken ct)
    {
        if (await times.Handle(new ObterTime(q.A, q.CompeticaoId, q.Temporada), ct) is not { } a) return null;
        var (competicao, temporada) = (a.Resumo.CompeticaoId, a.Resumo.Temporada);
        if (await times.Handle(new ObterTime(q.B, competicao, temporada), ct) is not { } b) return null;

        // xG: soma dos atletas de cada time por jogo (PitchAPI), nos jogos da liga
        var xg = await (from d in db.DesempenhosAvancados.AsNoTracking()
                        join p in db.Partidas.AsNoTracking() on d.PartidaId equals p.Id
                        where p.CompeticaoId == competicao && p.Temporada == temporada && d.Fonte == "PitchAPI" && d.Xg != null
                        select new { d.PartidaId, d.ClubeId, d.Xg }).ToListAsync(ct);
        var porJogo = xg.GroupBy(x => (x.PartidaId, x.ClubeId)).Select(g => (g.Key.PartidaId, g.Key.ClubeId, Xg: g.Sum(x => x.Xg!.Value))).ToList();

        var linhas = (await motor.Analisar(competicao, temporada, ct))?.Linhas ?? [];
        var candidatos = linhas.Where(l => l.ClubeIds.Contains(q.A) || l.ClubeIds.Contains(q.B)).ToList();
        // o vínculo pelo clube do lado (como na prancheta): com os clubes todos da linha, quem trocou de time na temporada (Hulk,
        // Galo e Fluminense) contaria o clube novo como "o clube" e nunca sairia
        var vinculos = await ElencoAtual.Avaliar(db, candidatos.GroupBy(l => l.AtletaId)
            .ToDictionary(g => g.Key, g => g.First().ClubeIds.Contains(q.A) ? new[] { q.A } : [q.B]), ct);
        var fora = vinculos.Values.Where(v => !v.NoElenco).Select(v => v.AtletaId).ToHashSet();

        LadoTimeXTime Lado(DetalheTime t)
        {
            var (pro, contra, jogos) = Xg(porJogo, t.Resumo.Id);
            var melhor = Melhor(linhas, t.Resumo.Id, fora);
            return new LadoTimeXTime(t.Resumo, pro, contra, jogos, melhor is null ? null : Resumir.De(melhor));
        }

        var confrontos = await db.Partidas.AsNoTracking()
            .Where(p => p.Temporada == temporada && ((p.MandanteId == q.A && p.VisitanteId == q.B) || (p.MandanteId == q.B && p.VisitanteId == q.A)))
            .OrderBy(p => p.Data).ToListAsync(ct);
        var resumos = await ProcurarPartidasHandler.Resumir(db, confrontos.Where(p => p.Encerrada).ToList(), ct);

        return new TimeXTime(Lado(a), Lado(b), resumos,
            await estilos.Handle(new ObterEstiloNaLiga(q.A, competicao, temporada), ct),
            await estilos.Handle(new ObterEstiloNaLiga(q.B, competicao, temporada), ct));
    }

    /// <summary>
    /// xG feito e sofrido por jogo do time: só os jogos em que os dois lados têm xG (sem o rival, o sofrido sairia zero).
    /// Público para os testes.
    /// </summary>
    public static (double? Pro, double? Contra, int Jogos) Xg(IReadOnlyList<(int PartidaId, int ClubeId, double Xg)> porJogo, int clubeId)
    {
        var jogos = porJogo.GroupBy(x => x.PartidaId)
            .Select(g => (Pro: g.FirstOrDefault(x => x.ClubeId == clubeId), Rival: g.FirstOrDefault(x => x.ClubeId != clubeId)))
            .Where(j => j.Pro.ClubeId == clubeId && j.Rival.ClubeId != 0 && j.Rival.ClubeId != clubeId)
            .ToList();
        if (jogos.Count == 0) return (null, null, 0);
        return (Math.Round(jogos.Average(j => j.Pro.Xg), 2), Math.Round(jogos.Average(j => j.Rival.Xg), 2), jogos.Count);
    }

    /// <summary>
    /// Maior nota do time entre os jogadores de linha que seguem no elenco e jogaram ao menos 40% dos minutos do mais usado.
    /// Goleiro fica de fora: a nota dele mede outra coisa. Público para os testes.
    /// </summary>
    public static LinhaAnalise? Melhor(IReadOnlyList<LinhaAnalise> linhas, int clubeId, IReadOnlySet<int> fora)
    {
        var doTime = linhas.Where(l => l.ClubeIds.Contains(clubeId) && l.Setor != Setor.Goleiro && l.Nota is not null).ToList();
        if (doTime.Count == 0) return null;
        var corte = doTime.Max(l => l.Minutos) * MinutosMinimos;
        return doTime.Where(l => l.Minutos >= corte && !fora.Contains(l.AtletaId)).OrderByDescending(l => l.Nota).FirstOrDefault();
    }
}
