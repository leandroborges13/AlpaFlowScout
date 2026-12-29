using System.Globalization;
using System.Text;

namespace Scout.Application.Consultas;

/// <summary>
/// Busca tolerante por nome: "Atlético MG" acha "Atletico-MG" e "Eduardo Domingues" acha "Eduardo Domínguez".
/// Ignora acento, maiúscula, pontuação e palavras curtas ("o", "de"); aceita uma letra de diferença em palavras longas.
/// </summary>
public static class BuscaPorNome
{
    static readonly HashSet<string> Ignoradas = ["de", "da", "do", "das", "dos", "e", "o", "a", "fc", "ec", "sc", "clube", "time", "tecnico", "treinador"];

    /// <summary>Apelidos de torcida que não têm nada do nome oficial (os ambíguos, como "Leão" e "Tricolor", ficam de fora).</summary>
    static readonly Dictionary<string, string> Apelidos = new()
    {
        ["galo"] = "Atletico MG", ["timao"] = "Corinthians", ["mengao"] = "Flamengo", ["verdao"] = "Palmeiras",
        ["peixe"] = "Santos", ["raposa"] = "Cruzeiro", ["fogao"] = "Botafogo", ["furacao"] = "Athletico PR",
        ["vozao"] = "Ceara", ["colorado"] = "Internacional", ["imortal"] = "Gremio", ["vascao"] = "Vasco",
        ["coxa"] = "Coritiba", ["bugre"] = "Guarani", ["macaca"] = "Ponte Preta", ["dragao"] = "Atletico GO", ["papao"] = "Paysandu",
    };

    /// <summary>"Galo" → "Atletico MG". Sem apelido conhecido, devolve a busca como veio.</summary>
    /// <summary>Apelidos de treinador usados pela torcida e no canal ("Barba" = Eduardo Domínguez).</summary>
    static readonly Dictionary<string, string> ApelidosDeTreinador = new() { ["barba"] = "Dominguez" };

    public static string TraduzirApelidoDeTreinador(string busca)
    {
        var palavras = Palavras(busca);
        return palavras.Count == 1 && ApelidosDeTreinador.TryGetValue(palavras[0], out var nome) ? nome : busca;
    }

    public static string TraduzirApelido(string busca)
    {
        var palavras = Palavras(busca);
        return palavras.Count == 1 && Apelidos.TryGetValue(palavras[0], out var oficial) ? oficial : busca;
    }

    /// <summary>Quantas palavras da busca aparecem no nome (0 = não combina).</summary>
    public static int Pontuar(string busca, string nome)
    {
        var termos = Palavras(busca);
        var palavras = Palavras(nome);
        if (termos.Count == 0 || palavras.Count == 0) return 0;
        var acertos = termos.Where(t => palavras.Any(p => Combina(t, p))).ToList();
        // Só uma palavra curta em comum ("mg", "sp") não basta
        return acertos.Count == 0 || (acertos.All(a => a.Length < 4) && acertos.Count < termos.Count) ? 0 : acertos.Count;
    }

    /// <summary>
    /// Pontos de um atleta para a busca: as palavras que combinam, mais a inicial do cadastro ("K. Pascini" conta "Kauã" pelo K) e
    /// um desempate para o sobrenome (a última palavra da busca). Sem isso, "Kauã Pascini" empatava com todo atleta chamado Kauã.
    /// </summary>
    public static double PontuarAtleta(string busca, string nome, string? completo)
    {
        var base_ = Pontuar(busca, $"{nome} {completo}");
        if (base_ == 0) return 0;
        var termos = Palavras(busca);
        var palavras = Palavras($"{nome} {completo}");
        var iniciais = System.Text.RegularExpressions.Regex.Matches(nome, @"(?<![\p{L}])(\p{L})\.").Select(m => char.ToLowerInvariant(m.Groups[1].Value.Normalize(NormalizationForm.FormD)[0])).ToHashSet();
        // Com o nome completo no cadastro a inicial já está escrita por extenso: o "J." de Jahnoah Markelo não vale como "João"
        iniciais.RemoveWhere(i => Palavras(completo ?? "").Any(p => p[0] == i));
        double pontos = base_;
        foreach (var t in termos.Where(t => !palavras.Any(p => Combina(t, p))))
            if (iniciais.Contains(t[0])) pontos += 0.8;
        if (termos.Count > 1 && palavras.Any(p => Combina(termos[^1], p))) pontos += 0.5;
        return pontos;
    }

    /// <summary>
    /// Os atletas que combinam com o nome, sem quem fica um ponto (uma palavra) ou mais atrás do melhor. Com "João Marcelo" no banco,
    /// o "J. Markelo" (uma letra de diferença) não entra na lista: ele era do mesmo clube da pista e virava a resposta.
    /// </summary>
    public static List<(T Item, double Pontos)> MelhoresAtletas<T>(IEnumerable<T> atletas, string busca, Func<T, string> nome, Func<T, string?> completo)
    {
        var achados = atletas.Select(a => (Item: a, Pontos: PontuarAtleta(busca, nome(a), completo(a)))).Where(x => x.Pontos > 0)
            .OrderByDescending(x => x.Pontos).ToList();
        return achados.TakeWhile(x => x.Pontos > achados[0].Pontos - 1).ToList();
    }

    /// <summary>Os itens que combinam com a busca, do mais parecido para o menos.</summary>
    public static IEnumerable<T> Filtrar<T>(IEnumerable<T> itens, string busca, Func<T, string> nome) =>
        itens.Select(i => (i, pontos: Pontuar(busca, nome(i))))
            .Where(x => x.pontos > 0)
            .OrderByDescending(x => x.pontos)
            .Select(x => x.i);

    static bool Combina(string termo, string palavra) =>
        termo == palavra
        || (termo.Length >= 3 && palavra.StartsWith(termo))
        || (palavra.Length >= 3 && termo.StartsWith(palavra))
        || (termo.Length >= 5 && palavra.Length >= 5 && Distancia(termo, palavra) <= 1);

    public static List<string> Palavras(string texto)
    {
        var semAcento = new StringBuilder();
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                semAcento.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        return semAcento.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= 2 && !Ignoradas.Contains(p))
            .Distinct()
            .ToList();
    }

    /// <summary>Distância de edição (Levenshtein).</summary>
    static int Distancia(string a, string b)
    {
        var anterior = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var atual = new int[b.Length + 1];
            atual[0] = i;
            for (var j = 1; j <= b.Length; j++)
                atual[j] = Math.Min(Math.Min(atual[j - 1] + 1, anterior[j] + 1), anterior[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            anterior = atual;
        }
        return anterior[b.Length];
    }
}
