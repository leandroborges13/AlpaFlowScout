using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scout.Domain;
using Scout.Infrastructure.Dados;

namespace Scout.Infrastructure.Provedor;

/// <summary>Um número da temporada somada pelos jogos ao lado do que o Pro trouxe (para o comando `comparar-temporada`).</summary>
public record DiferencaTemporada(int AtletaId, string Nome, int ClubeId, string Campo, int Pro, int Somado);

public record ResultadoTemporadaPelosJogos(int Atletas, int Novos, int Gravados, List<DiferencaTemporada> Diferencas, int Comparados);

/// <summary>
/// Estatística da temporada do atleta somada jogo a jogo (backlog item 9, passo 3), para seguir sem o /players da API-Football Pro.
/// Fontes: desempenho por jogo da PitchAPI (ligas) e da Bzzoiro (copas), só de atleta ligado ao cadastro, e a tabela de escalações
/// para os jogos como titular. Cartões, gols sofridos, bloqueios e pênaltis vêm da resposta guardada (Bruto). Pênalti convertido a
/// fonte não separa do gol: fica como está (zero em atleta novo). Com o Pro ativo serve só para comparar (gravar = false).
/// </summary>
public class TemporadaPelosJogos(ScoutDbContext db, ILogger<TemporadaPelosJogos> log)
{
    public async Task<ResultadoTemporadaPelosJogos> Somar(int competicaoId, int temporada, bool gravar, CancellationToken ct)
    {
        var partidas = await db.Partidas.AsNoTracking()
            .Where(p => p.CompeticaoId == competicaoId && p.Temporada == temporada)
            .Select(p => new { p.Id, p.Status, p.Data }).ToListAsync(ct);
        // para comparar, só os jogos até a última leitura do Pro (depois dela o Pro ainda não somou)
        var ate = gravar ? DateTime.MaxValue
            : await db.Estatisticas.Where(e => e.CompeticaoId == competicaoId && e.Temporada == temporada)
                .MaxAsync(e => (DateTime?)e.AtualizadoEm, ct) ?? DateTime.MaxValue;
        var encerradas = partidas.Where(p => p.Status is "FT" or "AET" or "PEN" && p.Data < ate.ToUniversalTime().AddHours(-6)).Select(p => p.Id).ToList();

        // um desempenho por atleta e jogo (PitchAPI antes da Bzzoiro, se as duas tiverem o jogo)
        var desempenhos = (await db.DesempenhosAvancados.AsNoTracking()
                .Where(d => encerradas.Contains(d.PartidaId) && d.AtletaId != null && d.Minutos > 0).ToListAsync(ct))
            .GroupBy(d => (d.PartidaId, d.AtletaId))
            .Select(g => g.OrderBy(d => d.Fonte == "PitchAPI" ? 0 : 1).First())
            .ToList();
        var titulares = (await db.Escalacoes.AsNoTracking().Where(e => encerradas.Contains(e.PartidaId))
                .Select(e => new { e.AtletaId, e.ClubeId, e.PartidaId, e.Setor }).ToListAsync(ct))
            .GroupBy(e => (e.AtletaId, e.ClubeId))
            .ToDictionary(g => g.Key, g => (Jogos: g.Select(e => e.PartidaId).ToHashSet(), Setor: g.GroupBy(e => e.Setor).OrderByDescending(s => s.Count()).First().Key));

        // a última temporada que o Pro leu (foto de 04/12/2026, tabela estatisticas_pro): sem ela, a soma só dos jogos coletados
        // ficava abaixo da real onde a coleta jogo a jogo tem buraco (Rússia: 65% dos minutos). Base do Pro + jogos depois dela.
        var doPro = gravar ? await FotoDoPro(competicaoId, temporada, ct) : [];
        var dataDoJogo = partidas.ToDictionary(p => p.Id, p => p.Data);

        var existentes = await db.Estatisticas.Include(e => e.Atleta)
            .Where(e => e.CompeticaoId == competicaoId && e.Temporada == temporada)
            .ToDictionaryAsync(e => (e.AtletaId, e.ClubeId), ct);
        var agora = DateTime.UtcNow;
        var diferencas = new List<DiferencaTemporada>();
        int atletas = 0, novos = 0, gravados = 0, comparados = 0;

        foreach (var g in desempenhos.GroupBy(d => (AtletaId: d.AtletaId!.Value, d.ClubeId)))
        {
            atletas++;
            var tit = titulares.TryGetValue(g.Key, out var t) ? t : default;
            var somado = doPro.TryGetValue(g.Key, out var pro)
                ? Juntar(pro, Somar(g.Where(d => dataDoJogo[d.PartidaId] > pro.AtualizadoEm).ToList(), tit.Jogos))
                : Somar(g.ToList(), tit.Jogos);
            if (pro is not null) somado.GolsSofridos = GolsSofridosDoGoleiro(somado, g.ToList());
            existentes.TryGetValue(g.Key, out var atual);

            if (!gravar)
            {
                if (atual is null) { novos++; continue; }
                comparados++;
                diferencas.AddRange(Comparar(atual, somado).Select(c => new DiferencaTemporada(g.Key.AtletaId, atual.Atleta.Nome, g.Key.ClubeId, c.Campo, c.Pro, c.Somado)));
                continue;
            }
            if (atual is null)
            {
                if (!await db.Atletas.AnyAsync(a => a.Id == g.Key.AtletaId, ct)) continue;
                atual = db.Estatisticas.Add(new EstatisticaTemporada { AtletaId = g.Key.AtletaId, ClubeId = g.Key.ClubeId, CompeticaoId = competicaoId, Temporada = temporada }).Entity;
                existentes[g.Key] = atual;
                novos++;
            }
            Copiar(somado, atual);
            atual.PosicaoProvedor ??= tit.Jogos is null ? null : Posicao(tit.Setor);
            atual.AtualizadoEm = agora;
            gravados++;
        }
        if (gravar) await db.SaveChangesAsync(ct);
        log.LogInformation("Temporada pelos jogos {Competicao}/{Temporada}: {Atletas} atletas, {Novos} sem linha do Pro, {Gravados} gravados",
            competicaoId, temporada, atletas, novos, gravados);
        return new(atletas, novos, gravados, diferencas, comparados);
    }

    /// <summary>A foto do Pro, se a tabela existir (só no servidor; no banco local não há).</summary>
    async Task<Dictionary<(int, int), EstatisticaTemporada>> FotoDoPro(int competicaoId, int temporada, CancellationToken ct)
    {
        var existe = await db.Database.SqlQueryRaw<bool>("select to_regclass('public.estatisticas_pro') is not null as \"Value\"").SingleAsync(ct);
        if (!existe) return [];
        return (await db.Estatisticas.FromSqlRaw("select * from estatisticas_pro where competicao_id = {0} and temporada = {1}", competicaoId, temporada)
                .AsNoTracking().ToListAsync(ct))
            .GroupBy(e => (e.AtletaId, e.ClubeId)).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>A temporada do Pro mais os jogos coletados depois dela. A precisão de passe é a média pesada pelos passes. Público para os testes.</summary>
    public static EstatisticaTemporada Juntar(EstatisticaTemporada pro, EstatisticaTemporada depois)
    {
        var passes = pro.Passes + depois.Passes;
        var certos = (pro.PrecisaoPasses ?? 0) * pro.Passes + (depois.PrecisaoPasses ?? 0) * depois.Passes;
        var comPrecisao = (pro.PrecisaoPasses is null ? 0 : pro.Passes) + (depois.PrecisaoPasses is null ? 0 : depois.Passes);
        return new EstatisticaTemporada
        {
            PosicaoProvedor = pro.PosicaoProvedor,
            Jogos = pro.Jogos + depois.Jogos, Titular = pro.Titular + depois.Titular, Minutos = pro.Minutos + depois.Minutos,
            Gols = pro.Gols + depois.Gols, Assistencias = pro.Assistencias + depois.Assistencias,
            GolsSofridos = pro.GolsSofridos + depois.GolsSofridos, Defesas = pro.Defesas + depois.Defesas,
            Finalizacoes = pro.Finalizacoes + depois.Finalizacoes, FinalizacoesNoAlvo = pro.FinalizacoesNoAlvo + depois.FinalizacoesNoAlvo,
            Passes = passes, PassesDecisivos = pro.PassesDecisivos + depois.PassesDecisivos,
            PrecisaoPasses = comPrecisao > 0 ? Math.Round(certos / comPrecisao) : null,
            Desarmes = pro.Desarmes + depois.Desarmes, Bloqueios = pro.Bloqueios + depois.Bloqueios, Interceptacoes = pro.Interceptacoes + depois.Interceptacoes,
            Duelos = pro.Duelos + depois.Duelos, DuelosGanhos = pro.DuelosGanhos + depois.DuelosGanhos,
            DriblesTentados = pro.DriblesTentados + depois.DriblesTentados, DriblesCertos = pro.DriblesCertos + depois.DriblesCertos,
            FaltasCometidas = pro.FaltasCometidas + depois.FaltasCometidas, FaltasSofridas = pro.FaltasSofridas + depois.FaltasSofridas,
            Amarelos = pro.Amarelos + depois.Amarelos, Vermelhos = pro.Vermelhos + depois.Vermelhos,
            PenaltisConvertidos = pro.PenaltisConvertidos + depois.PenaltisConvertidos, PenaltisPerdidos = pro.PenaltisPerdidos + depois.PenaltisPerdidos,
            PenaltisDefendidos = pro.PenaltisDefendidos + depois.PenaltisDefendidos, PenaltisSofridos = pro.PenaltisSofridos + depois.PenaltisSofridos,
            PenaltisCometidos = pro.PenaltisCometidos + depois.PenaltisCometidos,
        };
    }

    /// <summary>
    /// A foto do Pro conta gols sofridos a menos (Série A 2026: 892, contra 1.011 nos placares; Everson 27, e foram 33). Para goleiro com
    /// todos os jogos coletados vale a soma jogo a jogo; com buraco na coleta, ou jogador de linha, fica o número do Pro. Público para os testes.
    /// </summary>
    public static int GolsSofridosDoGoleiro(EstatisticaTemporada temporada, List<DesempenhoAvancado> jogos) =>
        temporada.PosicaoProvedor == "Goalkeeper" && jogos.Count >= temporada.Jogos
            ? Math.Max(temporada.GolsSofridos, Somar(jogos, null).GolsSofridos)
            : temporada.GolsSofridos;

    /// <summary>Soma os jogos de um atleta por um clube. Titular = escalado como titular no jogo (tabela de escalações).</summary>
    public static EstatisticaTemporada Somar(List<DesempenhoAvancado> jogos, HashSet<int>? titular)
    {
        var e = new EstatisticaTemporada
        {
            Jogos = jogos.Count,
            Titular = titular is null ? 0 : jogos.Count(j => titular.Contains(j.PartidaId)),
            Minutos = jogos.Sum(j => j.Minutos),
            Gols = jogos.Sum(j => j.Gols),
            Assistencias = jogos.Sum(j => j.Assistencias),
            Defesas = jogos.Sum(j => j.Defesas),
            Finalizacoes = jogos.Sum(j => j.Finalizacoes),
            FinalizacoesNoAlvo = jogos.Sum(j => j.FinalizacoesNoAlvo),
            Passes = jogos.Sum(j => j.Passes),
            PassesDecisivos = jogos.Sum(j => j.ChancesCriadas),
            Desarmes = jogos.Sum(j => j.Desarmes),
            Interceptacoes = jogos.Sum(j => j.Interceptacoes),
            Duelos = jogos.Sum(j => j.DuelosGanhos + j.DuelosPerdidos),
            DuelosGanhos = jogos.Sum(j => j.DuelosGanhos),
            DriblesTentados = jogos.Sum(j => j.Dribles),
            DriblesCertos = jogos.Sum(j => j.DriblesCertos),
            FaltasCometidas = jogos.Sum(j => j.FaltasCometidas),
            FaltasSofridas = jogos.Sum(j => j.FaltasSofridas),
        };
        var passes = jogos.Sum(j => j.Passes);
        e.PrecisaoPasses = passes > 0 ? Math.Round(100m * jogos.Sum(j => j.PassesCertos) / passes) : null;
        foreach (var j in jogos)
        {
            var b = DoBruto(j);
            e.GolsSofridos += b.GetValueOrDefault("goals_conceded");
            e.Bloqueios += b.GetValueOrDefault("shot_blocks");
            e.Amarelos += b.GetValueOrDefault("yellow_cards");
            e.Vermelhos += b.GetValueOrDefault("red_cards");
            // o Pro não conta a finalização travada pelo adversário: a PitchAPI conta (blocked_shots)
            e.Finalizacoes -= Math.Min(j.Finalizacoes, b.GetValueOrDefault("blocked_shots"));
            e.PenaltisConvertidos += b.GetValueOrDefault("penalty_goals");
            e.PenaltisPerdidos += b.GetValueOrDefault("missed_penalty");
            e.PenaltisDefendidos += b.GetValueOrDefault("saved_penalties");
            e.PenaltisSofridos += b.GetValueOrDefault("penalties_won");
            e.PenaltisCometidos += b.GetValueOrDefault("conceded_penalties");
        }
        return e;
    }

    /// <summary>Os números do Bruto que a tabela não tem em coluna, com os nomes da PitchAPI (a Bzzoiro usa outros).</summary>
    static Dictionary<string, int> DoBruto(DesempenhoAvancado d)
    {
        var r = new Dictionary<string, int>();
        try
        {
            using var doc = JsonDocument.Parse(d.Bruto);
            if (d.Fonte == "PitchAPI")
            {
                if (!doc.RootElement.TryGetProperty("players", out var p) || p.ValueKind != JsonValueKind.Object) return r;
                foreach (var (k, v) in ColetaPitch.Valores(p)) r[k] = (int)Math.Round(v.Valor);
                // cartões pelos lances (ColetaPitch.Cartoes); jogo coletado antes disso fica sem
                if (doc.RootElement.TryGetProperty("cards", out var c) && c.ValueKind == JsonValueKind.Object)
                {
                    r["yellow_cards"] = c.TryGetProperty("yellow", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetInt32() : 0;
                    r["red_cards"] = c.TryGetProperty("red", out var v2) && v2.ValueKind == JsonValueKind.Number ? v2.GetInt32() : 0;
                    r["penalty_goals"] = c.TryGetProperty("penalty_goals", out var pg) && pg.ValueKind == JsonValueKind.Number ? pg.GetInt32() : 0;
                }
                return r;
            }
            int N(params string[] chaves)
            {
                foreach (var k in chaves)
                    if (doc.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number) return (int)Math.Round(v.GetDouble());
                return 0;
            }
            // a Bzzoiro dá gols sofridos a todos em campo: no Pro (e aqui) só o goleiro
            var goleiro = doc.RootElement.TryGetProperty("player", out var jogador) && jogador.ValueKind == JsonValueKind.Object
                && jogador.TryGetProperty("position", out var pos) && pos.ValueKind == JsonValueKind.String && pos.GetString() == "G";
            r["goals_conceded"] = goleiro ? N("goals_conceded", "goals_against") : 0;
            r["shot_blocks"] = N("blocked_scoring_attempt", "outfielder_block", "shot_blocks");
            r["yellow_cards"] = N("yellow_card", "yellow_cards");
            r["red_cards"] = N("red_card", "red_cards");
            r["missed_penalty"] = N("penalty_miss");
            r["saved_penalties"] = N("penalty_save");
            r["penalties_won"] = N("penalty_won");
            r["conceded_penalties"] = N("penalty_conceded");
        }
        catch (JsonException) { }
        return r;
    }

    static void Copiar(EstatisticaTemporada de, EstatisticaTemporada para)
    {
        para.Jogos = de.Jogos; para.Titular = de.Titular; para.Minutos = de.Minutos;
        para.Gols = de.Gols; para.Assistencias = de.Assistencias; para.GolsSofridos = de.GolsSofridos; para.Defesas = de.Defesas;
        para.Finalizacoes = de.Finalizacoes; para.FinalizacoesNoAlvo = de.FinalizacoesNoAlvo;
        para.Passes = de.Passes; para.PassesDecisivos = de.PassesDecisivos; para.PrecisaoPasses = de.PrecisaoPasses;
        para.Desarmes = de.Desarmes; para.Bloqueios = de.Bloqueios; para.Interceptacoes = de.Interceptacoes;
        para.Duelos = de.Duelos; para.DuelosGanhos = de.DuelosGanhos; para.DriblesTentados = de.DriblesTentados; para.DriblesCertos = de.DriblesCertos;
        para.FaltasCometidas = de.FaltasCometidas; para.FaltasSofridas = de.FaltasSofridas;
        para.Amarelos = de.Amarelos; para.Vermelhos = de.Vermelhos;
        // PitchAPI: pelos lances ("is_penalty"); a Bzzoiro não separa do gol. Zero na soma não apaga o número que já estava.
        if (de.PenaltisConvertidos > 0) para.PenaltisConvertidos = de.PenaltisConvertidos;
        para.PenaltisPerdidos = de.PenaltisPerdidos; para.PenaltisDefendidos = de.PenaltisDefendidos;
        para.PenaltisSofridos = de.PenaltisSofridos; para.PenaltisCometidos = de.PenaltisCometidos;
    }

    public static IEnumerable<(string Campo, int Pro, int Somado)> Comparar(EstatisticaTemporada pro, EstatisticaTemporada s)
    {
        yield return ("Jogos", pro.Jogos, s.Jogos);
        yield return ("Titular", pro.Titular, s.Titular);
        yield return ("Minutos", pro.Minutos, s.Minutos);
        yield return ("Gols", pro.Gols, s.Gols);
        yield return ("Assistências", pro.Assistencias, s.Assistencias);
        yield return ("Finalizações", pro.Finalizacoes, s.Finalizacoes);
        yield return ("No alvo", pro.FinalizacoesNoAlvo, s.FinalizacoesNoAlvo);
        yield return ("Passes", pro.Passes, s.Passes);
        yield return ("Passes decisivos", pro.PassesDecisivos, s.PassesDecisivos);
        yield return ("Desarmes", pro.Desarmes, s.Desarmes);
        yield return ("Interceptações", pro.Interceptacoes, s.Interceptacoes);
        yield return ("Duelos ganhos", pro.DuelosGanhos, s.DuelosGanhos);
        yield return ("Dribles certos", pro.DriblesCertos, s.DriblesCertos);
        yield return ("Faltas cometidas", pro.FaltasCometidas, s.FaltasCometidas);
        yield return ("Faltas sofridas", pro.FaltasSofridas, s.FaltasSofridas);
        yield return ("Defesas", pro.Defesas, s.Defesas);
        yield return ("Gols sofridos", pro.GolsSofridos, s.GolsSofridos);
        yield return ("Amarelos", pro.Amarelos, s.Amarelos);
        yield return ("Vermelhos", pro.Vermelhos, s.Vermelhos);
        yield return ("Pênaltis perdidos", pro.PenaltisPerdidos, s.PenaltisPerdidos);
        yield return ("Pênaltis defendidos", pro.PenaltisDefendidos, s.PenaltisDefendidos);
        yield return ("Pênaltis sofridos", pro.PenaltisSofridos, s.PenaltisSofridos);
        yield return ("Pênaltis cometidos", pro.PenaltisCometidos, s.PenaltisCometidos);
    }

    static string Posicao(Setor s) => s switch
    {
        Setor.Goleiro => "Goalkeeper",
        Setor.Defesa => "Defender",
        Setor.Meio => "Midfielder",
        _ => "Attacker",
    };
}
