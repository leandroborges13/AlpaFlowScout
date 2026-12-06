using Microsoft.EntityFrameworkCore;

namespace Scout.Application.Consultas;

// ---------- Nota jogo a jogo do atleta (item 26, tela 1: linha do tempo da nota) ----------

/// <summary>Um jogo da linha do tempo: a nota do jogo (a mesma da análise da partida) e os fatos públicos.</summary>
public record NotaNoJogo(int PartidaId, string Data, string Adversario, bool EmCasa, string Placar, int Minutos, double? Nota,
    int Gols, int Assistencias);

/// <summary>`Media`: média das notas dos jogos com nota. Jogos sem nota (pouco tempo em campo) ficam na lista com Nota nula.</summary>
public record NotasDoAtleta(int AtletaId, string Competicao, int Temporada, double? Media, IReadOnlyList<NotaNoJogo> Jogos);

/// <summary>Nota jogo a jogo na competição de mais minutos da temporada (a mesma do cartão), dos últimos `Limite` jogos.</summary>
public record ObterNotasPorJogo(int AtletaId, int? Temporada = null, int Limite = 20) : IQuery<NotasDoAtleta?>;

public class ObterNotasPorJogoHandler(IScoutDb db, IQueryHandler<AnalisarPartida, AnalisePartida?> analisar)
    : IQueryHandler<ObterNotasPorJogo, NotasDoAtleta?>
{
    public async Task<NotasDoAtleta?> Handle(ObterNotasPorJogo q, CancellationToken ct)
    {
        var principal = await db.Estatisticas.AsNoTracking()
            .Where(e => e.AtletaId == q.AtletaId && e.Minutos > 0 && (q.Temporada == null || e.Temporada == q.Temporada))
            .OrderByDescending(e => e.Temporada).ThenByDescending(e => e.Minutos)
            .Select(e => new { e.CompeticaoId, e.Temporada }).FirstOrDefaultAsync(ct);
        if (principal is null) return null;
        var competicao = await db.Competicoes.AsNoTracking().Where(c => c.Id == principal.CompeticaoId).Select(c => c.Nome).FirstAsync(ct);

        // Jogos em que ele entrou: titular (escalação) ou com minutos na PitchAPI (pega quem entrou do banco)
        var titular = db.Escalacoes.Where(e => e.AtletaId == q.AtletaId).Select(e => e.PartidaId);
        var comMinutos = db.DesempenhosAvancados.Where(d => d.AtletaId == q.AtletaId && d.Minutos > 0).Select(d => d.PartidaId);
        var partidas = await db.Partidas.AsNoTracking()
            .Where(p => p.CompeticaoId == principal.CompeticaoId && p.Temporada == principal.Temporada && p.GolsMandante != null
                        && (titular.Contains(p.Id) || comMinutos.Contains(p.Id)))
            .OrderByDescending(p => p.Data).Take(Math.Clamp(q.Limite, 1, 40)).ToListAsync(ct);

        var jogos = new List<NotaNoJogo>();
        foreach (var p in partidas.OrderBy(p => p.Data)) // um por vez: o DbContext não aceita consultas em paralelo
        {
            var a = await analisar.Handle(new AnalisarPartida(p.Id), ct);
            var d = a?.Desempenhos?.FirstOrDefault(x => x.AtletaId == q.AtletaId);
            if (a is null || d is null) continue;
            var emCasa = d.ClubeId == a.Partida.MandanteId;
            jogos.Add(new NotaNoJogo(p.Id, a.Partida.Data.ToString("yyyy-MM-dd"), emCasa ? a.Partida.Visitante : a.Partida.Mandante, emCasa,
                $"{a.Partida.GolsMandante} x {a.Partida.GolsVisitante}", d.Minutos, d.Nota is { } n ? Math.Round(n) : null, d.Gols, d.Assistencias));
        }
        return Montar(q.AtletaId, competicao, principal.Temporada, jogos);
    }

    /// <summary>Junta a lista e a média (sem banco, para os testes).</summary>
    public static NotasDoAtleta Montar(int atletaId, string competicao, int temporada, IReadOnlyList<NotaNoJogo> jogos)
    {
        var comNota = jogos.Where(j => j.Nota is not null).Select(j => j.Nota!.Value).ToList();
        return new NotasDoAtleta(atletaId, competicao, temporada, comNota.Count == 0 ? null : Math.Round(comNota.Average()), jogos);
    }
}
