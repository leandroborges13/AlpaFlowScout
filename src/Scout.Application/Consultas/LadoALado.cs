using Scout.Application.Analise;
using Scout.Domain;

namespace Scout.Application.Consultas;

// ---------- Lado a lado (cartão para vídeo: candidato x quem joga hoje; item 23.4 do backlog) ----------

/// <summary>
/// Uma linha da comparação: o número de cada um (por 90 min ou %) e o percentil no setor da liga dele.
/// `Vence`: "a", "b" ou nulo (empate ou falta o número). Decide pelo número (o que o vídeo mostra), invertido quando menos é melhor.
/// </summary>
public record LinhaLadoALado(string Chave, string Nome, bool Porcentagem, double? ValorA, double? PercentilA, double? ValorB, double? PercentilB, string? Vence);

/// <summary>`NotaA`/`NotaB`: na régua da Série A (atleta de liga de fora convertido; `EstimadaX`: liga com pouco confronto com a Série A).</summary>
public record LadoALado(ResumoAtleta A, ResumoAtleta B, double? NotaA, double? NotaB, bool EstimadaA, bool EstimadaB,
    IReadOnlyList<LinhaLadoALado> Linhas, string Explicacao);

public record ObterLadoALado(int AtletaA, int AtletaB, int? Temporada = null) : IQuery<LadoALado?>;

public class ObterLadoALadoHandler(IScoutDb db, MotorDeAnalise motor, ForcaDasLigas forca) : IQueryHandler<ObterLadoALado, LadoALado?>
{
    public async Task<LadoALado?> Handle(ObterLadoALado q, CancellationToken ct)
    {
        var linhas = await BuscarPorPerfilHandler.CarregarLinhas(db, motor, q.Temporada, null, ct, incluirExterior: true);
        // Como no painel e no cartão do atleta: se jogou mais de uma liga, a de mais minutos
        LinhaAnalise? Linha(int id) => linhas.Where(x => x.AtletaId == id).OrderByDescending(x => x.Minutos).FirstOrDefault();
        if (Linha(q.AtletaA) is not { } a || Linha(q.AtletaB) is not { } b) return null;

        var dasLigas = linhas.Where(x => x.CompeticaoId == a.CompeticaoId || x.CompeticaoId == b.CompeticaoId).ToList();
        var conversor = await forca.Conversor(dasLigas, x => x.Nota, ct);
        var forcas = conversor is null ? null : await forca.Obter(ct);
        double? Nota(LinhaAnalise l) => l.Nota is null ? null : Math.Round((conversor is null ? l.Nota : conversor(l, l.Nota)) ?? l.Nota.Value);
        bool Estimada(LinhaAnalise l) => forcas?.GetValueOrDefault(l.CompeticaoId)?.Estimativa ?? false;

        var vinculos = await ElencoAtual.Avaliar(db, new Dictionary<int, int[]> { [a.AtletaId] = a.ClubeIds, [b.AtletaId] = b.ClubeIds }, ct);
        var resumoA = Resumir.De(a) with { Situacao = vinculos.GetValueOrDefault(a.AtletaId)?.Situacao };
        var resumoB = Resumir.De(b) with { Situacao = vinculos.GetValueOrDefault(b.AtletaId)?.Situacao };

        var mesmaLiga = a.CompeticaoId == b.CompeticaoId && a.Temporada == b.Temporada;
        return new LadoALado(resumoA, resumoB, Nota(a), Nota(b), Estimada(a), Estimada(b), Comparar(a, b),
            mesmaLiga
                ? "Números por 90 minutos na mesma liga. A barra é o percentil entre os do mesmo setor com 450+ min."
                : $"Ligas diferentes ({a.Competicao} e {b.Competicao}): os números por 90 min são de cada liga, e a barra é o percentil no setor da liga de cada um. " +
                  "A nota no topo está na régua da Série A.");
    }

    /// <summary>As linhas do setor do primeiro atleta (o candidato), as mais importantes primeiro.</summary>
    public static List<LinhaLadoALado> Comparar(LinhaAnalise a, LinhaAnalise b) =>
        Chaves(a.Setor).Select(k => Linha(a, b, Catalogo.PorChave[k])).ToList();

    public static string[] Chaves(Setor setor) => setor switch
    {
        Setor.Goleiro => ["defesas90", "golsSofridos90", "precisaoPasses", "passes90"],
        Setor.Defesa => ["desarmes90", "interceptacoes90", "duelosGanhos90", "aproveitamentoDuelos", "passes90", "precisaoPasses", "passesDecisivos90", "faltasCometidas90"],
        Setor.Meio => ["passesDecisivos90", "assistencias90", "precisaoPasses", "dribles90", "desarmes90", "interceptacoes90", "duelosGanhos90", "gols90"],
        _ => ["gols90", "finalizacoesNoAlvo90", "aproveitamentoFinalizacoes", "assistencias90", "passesDecisivos90", "dribles90", "duelosGanhos90", "aproveitamentoDuelos"],
    };

    static LinhaLadoALado Linha(LinhaAnalise a, LinhaAnalise b, Indicador ind)
    {
        var porcentagem = ind.Chave.StartsWith("aproveitamento") || ind.Chave == "precisaoPasses";
        double? Valor(LinhaAnalise l) => (l.Valores.GetValueOrDefault(ind.Chave) ?? ind.Valor(l)) is { } v ? Math.Round(v, porcentagem ? 0 : 2) : null;
        double? Percentil(LinhaAnalise l) => l.Percentis.GetValueOrDefault(ind.Chave) is { } p ? Math.Round(p) : null;
        var va = Valor(a);
        var vb = Valor(b);
        string? vence = va is null || vb is null || va == vb ? null : (va > vb) != ind.Inverso ? "a" : "b";
        return new LinhaLadoALado(ind.Chave, ObterCartaoDoAtletaHandler.Rotulo(ind.Chave), porcentagem, va, Percentil(a), vb, Percentil(b), vence);
    }
}

// ---------- Comparação de 2 a 4 atletas (item 26, tela 2: a evolução do lado a lado) ----------

/// <summary>Um atleta na comparação: nota na régua da Série A, em quantas linhas vai melhor e o quanto parece com o primeiro.</summary>
public record AtletaNaComparacao(ResumoAtleta Atleta, double? Nota, bool Estimada, int Vence, double? SemelhancaComOPrimeiro, string? OutroSetor = null);

/// <summary>
/// Uma linha: o número de cada atleta (na ordem de `Atletas`) e o percentil no setor da liga de cada um. `Grupo`: "Fundamentais da
/// posição" (as do lado a lado) ou o bloco do cartão (Ataque, Passe...). `Vencedor`: índice de quem vai melhor, nulo no empate.
/// </summary>
public record LinhaComparacao(string Chave, string Nome, string Grupo, bool Porcentagem, bool Inverso, IReadOnlyList<double?> Valores,
    IReadOnlyList<double?> Percentis, int? Vencedor);

public record Comparacao(IReadOnlyList<AtletaNaComparacao> Atletas, IReadOnlyList<LinhaComparacao> Linhas, int LinhasDecididas, string Explicacao);

public record CompararAtletas(IReadOnlyList<int> Ids, int? Temporada = null) : IQuery<Comparacao?>;

public class CompararAtletasHandler(IScoutDb db, MotorDeAnalise motor, ForcaDasLigas forca) : IQueryHandler<CompararAtletas, Comparacao?>
{
    public const string Fundamentais = "Fundamentais da posição";

    public async Task<Comparacao?> Handle(CompararAtletas q, CancellationToken ct)
    {
        var ids = q.Ids.Distinct().Take(4).ToList();
        if (ids.Count < 2) return null;
        var linhas = await BuscarPorPerfilHandler.CarregarLinhas(db, motor, q.Temporada, null, ct, incluirExterior: true);
        var escolhidas = ids.Select(id => linhas.Where(x => x.AtletaId == id).OrderByDescending(x => x.Minutos).FirstOrDefault()).ToList();
        if (escolhidas.Any(x => x is null)) return null;
        var atletas = escolhidas.Select(x => x!).ToList();

        var ligas = atletas.Select(a => a.CompeticaoId).ToHashSet();
        var conversor = await forca.Conversor(linhas.Where(x => ligas.Contains(x.CompeticaoId)).ToList(), x => x.Nota, ct);
        var forcas = conversor is null ? null : await forca.Obter(ct);
        var vinculos = await ElencoAtual.Avaliar(db, atletas.ToDictionary(a => a.AtletaId, a => a.ClubeIds), ct);

        var comparacao = Montar(atletas);
        var chavesSetor = Catalogo.IndicadoresDoSetor(atletas[0].Setor);
        var resultado = atletas.Select((a, i) => new AtletaNaComparacao(
            Resumir.De(a) with { Situacao = vinculos.GetValueOrDefault(a.AtletaId)?.Situacao },
            a.Nota is null ? null : Math.Round((conversor is null ? a.Nota : conversor(a, a.Nota)) ?? a.Nota.Value),
            forcas?.GetValueOrDefault(a.CompeticaoId)?.Estimativa ?? false,
            comparacao.Count(l => l.Vencedor == i),
            i == 0 || a.Setor != atletas[0].Setor ? null : AtletasParecidosHandler.Semelhanca(atletas[0], a, chavesSetor) is { } s ? Math.Round(s) : null,
            a.Setor != atletas[0].Setor ? NomeDoSetor(a.Setor) : null)).ToList();

        var mesmaLiga = atletas.All(a => a.CompeticaoId == atletas[0].CompeticaoId && a.Temporada == atletas[0].Temporada);
        return new Comparacao(resultado, comparacao, comparacao.Count(l => l.Vencedor is not null),
            (mesmaLiga
                ? "Números por 90 minutos na mesma liga; o percentil é entre os do mesmo setor com 450+ min."
                : "Ligas diferentes: os números por 90 min são de cada liga e o percentil é no setor da liga de cada um. A nota no topo está na régua da Série A.")
            + (atletas.Any(a => a.Setor != atletas[0].Setor)
                ? $" Atenção: há atleta de outra posição; as linhas são as de {NomeDoSetor(atletas[0].Setor)} e o percentil de cada um é entre os da posição dele."
                : ""));
    }

    public static string NomeDoSetor(Setor setor) => setor switch
    {
        Setor.Goleiro => "goleiro",
        Setor.Defesa => "defensor",
        Setor.Meio => "meio-campista",
        _ => "atacante",
    };

    /// <summary>As linhas pelo setor do primeiro atleta: as fundamentais (as do lado a lado) e depois o resto dos blocos do cartão.</summary>
    public static List<LinhaComparacao> Montar(IReadOnlyList<LinhaAnalise> atletas)
    {
        var fundamentais = ObterLadoALadoHandler.Chaves(atletas[0].Setor);
        var grupos = fundamentais.Select(k => (Grupo: Fundamentais, Chave: k))
            .Concat(ObterCartaoDoAtletaHandler.Blocos(atletas[0].Setor).SelectMany(b => b.Chaves.Where(k => !fundamentais.Contains(k)).Select(k => (Grupo: b.Nome, Chave: k))));
        return grupos.Where(g => Catalogo.PorChave.ContainsKey(g.Chave)).Select(g => Linha(atletas, Catalogo.PorChave[g.Chave], g.Grupo))
            .Where(l => l.Valores.Count(v => v is not null) >= 2).ToList();
    }

    static LinhaComparacao Linha(IReadOnlyList<LinhaAnalise> atletas, Indicador ind, string grupo)
    {
        var porcentagem = ind.Chave.StartsWith("aproveitamento") || ind.Chave == "precisaoPasses";
        var valores = atletas.Select(l => (l.Valores.GetValueOrDefault(ind.Chave) ?? ind.Valor(l)) is { } v ? Math.Round(v, porcentagem ? 0 : 2) : (double?)null).ToList();
        var percentis = atletas.Select(l => l.Percentis.GetValueOrDefault(ind.Chave) is { } p ? Math.Round(p) : (double?)null).ToList();
        return new LinhaComparacao(ind.Chave, ObterCartaoDoAtletaHandler.Rotulo(ind.Chave), grupo, porcentagem, ind.Inverso, valores, percentis, Vencedor(valores, ind.Inverso));
    }

    /// <summary>Quem tem o melhor número (o menor, se menos é melhor); nulo se falta número a alguém ou se o melhor empata.</summary>
    public static int? Vencedor(IReadOnlyList<double?> valores, bool inverso)
    {
        if (valores.Any(v => v is null)) return null;
        var melhor = inverso ? valores.Min() : valores.Max();
        var indices = valores.Select((v, i) => (v, i)).Where(x => x.v == melhor).Select(x => x.i).ToList();
        return indices.Count == 1 ? indices[0] : null;
    }
}
