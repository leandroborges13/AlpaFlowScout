using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scout.Application.Consultas;
using Scout.Domain;
using Scout.Infrastructure.Dados;

namespace Scout.Infrastructure.Provedor;

/// <summary>Linha de desempenho por jogo que ficou sem atleta na coleta (o nome não casou com o cadastro).</summary>
public record SemLigacao(long Id, int PartidaId, int ClubeId, string Fonte, string JogadorFonteId, bool Goleiro);

public record ResultadoReligar(int SemLigacao, int PeloId, int PelaEscalacao, int PeloNome = 0);

/// <summary>Jogador da fonte ainda sem atleta: liga num atleta do cadastro (transferência), cria um novo ou fica na dúvida.</summary>
public record AtletaNovo(string Fonte, string JogadorFonteId, string Nome, int ClubeId, int Jogos, string Decisao, int? AtletaId);

/// <summary>
/// Liga depois o desempenho por jogo que a coleta deixou sem atleta (backlog item 9). Dois caminhos, sem chute pelo nome:
/// 1. o mesmo jogador da fonte (fonte + id dele) já ligado em outro jogo a um único atleta;
/// 2. goleiro: o goleiro da escalação daquele clube naquele jogo, se só sobra um ainda sem linha. A PitchAPI manda muitos goleiros
///    só com um nome ("Léo", "Marcelo", "Neto") que não casam com "Léo Jardim" — sem eles, defesas e gols sofridos da temporada
///    somada ficavam ~10% abaixo do Pro.
/// Depois do goleiro, o passo 1 roda de novo (o goleiro ligado num jogo liga os outros jogos dele).
/// 3. o nome, pela mesma regra da coleta (LigarNomes), contra o elenco do clube na temporada: vale para o atleta cuja estatística
///    chegou depois do jogo e para as melhorias da regra (11/12/2026: "Đ. Petrović" x "Djordje Petrović", 11 jogos sem ligação).
/// </summary>
public class ReligarDesempenhos(ScoutDbContext db, ILogger<ReligarDesempenhos> log)
{
    public async Task<ResultadoReligar> Religar(CancellationToken ct)
    {
        var linhas = await db.DesempenhosAvancados.Where(d => d.AtletaId == null)
            .Select(d => new { d.Id, d.PartidaId, d.ClubeId, d.Fonte, d.JogadorFonteId, d.Defesas, d.Bruto }).ToListAsync(ct);
        if (linhas.Count == 0) return new(0, 0, 0);
        var sem = linhas.Select(l => new SemLigacao(l.Id, l.PartidaId, l.ClubeId, l.Fonte, l.JogadorFonteId, EhGoleiro(l.Fonte, l.Defesas, l.Bruto))).ToList();

        var pids = sem.Select(s => s.JogadorFonteId).Distinct().ToList();
        var ligados = await db.DesempenhosAvancados.Where(d => d.AtletaId != null && pids.Contains(d.JogadorFonteId))
            .Select(d => new { d.Fonte, d.JogadorFonteId, AtletaId = d.AtletaId!.Value }).Distinct().ToListAsync(ct);
        var partidas = sem.Where(s => s.Goleiro).Select(s => s.PartidaId).Distinct().ToList();
        var goleiros = await db.Escalacoes.Where(e => partidas.Contains(e.PartidaId) && e.Setor == Setor.Goleiro)
            .Select(e => new { e.PartidaId, e.ClubeId, e.AtletaId }).ToListAsync(ct);
        var noJogo = await db.DesempenhosAvancados.Where(d => partidas.Contains(d.PartidaId) && d.AtletaId != null)
            .Select(d => new { d.PartidaId, d.Fonte, AtletaId = d.AtletaId!.Value }).ToListAsync(ct);

        var (decisoes, peloId, pelaEscalacao) = Decidir(sem,
            ligados.Select(l => (l.Fonte, l.JogadorFonteId, l.AtletaId)).ToList(),
            goleiros.Select(g => (g.PartidaId, g.ClubeId, g.AtletaId)).ToList(),
            noJogo.Select(n => (n.PartidaId, n.Fonte, n.AtletaId)).ToList());

        var resto = sem.Where(x => !decisoes.ContainsKey(x.Id)).Select(x => x.Id).ToList();
        var porNome = await PeloNome(resto, ct);
        foreach (var (id, atleta) in porNome) decisoes[id] = atleta;

        foreach (var grupo in decisoes.GroupBy(d => d.Value))
        {
            var ids = grupo.Select(g => g.Key).ToList();
            await db.DesempenhosAvancados.Where(d => ids.Contains(d.Id)).ExecuteUpdateAsync(s => s.SetProperty(d => d.AtletaId, grupo.Key), ct);
        }
        log.LogInformation("Religar: {Sem} linhas sem atleta; {PeloId} ligadas pelo id da fonte, {Escalacao} goleiros pela escalação e {Nome} pelo nome",
            sem.Count, peloId, pelaEscalacao, porNome.Count);
        return new(sem.Count, peloId, pelaEscalacao, porNome.Count);
    }

    /// <summary>
    /// Sem o Pro (item 9), o atleta que nunca passou por ele (reforço, garoto da base) não existe no cadastro e os jogos dele ficam
    /// sem dono. Para cada jogador da fonte ainda sem atleta na temporada: se o nome casa com um único atleta do cadastro inteiro
    /// (forte: nome igual ou sobrenome + inicial), liga nele (é transferência); se não casa com ninguém, cria o atleta com id
    /// negativo (como os jogos criados sem o Pro); na dúvida, nada. Com `criar` falso, só diz o que faria. A data de nascimento
    /// vem depois pela Bzzoiro (PreencherNascimentos), e até lá o atleta fica fora das análises (regra dos 18).
    /// </summary>
    public async Task<List<AtletaNovo>> AtletasNovos(int temporada, bool criar, CancellationToken ct)
    {
        var linhas = await (from d in db.DesempenhosAvancados
                            join p in db.Partidas on d.PartidaId equals p.Id
                            where d.AtletaId == null && p.Temporada == temporada && d.Minutos > 0
                            select new { d.Id, d.Fonte, d.JogadorFonteId, d.Nome, d.ClubeId, p.Data }).ToListAsync(ct);
        if (linhas.Count == 0) return [];
        var cadastro = (await db.Atletas.AsNoTracking().Select(a => new { a.Id, a.Nome, a.NomeCompleto }).ToListAsync(ct))
            .Select(a => (a.Id, a.Nome, a.NomeCompleto)).ToList();
        var indice = Indice(cadastro);
        var proximo = Math.Min(0, cadastro.Count == 0 ? 0 : cadastro.Min(a => a.Id)) - 1;

        var r = new List<AtletaNovo>();
        // PitchAPI antes: o nome curto dela vira o Nome; o jogador da Bzzoiro (nome completo) depois casa com ele
        foreach (var g in linhas.GroupBy(l => (l.Fonte, l.JogadorFonteId)).OrderBy(g => g.Key.Fonte == "PitchAPI" ? 0 : 1))
        {
            var nome = g.GroupBy(l => l.Nome).OrderByDescending(n => n.Count()).First().Key;
            var clube = g.OrderByDescending(l => l.Data).First().ClubeId;
            var (decisao, atletaId) = DecidirNovo(nome, indice);
            if (decisao == "criar")
            {
                atletaId = proximo--;
                if (criar)
                {
                    db.Atletas.Add(new Atleta { Id = atletaId.Value, Nome = nome, AtualizadoEm = DateTime.UtcNow });
                    await db.SaveChangesAsync(ct);
                }
                Adicionar(indice, (atletaId.Value, nome, null));
            }
            if (criar && atletaId is { } a)
            {
                var ids = g.Select(l => l.Id).ToList();
                await db.DesempenhosAvancados.Where(d => ids.Contains(d.Id)).ExecuteUpdateAsync(s => s.SetProperty(d => d.AtletaId, a), ct);
            }
            r.Add(new AtletaNovo(g.Key.Fonte, g.Key.JogadorFonteId, nome, clube, g.Select(l => l.Id).Count(), decisao, atletaId));
        }
        log.LogInformation("Atletas novos {Temporada}: {Ligar} ligados por transferência, {Criar} criados, {Duvida} na dúvida{Simulacao}",
            temporada, r.Count(x => x.Decisao == "ligar"), r.Count(x => x.Decisao == "criar"), r.Count(x => x.Decisao == "dúvida"),
            criar ? "" : " (simulação)");
        return r;
    }

    /// <summary>Índice do cadastro por palavra do nome (≥ 3 letras), para não comparar com todos os atletas.</summary>
    public static Dictionary<string, List<(int Id, string Nome, string? Completo)>> Indice(IEnumerable<(int Id, string Nome, string? Completo)> cadastro)
    {
        var i = new Dictionary<string, List<(int, string, string?)>>();
        foreach (var a in cadastro) Adicionar(i, a);
        return i;
    }

    static void Adicionar(Dictionary<string, List<(int Id, string Nome, string? Completo)>> i, (int Id, string Nome, string? Completo) a)
    {
        foreach (var t in LigarNomes.Tokens(a.Nome).Concat(LigarNomes.Tokens(a.Completo)).Where(t => t.Length >= 3).Distinct())
            (i.TryGetValue(t, out var l) ? l : i[t] = []).Add(a);
    }

    /// <summary>"ligar" (um só atleta com ligação forte), "criar" (ninguém parecido) ou "dúvida".</summary>
    public static (string Decisao, int? AtletaId) DecidirNovo(string nome, Dictionary<string, List<(int Id, string Nome, string? Completo)>> indice)
    {
        var tokens = LigarNomes.Tokens(nome).Where(t => t.Length >= 3).ToList();
        if (tokens.Count == 0) return ("dúvida", null); // "Neto", "Léo": curto demais para criar alguém
        var candidatos = tokens.SelectMany(t => indice.GetValueOrDefault(t) ?? []).DistinctBy(c => c.Id).ToList();
        var pontos = candidatos.Select(c => (c.Id, Forca: LigarNomes.Forca(nome, c.Nome, c.Completo))).Where(x => x.Forca > 0).ToList();
        // nome de uma palavra ("Léo") que aparece em alguém do cadastro ("Léo Jardim") pode ser apelido dele: não cria
        if (pontos.Count == 0) return tokens.Count == 1 && candidatos.Count > 0 ? ("dúvida", null) : ("criar", null);
        var melhor = pontos.Max(x => x.Forca);
        var ids = pontos.Where(x => x.Forca == melhor).Select(x => x.Id).Distinct().ToList();
        // no cadastro inteiro (não só no clube) só o nome igual, com nome e sobrenome: "Palacios" ou "Yago" casam com gente demais
        return melhor == 3 && tokens.Count >= 2 && ids.Count == 1 ? ("ligar", ids[0]) : ("dúvida", null);
    }

    /// <summary>
    /// Passo 3: o nome da linha contra os atletas com estatística no clube naquela temporada (LigarNomes.Ligar; na dúvida, não liga).
    /// O atleta que já tem outra linha da mesma fonte no jogo fica de fora: dois nomes no mesmo atleta é sinal de troca.
    /// </summary>
    async Task<Dictionary<long, int>> PeloNome(List<long> ids, CancellationToken ct)
    {
        var r = new Dictionary<long, int>();
        if (ids.Count == 0) return r;
        var linhas = await (from d in db.DesempenhosAvancados
                            join p in db.Partidas on d.PartidaId equals p.Id
                            where ids.Contains(d.Id)
                            select new { d.Id, d.PartidaId, d.ClubeId, d.Fonte, d.Nome, d.JogadorFonteId, p.Temporada }).ToListAsync(ct);
        var clubes = linhas.Select(l => l.ClubeId).Distinct().ToList();
        var temporadas = linhas.Select(l => l.Temporada).Distinct().ToList();
        var elenco = await (from e in db.Estatisticas
                            join a in db.Atletas on e.AtletaId equals a.Id
                            where clubes.Contains(e.ClubeId) && temporadas.Contains(e.Temporada)
                            select new { e.ClubeId, e.Temporada, a.Id, a.Nome, a.NomeCompleto }).Distinct().ToListAsync(ct);
        var porClube = elenco.GroupBy(e => (e.ClubeId, e.Temporada))
            .ToDictionary(g => g.Key, g => g.Select(e => (e.Id, e.Nome, e.NomeCompleto)).Distinct().ToList());
        var partidas = linhas.Select(l => l.PartidaId).Distinct().ToList();
        var ocupados = (await db.DesempenhosAvancados.Where(d => partidas.Contains(d.PartidaId) && d.AtletaId != null)
            .Select(d => new { d.PartidaId, d.Fonte, AtletaId = d.AtletaId!.Value }).ToListAsync(ct))
            .Select(o => (o.PartidaId, o.Fonte, o.AtletaId)).ToHashSet();
        // atleta que já é de outro jogador da mesma fonte não muda de dono pelo nome ("A. Angulo" é do Anderson Angulo, não do
        // Junior Alexis Hernández Angulo; os dois Danilos do mesmo clube)
        var candidatosIds = porClube.Values.SelectMany(c => c.Select(x => x.Id)).Distinct().ToList();
        var donos = (await db.DesempenhosAvancados.Where(d => d.AtletaId != null && candidatosIds.Contains(d.AtletaId!.Value))
                .Select(d => new { d.Fonte, AtletaId = d.AtletaId!.Value, d.JogadorFonteId }).Distinct().ToListAsync(ct))
            .GroupBy(d => (d.Fonte, d.AtletaId)).ToDictionary(g => g.Key, g => g.Select(x => x.JogadorFonteId).ToHashSet());
        foreach (var l in linhas)
        {
            if (!porClube.TryGetValue((l.ClubeId, l.Temporada), out var candidatos)) continue;
            if (LigarNomes.Ligar(l.Nome, candidatos) is not int a || ocupados.Contains((l.PartidaId, l.Fonte, a))) continue;
            if (donos.TryGetValue((l.Fonte, a), out var dono) && !dono.Contains(l.JogadorFonteId)) continue;
            (donos.TryGetValue((l.Fonte, a), out var d2) ? d2 : donos[(l.Fonte, a)] = []).Add(l.JogadorFonteId);
            r[l.Id] = a; ocupados.Add((l.PartidaId, l.Fonte, a));
        }
        return r;
    }

    /// <summary>Decide o atleta de cada linha (id da linha → atleta). Na dúvida, não liga.</summary>
    public static (Dictionary<long, int> Decisoes, int PeloId, int PelaEscalacao) Decidir(
        IReadOnlyList<SemLigacao> sem,
        IReadOnlyList<(string Fonte, string JogadorFonteId, int AtletaId)> ligados,
        IReadOnlyList<(int PartidaId, int ClubeId, int AtletaId)> goleirosEscalados,
        IReadOnlyList<(int PartidaId, string Fonte, int AtletaId)> jaNoJogo)
    {
        var porPid = ligados.GroupBy(l => (l.Fonte, l.JogadorFonteId)).ToDictionary(g => g.Key, g => g.Select(x => x.AtletaId).ToHashSet());
        var ocupados = jaNoJogo.Select(j => (j.PartidaId, j.Fonte, j.AtletaId)).ToHashSet();
        var r = new Dictionary<long, int>();
        int peloId = 0, pelaEscalacao = 0;

        void PeloId()
        {
            foreach (var s in sem.Where(s => !r.ContainsKey(s.Id)))
                if (porPid.TryGetValue((s.Fonte, s.JogadorFonteId), out var atletas) && atletas.Count == 1)
                {
                    var a = atletas.First();
                    if (ocupados.Contains((s.PartidaId, s.Fonte, a))) continue; // o atleta já tem outra linha neste jogo: algo está trocado
                    r[s.Id] = a; ocupados.Add((s.PartidaId, s.Fonte, a)); peloId++;
                }
        }

        PeloId();
        // goleiro: o da escalação do clube no jogo que ainda não tem linha; dois goleiros sem linha no mesmo clube e jogo = não liga
        foreach (var jogo in sem.Where(s => s.Goleiro && !r.ContainsKey(s.Id)).GroupBy(s => (s.PartidaId, s.ClubeId, s.Fonte)))
        {
            if (jogo.Count() != 1) continue;
            var livres = goleirosEscalados.Where(g => g.PartidaId == jogo.Key.PartidaId && g.ClubeId == jogo.Key.ClubeId)
                .Select(g => g.AtletaId).Distinct().Where(a => !ocupados.Contains((jogo.Key.PartidaId, jogo.Key.Fonte, a))).ToList();
            if (livres.Count != 1) continue;
            var s = jogo.First();
            r[s.Id] = livres[0]; ocupados.Add((s.PartidaId, s.Fonte, livres[0])); pelaEscalacao++;
            // o mesmo jogador da fonte nos outros jogos
            if (!porPid.ContainsKey((s.Fonte, s.JogadorFonteId))) porPid[(s.Fonte, s.JogadorFonteId)] = [livres[0]];
        }
        PeloId();
        return (r, peloId, pelaEscalacao);
    }

    /// <summary>Goleiro pela resposta guardada: defesa feita, gols sofridos na PitchAPI (só goleiro tem) ou posição "G" na Bzzoiro.</summary>
    public static bool EhGoleiro(string fonte, int defesas, string bruto)
    {
        if (defesas > 0) return true;
        try
        {
            using var doc = JsonDocument.Parse(bruto);
            if (fonte == "PitchAPI")
                return doc.RootElement.TryGetProperty("players", out var p) && p.ValueKind == JsonValueKind.Object
                    && ColetaPitch.Valores(p).ContainsKey("goals_conceded");
            return doc.RootElement.TryGetProperty("player", out var j) && j.ValueKind == JsonValueKind.Object
                && j.TryGetProperty("position", out var pos) && pos.ValueKind == JsonValueKind.String && pos.GetString() == "G";
        }
        catch (JsonException) { return false; }
    }
}
