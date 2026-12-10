using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Scout.Infrastructure.Provedor;

/// <summary>
/// Importa as rodadas novas uma vez por dia. Configuração:
///   SCOUT_ATUALIZAR=71:2026,72:2026,75:2026   (liga:temporada)
///   SCOUT_ATUALIZAR_HORA=6                      (hora de Brasília)
///   SCOUT_SEM_PRO=1                             (sem o Pro da API-Football: a PitchAPI cria os jogos que faltarem)
/// Sem SCOUT_ATUALIZAR, não faz nada (útil no ambiente local).
/// </summary>
public class AtualizacaoDiaria(IServiceScopeFactory escopos, IConfiguration config, ILogger<AtualizacaoDiaria> log) : BackgroundService
{
    static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static List<(int Liga, int Temporada)> Competicoes(string? texto) =>
        (texto ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split(':'))
            .Where(p => p.Length == 2 && int.TryParse(p[0], out _) && int.TryParse(p[1], out _))
            .Select(p => (int.Parse(p[0]), int.Parse(p[1])))
            .ToList();

    /// <summary>Ligas sem PitchAPI em que os atletas vêm da Bzzoiro (307 Arábia). A Ucrânia (333) não está em nenhuma das duas.</summary>
    public static readonly HashSet<int> LigasSoBzzoiro = [307];

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var competicoes = Competicoes(config["SCOUT_ATUALIZAR"]);
        if (competicoes.Count == 0) return;
        var hora = int.TryParse(config["SCOUT_ATUALIZAR_HORA"], out var h) ? h : 6;

        while (!ct.IsCancellationRequested)
        {
            var agora = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Brasilia);
            var proxima = new DateTimeOffset(agora.Date.AddHours(hora), agora.Offset);
            if (proxima <= agora) proxima = proxima.AddDays(1);
            log.LogInformation("Próxima atualização: {Quando:dd/MM HH:mm}", proxima);
            await Task.Delay(proxima - agora, ct);

            // sem o Pro, a API-Football grátis só responde 2022 a 2024: não gasta a cota (100/dia) em temporada que ela recusa
            foreach (var (liga, temporada) in competicoes.Where(c => config["SCOUT_SEM_PRO"] != "1" || PlanoGratis.Cobre(c.Temporada)))
            {
                try
                {
                    using var escopo = escopos.CreateScope();
                    var r = await escopo.ServiceProvider.GetRequiredService<Importador>().Importar(liga, temporada, true, ct);
                    log.LogInformation("Atualizado: {Competicao} {Temporada} ({Partidas} partidas)", r.Competicao, r.Temporada, r.PartidasComEscalacao);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogError(e, "Falha ao atualizar a liga {Liga}/{Temporada}", liga, temporada);
                }
            }
            // A agenda pela Bzzoiro: placar que o Pro não trouxe e, sem o Pro (SCOUT_SEM_PRO=1), os jogos marcados e as remarcações
            foreach (var (liga, temporada) in competicoes.Where(c => ColetaBzzoiro.LigasDaAgenda.ContainsKey(c.Liga)))
            {
                try
                {
                    using var escopo = escopos.CreateScope();
                    await escopo.ServiceProvider.GetRequiredService<ColetaBzzoiro>().ColetarAgenda(liga, temporada, 7, 45, config["SCOUT_SEM_PRO"] == "1", ct);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogError(e, "Falha na agenda da Bzzoiro {Liga}/{Temporada}", liga, temporada);
                }
            }
            // Depois da API-Football, o desempenho avançado na PitchAPI (só ligas que ela cobre; até 150 jogos por dia, ~300 consultas)
            foreach (var (liga, temporada) in competicoes.Where(c => PitchApi.Ligas.ContainsKey(c.Liga)))
            {
                try
                {
                    using var escopo = escopos.CreateScope();
                    var pitch = escopo.ServiceProvider.GetRequiredService<ColetaPitch>();
                    // placar e estatística do time quando o Pro não trouxe (com o Pro ativo, quase sempre não faz nada)
                    await pitch.ColetarPartidas(liga, temporada, 150, ct, config["SCOUT_SEM_PRO"] == "1"); // SCOUT_SEM_PRO=1: cria os jogos que o Pro não trouxe
                    await pitch.Coletar(liga, temporada, 150, ct);
                    await pitch.ColetarEstilos(liga, temporada, 150, ct); // métricas de time (pressão, recuperações altas...)
                    // quem a coleta deixou sem atleta: pelo id da fonte em outro jogo e o goleiro pela escalação
                    await escopo.ServiceProvider.GetRequiredService<ReligarDesempenhos>().Religar(ct);
                    // sem o Pro, a temporada do atleta (jogos, minutos, gols...) é a soma dos jogos coletados acima
                    if (config["SCOUT_SEM_PRO"] == "1")
                    {
                        await escopo.ServiceProvider.GetRequiredService<ColetaBzzoiro>().ColetarBuracos(liga, temporada, 40, ct); // jogo que a PitchAPI não tem
                        await escopo.ServiceProvider.GetRequiredService<ReligarDesempenhos>().Religar(ct);
                        // quem nunca passou pelo Pro (reforço, base): liga por transferência ou cria o atleta
                        await escopo.ServiceProvider.GetRequiredService<ReligarDesempenhos>().AtletasNovos(temporada, true, ct);
                        await escopo.ServiceProvider.GetRequiredService<TemporadaPelosJogos>().Somar(liga, temporada, true, ct);
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogError(e, "Falha na coleta da PitchAPI {Liga}/{Temporada}", liga, temporada);
                }
            }
            // Sem o Pro, liga que a PitchAPI não tem e a Bzzoiro tem (Arábia): o desempenho dos atletas jogo a jogo pela Bzzoiro
            if (config["SCOUT_SEM_PRO"] == "1")
                foreach (var (liga, temporada) in competicoes.Where(c => LigasSoBzzoiro.Contains(c.Liga)))
                {
                    try
                    {
                        using var escopo = escopos.CreateScope();
                        await escopo.ServiceProvider.GetRequiredService<ColetaBzzoiro>().ColetarBuracos(liga, temporada, 40, ct);
                        await escopo.ServiceProvider.GetRequiredService<ReligarDesempenhos>().Religar(ct);
                        await escopo.ServiceProvider.GetRequiredService<ReligarDesempenhos>().AtletasNovos(temporada, true, ct);
                        await escopo.ServiceProvider.GetRequiredService<TemporadaPelosJogos>().Somar(liga, temporada, true, ct);
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        log.LogError(e, "Falha nos atletas pela Bzzoiro {Liga}/{Temporada}", liga, temporada);
                    }
                }
            // Datas de nascimento que faltaram (Bzzoiro): sem data, o atleta fica fora das análises
            try
            {
                using var escopo = escopos.CreateScope();
                await escopo.ServiceProvider.GetRequiredService<ColetaBzzoiro>().PreencherNascimentos(competicoes.Max(c => c.Temporada), ct);
                // e o desempenho dos atletas nos jogos de copa (até 40 por dia)
                await escopo.ServiceProvider.GetRequiredService<ColetaBzzoiro>().ColetarCopas(competicoes.Max(c => c.Temporada), 40, ct);
                // e o valor de mercado (cada clube relido a cada 7 dias; até 60 clubes por dia)
                await escopo.ServiceProvider.GetRequiredService<ColetaBzzoiro>().PreencherValores(60, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Falha na coleta da Bzzoiro");
            }
        }
    }
}
