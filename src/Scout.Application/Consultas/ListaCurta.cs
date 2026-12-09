using Microsoft.EntityFrameworkCore;
using Scout.Application.Analise;
using Scout.Domain;

namespace Scout.Application.Consultas;

// ---------- Lista curta e time sombra (backlog item 26, tela 4) ----------

/// <summary>Um aviso sobre o alvo. `Tipo`: "jogou", "vai-jogar", "contrato" ou "saiu".</summary>
public record AlertaDoAlvo(string Tipo, string Texto);

/// <summary>Um jogo do alvo: a data, os dois times e o placar (nulo antes do jogo); `Titular` só vale para o que já foi.</summary>
public record JogoDoAlvo(int PartidaId, DateTime Data, string Mandante, string Visitante, int? GolsMandante, int? GolsVisitante, bool? Titular);

/// <summary>
/// Um alvo com o que se sabe dele hoje: o resumo da temporada mais recente (nulo quando ainda não tem minutos para a nota), a
/// nota na régua da Série A, o último e o próximo jogo e os alertas.
/// </summary>
public record AlvoNaLista(int AtletaId, string Nome, string? Foto, string Posicao, int Ordem, string? Anotacao, DateTime AtualizadoEm,
    ResumoAtleta? Atleta, double? NotaSerieA, long? ValorMercado, DateOnly? ContratoAte, JogoDoAlvo? UltimoJogo, JogoDoAlvo? ProximoJogo,
    IReadOnlyList<AlertaDoAlvo> Alertas);

public record ListaCurta(IReadOnlyList<string> Posicoes, IReadOnlyList<AlvoNaLista> Alvos);

public record ObterListaCurta(int UsuarioId) : IQuery<ListaCurta>;

public class ObterListaCurtaHandler(IScoutDb db, MotorDeAnalise motor, ForcaDasLigas forca) : IQueryHandler<ObterListaCurta, ListaCurta>
{
    /// <summary>Janela dos alertas de jogo: jogou nos últimos 7 dias ou joga nos próximos 7.</summary>
    public const int DiasDeAlerta = 7;

    public async Task<ListaCurta> Handle(ObterListaCurta q, CancellationToken ct)
    {
        var alvos = await db.Alvos.AsNoTracking().Where(a => a.UsuarioId == q.UsuarioId).ToListAsync(ct);
        if (alvos.Count == 0) return new ListaCurta(AlvoDaLista.Posicoes, []);
        var ids = alvos.Select(a => a.AtletaId).ToList();
        var atletas = await db.Atletas.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);

        // a temporada mais recente de cada um (a de mais minutos, se jogou duas ligas)
        var linhas = await BuscarPorPerfilHandler.CarregarLinhas(db, motor, null, null, ct, incluirExterior: true);
        var deles = linhas.Where(l => ids.Contains(l.AtletaId))
            .GroupBy(l => l.AtletaId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.Temporada).ThenByDescending(l => l.Minutos).First());
        var ligas = deles.Values.Select(l => l.CompeticaoId).ToHashSet();
        var conversor = deles.Count == 0 ? null : await forca.Conversor(linhas.Where(l => ligas.Contains(l.CompeticaoId)).ToList(), l => l.Nota, ct);

        // último jogo: titular na escalação ou minutos em campo (quem entrou do banco)
        var titular = await (from e in db.Escalacoes.AsNoTracking()
                             join p in db.Partidas.AsNoTracking() on e.PartidaId equals p.Id
                             where ids.Contains(e.AtletaId)
                             select new { e.AtletaId, e.ClubeId, Partida = p, Titular = true }).ToListAsync(ct);
        var entrou = await (from d in db.DesempenhosAvancados.AsNoTracking()
                            join p in db.Partidas.AsNoTracking() on d.PartidaId equals p.Id
                            where d.AtletaId != null && ids.Contains(d.AtletaId.Value) && d.Minutos > 0
                            select new { AtletaId = d.AtletaId!.Value, d.ClubeId, Partida = p, Titular = false }).ToListAsync(ct);
        var ultimos = titular.Concat(entrou)
            .GroupBy(j => j.AtletaId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(j => j.Partida.Data).ThenByDescending(j => j.Titular).First());

        // próximo jogo do clube atual (o do último jogo; sem jogo, o da linha da análise)
        var agora = DateTime.UtcNow;
        var clubeAtual = ids.ToDictionary(id => id, id => ultimos.TryGetValue(id, out var u) ? u.ClubeId
            : deles.TryGetValue(id, out var l) && l.ClubeIds.Length > 0 ? l.ClubeIds[^1] : (int?)null);
        var clubes = clubeAtual.Values.OfType<int>().Distinct().ToList();
        var proximas = await db.Partidas.AsNoTracking()
            .Where(p => p.Data > agora && (clubes.Contains(p.MandanteId) || clubes.Contains(p.VisitanteId)))
            .OrderBy(p => p.Data).Take(clubes.Count * 4 + 10).ToListAsync(ct);

        var idsClubes = ultimos.Values.SelectMany(u => new[] { u.Partida.MandanteId, u.Partida.VisitanteId })
            .Concat(proximas.SelectMany(p => new[] { p.MandanteId, p.VisitanteId })).Distinct().ToList();
        var nomes = await db.Clubes.AsNoTracking().Where(c => idsClubes.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        string Nome(int id) => nomes.GetValueOrDefault(id, "?");

        var vinculos = await ElencoAtual.Avaliar(db, deles.ToDictionary(d => d.Key, d => d.Value.ClubeIds), ct);
        var hoje = DateOnly.FromDateTime(agora);

        var resultado = alvos.Select(a =>
        {
            var atleta = atletas.GetValueOrDefault(a.AtletaId);
            var linha = deles.GetValueOrDefault(a.AtletaId);
            double? serieA = linha?.Nota is { } n ? Math.Round((conversor is null ? n : conversor(linha, n)) ?? n) : null;
            var resumo = linha is null ? null : Resumir.De(linha) with { Situacao = vinculos.GetValueOrDefault(a.AtletaId)?.Situacao };
            JogoDoAlvo? ultimo = ultimos.TryGetValue(a.AtletaId, out var u)
                ? new JogoDoAlvo(u.Partida.Id, u.Partida.Data, Nome(u.Partida.MandanteId), Nome(u.Partida.VisitanteId), u.Partida.GolsMandante, u.Partida.GolsVisitante, u.Titular)
                : null;
            JogoDoAlvo? proximo = clubeAtual[a.AtletaId] is { } c && proximas.FirstOrDefault(p => p.MandanteId == c || p.VisitanteId == c) is { } pj
                ? new JogoDoAlvo(pj.Id, pj.Data, Nome(pj.MandanteId), Nome(pj.VisitanteId), null, null, null)
                : null;
            var contrato = atleta?.ContratoAte;
            return new AlvoNaLista(a.AtletaId, atleta?.Nome ?? $"Atleta {a.AtletaId}", atleta?.Foto, a.Posicao, a.Ordem, a.Anotacao, a.AtualizadoEm,
                resumo, serieA, atleta?.ValorMercado, contrato, ultimo, proximo,
                Alertas(ultimo, proximo, contrato, resumo?.Situacao, agora, hoje));
        })
        .OrderBy(a => Array.IndexOf(AlvoDaLista.Posicoes, a.Posicao)).ThenBy(a => a.Ordem == 0 ? 9 : a.Ordem).ThenByDescending(a => a.NotaSerieA)
        .ToList();
        return new ListaCurta(AlvoDaLista.Posicoes, resultado);
    }

    /// <summary>Os alertas do alvo (público para os testes).</summary>
    public static List<AlertaDoAlvo> Alertas(JogoDoAlvo? ultimo, JogoDoAlvo? proximo, DateOnly? contratoAte, string? situacao, DateTime agora, DateOnly hoje)
    {
        var lista = new List<AlertaDoAlvo>();
        if (situacao is not null) lista.Add(new("saiu", char.ToUpper(situacao[0]) + situacao[1..]));
        if (ultimo is not null && ultimo.Data <= agora && ultimo.Data >= agora.AddDays(-DiasDeAlerta))
            lista.Add(new("jogou", $"Jogou em {Brasilia(ultimo.Data):dd/MM}: {ultimo.Mandante} {ultimo.GolsMandante}x{ultimo.GolsVisitante} {ultimo.Visitante}" +
                (ultimo.Titular == true ? " (titular)" : " (entrou)")));
        if (proximo is not null && proximo.Data <= agora.AddDays(DiasDeAlerta))
            lista.Add(new("vai-jogar", $"Joga {Brasilia(proximo.Data):dd/MM 'às' HH:mm}: {proximo.Mandante} x {proximo.Visitante}"));
        if (contratoAte is { } fim)
        {
            if (fim < hoje) lista.Add(new("contrato", $"Contrato terminou em {fim:MM/yyyy}: conferir se renovou (pode estar livre)"));
            else if (fim <= hoje.AddMonths(12)) lista.Add(new("contrato", $"Último ano de contrato (até {fim:MM/yyyy}): pode sair barato ou de graça"));
        }
        return lista;
    }

    static DateTime Brasilia(DateTime utc) => utc.AddHours(-3);
}

/// <summary>Põe o atleta na lista curta do usuário, ou muda a posição, a ordem ou a anotação dele.</summary>
public record SalvarAlvo(int UsuarioId, int AtletaId, string Posicao, int Ordem, string? Anotacao) : ICommand<string?>;

public class SalvarAlvoHandler(IScoutDb db) : ICommandHandler<SalvarAlvo, string?>
{
    /// <summary>Devolve o erro para mostrar ao usuário, ou nulo quando salvou.</summary>
    public async Task<string?> Handle(SalvarAlvo c, CancellationToken ct)
    {
        if (!AlvoDaLista.Posicoes.Contains(c.Posicao)) return "Posição desconhecida.";
        if (c.Ordem is < 0 or > 3) return "A ordem vai de 0 (só observar) a 3.";
        if (c.Anotacao is { Length: > 2000 }) return "Anotação com mais de 2.000 caracteres.";
        if (!await db.Atletas.AnyAsync(a => a.Id == c.AtletaId, ct)) return "Atleta não encontrado.";
        var agora = DateTime.UtcNow;
        var alvo = await db.Alvos.FirstOrDefaultAsync(a => a.UsuarioId == c.UsuarioId && a.AtletaId == c.AtletaId, ct);
        if (alvo is null)
            alvo = db.Alvos.Add(new AlvoDaLista { UsuarioId = c.UsuarioId, AtletaId = c.AtletaId, CriadoEm = agora }).Entity;
        alvo.Posicao = c.Posicao;
        alvo.Ordem = c.Ordem;
        alvo.Anotacao = string.IsNullOrWhiteSpace(c.Anotacao) ? null : c.Anotacao.Trim();
        alvo.AtualizadoEm = agora;
        await db.SaveChangesAsync(ct);
        return null;
    }
}

public record RemoverAlvo(int UsuarioId, int AtletaId) : ICommand<bool>;

public class RemoverAlvoHandler(IScoutDb db) : ICommandHandler<RemoverAlvo, bool>
{
    public async Task<bool> Handle(RemoverAlvo c, CancellationToken ct)
    {
        var alvo = await db.Alvos.FirstOrDefaultAsync(a => a.UsuarioId == c.UsuarioId && a.AtletaId == c.AtletaId, ct);
        if (alvo is null) return false;
        db.Alvos.Remove(alvo);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
