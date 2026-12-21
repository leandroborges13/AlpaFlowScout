// Coleta de dados da API-Football para o banco do Scout e administração.
//   dotnet run --project src/Scout.Coleta -- importar <liga> <temporada> [--sem-escalacoes]
//   dotnet run --project src/Scout.Coleta -- cota
//   dotnet run --project src/Scout.Coleta -- placares <liga> <temporada>   (só os placares; ex.: 13 2025 e 11 2025 para a força das ligas)
//   dotnet run --project src/Scout.Coleta -- migrar
//   dotnet run --project src/Scout.Coleta -- criar-usuario <email> <nome>   (pede a senha no terminal)
//   dotnet run --project src/Scout.Coleta -- remover-usuario <email>
//   dotnet run --project src/Scout.Coleta -- reimportar-partida <id>   (busca de novo escalação, estatísticas e lances)
//   dotnet run --project src/Scout.Coleta -- sem-nascimento   (atletas com 450+ min na liga sem data de nascimento)
//   dotnet run --project src/Scout.Coleta -- nascimento <id> <aaaa-mm-dd> <fonte>   (data de fonte pública, ex.: "site do clube")
//   dotnet run --project src/Scout.Coleta -- atleta <nome>   (o que a base tem do atleta)
//   dotnet run --project src/Scout.Coleta -- pitch <liga> <temporada> [max]   (desempenho avançado jogo a jogo pela PitchAPI)
//   dotnet run --project src/Scout.Coleta -- temporada-jogos <liga> <temporada> [gravar]   (temporada do atleta somada jogo a jogo; sem gravar, compara com o Pro)
//   dotnet run --project src/Scout.Coleta -- atletas-novos <temporada> [criar]   (sem o Pro: liga por transferência ou cria o atleta)
//   dotnet run --project src/Scout.Coleta -- religar   (desempenho por jogo sem atleta: pelo id da fonte e o goleiro pela escalação)
//   dotnet run --project src/Scout.Coleta -- buracos-bzzoiro <liga> <temporada> [max]   (jogos de liga que a PitchAPI não tem, pela Bzzoiro)
//   dotnet run --project src/Scout.Coleta -- cartoes-pitch <liga> <temporada> [max]   (cartões pelos lances nos jogos já coletados da PitchAPI)
//   dotnet run --project src/Scout.Coleta -- pitch-estilos <liga> <temporada> [max]   (métricas de time jogo a jogo: pressão, recuperações altas)
//   dotnet run --project src/Scout.Coleta -- estilo <clube>   (estilo do time na liga: pressão, recuperações altas, com o ranking)
//   dotnet run --project src/Scout.Coleta -- comentar <partida> [time]   (os pontos do "Comentar o jogo", com a frase pronta)
//   dotnet run --project src/Scout.Coleta -- trajetorias [max]   (guarda a trajetória com números dos candidatos de mercado; antes do fim do Pro)
//   dotnet run --project src/Scout.Coleta -- cartao <atleta>   (o cartão do atleta em texto, com o bloco avançado da PitchAPI)
//   dotnet run --project src/Scout.Coleta -- json cartao|estilo|atleta <id>   (o JSON da API, sem login, para gerar cartões fora do site)
//   dotnet run --project src/Scout.Coleta -- nascimentos-bzzoiro <temporada>   (data de nascimento de quem está sem, pela Bzzoiro)
//   dotnet run --project src/Scout.Coleta -- copas-bzzoiro <temporada> [max]   (desempenho dos atletas nos jogos de copa, pela Bzzoiro)
//   dotnet run --project src/Scout.Coleta -- valores-bzzoiro [max-clubes]   (valor de mercado e fim de contrato, pela Bzzoiro)
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Scout.Application;
using Scout.Infrastructure;
using Scout.Infrastructure.Dados;
using Scout.Infrastructure.Provedor;

ArquivoEnv.Carregar();
var builder = Host.CreateApplicationBuilder();
builder.Logging.AddFilter("Microsoft", LogLevel.Warning).AddFilter("System.Net.Http", LogLevel.Warning).AddFilter("Polly", LogLevel.Warning);
builder.Services.AddScoutApplication(); // consultas usadas pelos comandos (ex.: comentar)
builder.Services.AddScoutInfrastructure(builder.Configuration);
// O chat só para o comando "chat" (conferir uma conversa pelo terminal); sem a chave, os outros comandos seguem normais
if (builder.Configuration["OPENAI_API_KEY"] is { Length: > 0 } chaveIa)
    builder.Services.AddChatClient(_ => new OpenAI.OpenAIClient(chaveIa).GetChatClient(builder.Configuration["OPENAI_MODEL"] ?? "gpt-4.1-mini").AsIChatClient())
        .UseFunctionInvocation();
using var host = builder.Build();
using var escopo = host.Services.CreateScope();
var sp = escopo.ServiceProvider;
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    switch (args.FirstOrDefault())
    {
        case "migrar":
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            Console.WriteLine("Banco atualizado.");
            break;

        case "cota":
            Console.WriteLine($"Consultas hoje: {await sp.GetRequiredService<ApiFootballClient>().UsadasHoje(cts.Token)}");
            break;

        case "importar" when args.Length >= 3 && int.TryParse(args[1], out var liga) && int.TryParse(args[2], out var temporada):
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            var r = await sp.GetRequiredService<Importador>().Importar(liga, temporada, !args.Contains("--sem-escalacoes"), cts.Token);
            Console.WriteLine($"{r.Competicao} {r.Temporada}: {r.Clubes} clubes, {r.Atletas} atletas, {r.Partidas} partidas ({r.PartidasComEscalacao} com escalação)");
            Console.WriteLine($"Consultas hoje: {await sp.GetRequiredService<ApiFootballClient>().UsadasHoje(cts.Token)}");
            break;

        case "placares" when args.Length >= 3 && int.TryParse(args[1], out var ligaPl) && int.TryParse(args[2], out var temporadaPl):
            // só os placares (ex.: Libertadores 13 e Sul-Americana 11 de 2025, para a força das ligas)
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            Console.WriteLine($"{await sp.GetRequiredService<Importador>().ImportarPlacares(ligaPl, temporadaPl, cts.Token)} jogos. Consultas hoje: {await sp.GetRequiredService<ApiFootballClient>().UsadasHoje(cts.Token)}");
            break;

        case "pitch" when args.Length >= 3 && int.TryParse(args[1], out var ligaP) && int.TryParse(args[2], out var temporadaP):
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            var maxP = args.Length >= 4 && int.TryParse(args[3], out var m) ? m : 400;
            var rp = await sp.GetRequiredService<ColetaPitch>().Coletar(ligaP, temporadaP, maxP, cts.Token);
            Console.WriteLine($"PitchAPI: {rp.Jogos} jogos, {rp.Ligados}/{rp.Atletas} atletas ligados ao cadastro, {rp.SemPar} jogos sem par na base");
            break;

        case "partidas-pitch" when args.Length >= 3 && int.TryParse(args[1], out var ligaJ) && int.TryParse(args[2], out var temporadaJ):
        {
            // placar e estatística do time pela PitchAPI (item 9: seguir sem o Pro da API-Football)
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            var maxJ = args.Length >= 4 && int.TryParse(args[3], out var mj) ? mj : 400;
            // "criar" no fim cria os jogos que faltam na base (só sem o Pro); sem ele, só mostra quais seriam
            var rj = await sp.GetRequiredService<ColetaPitch>().ColetarPartidas(ligaJ, temporadaJ, maxJ, cts.Token, args.Contains("criar"));
            Console.WriteLine($"PitchAPI jogos: {rj.Criadas} criados, {rj.Atualizadas} com placar novo, {rj.ComEstatistica} com estatística do time, {rj.SemClube} sem clube ligado, {rj.Faltando} faltando na base");
            break;
        }

        case "agenda-bzzoiro" when args.Length >= 3 && int.TryParse(args[1], out var ligaA) && int.TryParse(args[2], out var temporadaA):
        {
            // jogos marcados e placares pela Bzzoiro; "criar" no fim cria os que faltam e acerta remarcações (só sem o Pro)
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            var diasA = args.Length >= 4 && int.TryParse(args[3], out var da) ? da : 45;
            var ra = await sp.GetRequiredService<ColetaBzzoiro>().ColetarAgenda(ligaA, temporadaA, 7, diasA, args.Contains("criar"), cts.Token);
            Console.WriteLine($"Bzzoiro agenda: {ra.Criadas} criados, {ra.Placares} placares, {ra.Remarcadas} remarcados, {ra.SemClube} sem clube ligado, {ra.Faltando} faltando na base");
            break;
        }

        case "detalhes-pitch" when args.Length >= 2 && int.TryParse(args[1], out var partidaD):
        {
            // escalação e lances de um jogo pela PitchAPI, como a tela e o pós-jogo leriam sem o Pro
            var d = await sp.GetRequiredService<DetalhesPelaPitch>().Obter(partidaD, cts.Token);
            if (d is null) { Console.WriteLine("A PitchAPI não tem este jogo."); break; }
            foreach (var l in d.Lados)
            {
                Console.WriteLine($"{l.Time} ({l.Esquema}, téc. {l.Treinador})");
                foreach (var j in l.Titulares) Console.WriteLine($"  {j.Nome} [{j.Id?.ToString() ?? "sem id"}] {j.Funcao}");
                Console.WriteLine($"  reservas: {string.Join(", ", l.Reservas.Select(j => j.Nome + (j.Id is null ? "*" : "")))}");
            }
            foreach (var e in d.Eventos) Console.WriteLine($"{e.Minuto}'{(e.Acrescimo is { } a ? "+" + a : "")} {e.Tipo}: {e.Jogador}{(e.Outro is null ? "" : " / " + e.Outro)}{(e.Detalhe is null ? "" : " (" + e.Detalhe + ")")}");
            Console.WriteLine($"{d.Jogadores?.Count ?? 0} atletas com números do jogo");
            break;
        }

        case "comparar-pitch" when args.Length >= 3 && int.TryParse(args[1], out var ligaK) && int.TryParse(args[2], out var temporadaK):
            // os jogos que o Pro trouxe, lado a lado com a PitchAPI (não grava nada)
            foreach (var linha in await sp.GetRequiredService<ColetaPitch>().Comparar(ligaK, temporadaK, args.Length >= 4 && int.TryParse(args[3], out var nk) ? nk : 20, cts.Token))
                Console.WriteLine(linha);
            break;

        case "buracos-bzzoiro" when args.Length >= 3 && int.TryParse(args[1], out var ligaH) && int.TryParse(args[2], out var temporadaH):
        {
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            var rh = await sp.GetRequiredService<ColetaBzzoiro>().ColetarBuracos(ligaH, temporadaH, args.Length >= 4 && int.TryParse(args[3], out var mh) ? mh : 200, cts.Token);
            Console.WriteLine($"Bzzoiro: {rh.Jogos} jogos, {rh.Ligados}/{rh.Atletas} atletas ligados, {rh.SemPar} jogos sem par");
            break;
        }

        case "cartoes-pitch" when args.Length >= 3 && int.TryParse(args[1], out var ligaC2) && int.TryParse(args[2], out var temporadaC2):
            Console.WriteLine($"PitchAPI: cartões de {await sp.GetRequiredService<ColetaPitch>().ColetarCartoes(ligaC2, temporadaC2, args.Length >= 4 && int.TryParse(args[3], out var mc2) ? mc2 : 400, cts.Token)} jogos");
            break;

        case "temporada-jogos" when args.Length >= 3 && int.TryParse(args[1], out var ligaT) && int.TryParse(args[2], out var temporadaT):
        {
            // item 9, passo 3: a temporada do atleta somada pelos jogos (PitchAPI/Bzzoiro + escalações). Sem "gravar", só compara com o Pro
            var gravarT = args.Contains("gravar");
            var rt = await sp.GetRequiredService<TemporadaPelosJogos>().Somar(ligaT, temporadaT, gravarT, cts.Token);
            Console.WriteLine($"{rt.Atletas} atletas somados; {rt.Novos} sem linha do Pro; {rt.Gravados} gravados; {rt.Comparados} comparados com o Pro");
            if (!gravarT && rt.Comparados > 0)
            {
                Console.WriteLine("Campo: iguais | diferença de até 10% | maior | soma Pro x soma pelos jogos");
                foreach (var campo in rt.Diferencas.GroupBy(d => d.Campo))
                {
                    var l = campo.ToList();
                    int iguais = l.Count(d => d.Pro == d.Somado), perto = l.Count(d => d.Pro != d.Somado && Math.Abs(d.Pro - d.Somado) <= Math.Max(1, d.Pro / 10));
                    Console.WriteLine($"  {campo.Key}: {iguais} | {perto} | {l.Count - iguais - perto} | {l.Sum(d => d.Pro)} x {l.Sum(d => d.Somado)}");
                }
                var clube = args.Length >= 4 && int.TryParse(args[3], out var c) ? c : 1062;
                Console.WriteLine($"Clube {clube} (Pro x pelos jogos, só os diferentes):");
                foreach (var a in rt.Diferencas.Where(d => d.ClubeId == clube).GroupBy(d => d.Nome))
                {
                    var dif = a.Where(d => d.Pro != d.Somado).Select(d => $"{d.Campo} {d.Pro}x{d.Somado}").ToList();
                    Console.WriteLine($"  {a.Key}: {(dif.Count == 0 ? "tudo igual" : string.Join(", ", dif))}");
                }
            }
            break;
        }

        case "religar":
        {
            // item 9: liga o desempenho por jogo que ficou sem atleta (id da fonte em outro jogo; goleiro pela escalação)
            var rr = await sp.GetRequiredService<ReligarDesempenhos>().Religar(cts.Token);
            Console.WriteLine($"Religar: {rr.SemLigacao} sem atleta; {rr.PeloId} pelo id da fonte; {rr.PelaEscalacao} goleiros pela escalação; {rr.PeloNome} pelo nome");
            break;
        }

        case "atletas-novos" when args.Length >= 2 && int.TryParse(args[1], out var temporadaN):
        {
            // item 9: jogador da fonte sem atleta no cadastro (sem o Pro). Sem "criar", só mostra o que faria
            var novos = await sp.GetRequiredService<ReligarDesempenhos>().AtletasNovos(temporadaN, args.Contains("criar"), cts.Token);
            foreach (var g in novos.GroupBy(n => n.Decisao))
            {
                Console.WriteLine($"{g.Key}: {g.Count()}");
                foreach (var n in g.OrderByDescending(n => n.Jogos).Take(25))
                    Console.WriteLine($"  {n.Nome} ({n.Fonte}, clube {n.ClubeId}, {n.Jogos} jogos){(n.AtletaId is { } id ? $" → {id}" : "")}");
            }
            break;
        }

        case "pitch-estilos" when args.Length >= 3 && int.TryParse(args[1], out var ligaE) && int.TryParse(args[2], out var temporadaE):
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            var maxE = args.Length >= 4 && int.TryParse(args[3], out var me) ? me : 400;
            Console.WriteLine($"PitchAPI estilos: {await sp.GetRequiredService<ColetaPitch>().ColetarEstilos(ligaE, temporadaE, maxE, cts.Token)} jogos");
            break;

        case "nascimentos-bzzoiro" when args.Length >= 2 && int.TryParse(args[1], out var temporadaB):
            var rb = await sp.GetRequiredService<ColetaBzzoiro>().PreencherNascimentos(temporadaB, cts.Token);
            Console.WriteLine($"Bzzoiro: {rb.Preenchidos} de {rb.SemData} atletas sem data preenchidos; {rb.ClubesLigados}/{rb.Clubes} clubes ligados; {rb.Duvidosos} com datas conflitantes");
            break;

        case "valores-bzzoiro":
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            // valores-bzzoiro [max] [sem-data]: "sem-data" relê os clubes com atleta sem data de nascimento, mesmo lidos há menos de 7 dias
            var rv = await sp.GetRequiredService<ColetaBzzoiro>().PreencherValores(args.Length >= 2 && int.TryParse(args[1], out var maxV) ? maxV : 1000, cts.Token,
                semData: args.Contains("sem-data"));
            Console.WriteLine($"Bzzoiro: {rv.ComValor} de {rv.Atletas} atletas com valor de mercado; {rv.ClubesLigados}/{rv.Clubes} clubes ligados; {rv.Nascimentos} datas de nascimento completadas");
            break;

        case "copas-bzzoiro" when args.Length >= 2 && int.TryParse(args[1], out var temporadaC):
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            var maxC = args.Length >= 3 && int.TryParse(args[2], out var mc) ? mc : 200;
            var rc = await sp.GetRequiredService<ColetaBzzoiro>().ColetarCopas(temporadaC, maxC, cts.Token);
            Console.WriteLine($"Bzzoiro copas: {rc.Jogos} jogos, {rc.Ligados}/{rc.Atletas} atletas ligados ao cadastro, {rc.SemPar} jogos sem par na base");
            break;

        case "json" when args.Length >= 3 && int.TryParse(args[2], out var idJson):
        {
            // o mesmo JSON que a API devolve, sem login: para gerar cartões fora do site (ex.: para material de divulgação)
            //   json cartao <atleta> [todos] · json estilo <clube> · json atleta <atleta> · json time <clube> [competição] [temporada] · json contra <clube> <outro>
            //   json parecidos <atleta> [temporada] · json encaixe <atleta> [temporada]
            var opcoes = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
            opcoes.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
            object? resultadoJson = args[1] switch
            {
                "cartao" => await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.ObterCartaoDoAtleta, Scout.Application.Consultas.CartaoDoAtleta?>>()
                    .Handle(new Scout.Application.Consultas.ObterCartaoDoAtleta(idJson, TodosDeLinha: args.Contains("todos")), cts.Token),
                "estilo" => await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.ObterEstiloNaLiga, Scout.Application.Consultas.EstiloNaLiga?>>()
                    .Handle(new Scout.Application.Consultas.ObterEstiloNaLiga(idJson), cts.Token),
                "atleta" => await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.ObterAtleta, Scout.Application.Consultas.DetalheAtleta?>>()
                    .Handle(new Scout.Application.Consultas.ObterAtleta(idJson), cts.Token),
                // json time <clube> [competição] [temporada]: a tela do time (elenco com a nota de cada um)
                "time" => await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.ObterTime, Scout.Application.Consultas.DetalheTime?>>()
                    .Handle(new Scout.Application.Consultas.ObterTime(idJson,
                        args.Length >= 4 && int.TryParse(args[3], out var compJ) ? compJ : null,
                        args.Length >= 5 && int.TryParse(args[4], out var tempJ) ? tempJ : null), cts.Token),
                // json contra <clube> <outro> [competição] [temporada]: o cartão "time x time" (números do ano e clássicos)
                "contra" when args.Length >= 4 && int.TryParse(args[3], out var outroJ) =>
                    await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.ObterTimeXTime, Scout.Application.Consultas.TimeXTime?>>()
                        .Handle(new Scout.Application.Consultas.ObterTimeXTime(idJson, outroJ,
                            args.Length >= 5 && int.TryParse(args[4], out var compX) ? compX : null,
                            args.Length >= 6 && int.TryParse(args[5], out var tempX) ? tempX : null), cts.Token),
                // json parecidos <atleta> [temporada] · json encaixe <atleta> [temporada]: os botões do painel do atleta
                "parecidos" => await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.AtletasParecidos, Scout.Application.Consultas.ResultadoParecidos?>>()
                    .Handle(new Scout.Application.Consultas.AtletasParecidos(idJson, args.Length >= 4 && int.TryParse(args[3], out var tempP) ? tempP : null, null), cts.Token),
                "encaixe" => await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.TimesParaAtleta, Scout.Application.Consultas.ResultadoTimesParaAtleta?>>()
                    .Handle(new Scout.Application.Consultas.TimesParaAtleta(idJson, args.Length >= 4 && int.TryParse(args[3], out var tempE) ? tempE : null), cts.Token),
                _ => null,
            };
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(resultadoJson, opcoes));
            break;
        }

        case "cartao" when args.Length >= 2 && int.TryParse(args[1], out var atletaCa):
        {
            // o cartão do atleta em texto (os mesmos blocos da imagem), para conferir pelo terminal
            var ca = await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.ObterCartaoDoAtleta, Scout.Application.Consultas.CartaoDoAtleta?>>()
                .Handle(new Scout.Application.Consultas.ObterCartaoDoAtleta(atletaCa, TodosDeLinha: args.Contains("todos")), cts.Token);
            if (ca is null) { Console.WriteLine("Sem cartão (atleta sem 450 min na liga)."); break; }
            Console.WriteLine($"{ca.Resumo.Nome} · {ca.Competicao} · contra {ca.Comparados} {ca.Comparacao} · nota {ca.Nota}");
            foreach (var bl in ca.Blocos)
            {
                Console.WriteLine($"  {bl.Nome}");
                foreach (var it in bl.Itens) Console.WriteLine($"    {it.Nome}: {it.Valor} · percentil {it.Percentil} · {it.Posicao}º de {it.Total}");
            }
            break;
        }

        case "trajetorias":
        {
            // Guarda a trajetória com números (item 25) dos candidatos de mercado enquanto o API-Football Pro existe (~09/12/2026):
            // temporada passada fica guardada para sempre. Candidatos: os que mais fazem gol + assistência por 90 min nas ligas de
            // fora (900+ min em 2025 ou 2026) e os sul-americanos sem espaço na Europa. Para na cota do dia sem perder o que veio.
            var maxT = args.Length >= 2 && int.TryParse(args[1], out var mt0) ? mt0 : 250;
            var dbT = sp.GetRequiredService<ScoutDbContext>();
            int[] doBrasil = [71, 72, 75, 76];
            var deFora = await dbT.Estatisticas
                .Where(e => e.Temporada >= 2025 && e.Minutos >= 900 && !doBrasil.Contains(e.CompeticaoId))
                .GroupBy(e => e.AtletaId)
                .Select(g => new { Id = g.Key, Porc90 = g.Max(e => (e.Gols + e.Assistencias) * 90.0 / e.Minutos) })
                .OrderByDescending(x => x.Porc90).Take(maxT).Select(x => x.Id).ToListAsync(cts.Token);
            var semEspaco = (await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.BuscarSemEspaco, Scout.Application.Consultas.ResultadoSemEspaco>>()
                .Handle(new Scout.Application.Consultas.BuscarSemEspaco(Limite: 60), cts.Token)).Atletas.Select(a => a.Id);
            var ids = semEspaco.Concat(deFora).Distinct().ToList();
            var historico = sp.GetRequiredService<Scout.Application.Consultas.IHistoricoDoAtleta>();
            var api = sp.GetRequiredService<ApiFootballClient>();
            Console.WriteLine($"{ids.Count} atletas. Consultas hoje antes: {await api.UsadasHoje(cts.Token)}");
            int feitos = 0, comNumeros = 0;
            foreach (var idT in ids)
            {
                var tr = await historico.Obter(idT, cts.Token);
                feitos++;
                if (tr?.Clubes.Any(c => c.Numeros is { Count: > 0 }) == true) comNumeros++;
                if (feitos % 25 == 0) Console.WriteLine($"  {feitos}/{ids.Count} ({comNumeros} com números) · consultas hoje: {await api.UsadasHoje(cts.Token)}");
            }
            Console.WriteLine($"Pronto: {feitos} trajetórias, {comNumeros} com números. Consultas hoje: {await api.UsadasHoje(cts.Token)}");
            break;
        }

        case "comentar" when args.Length >= 2 && int.TryParse(args[1], out var partidaCom):
            // os pontos do "Comentar o jogo" (o mesmo do botão do painel), sem login: para o pós-jogo pelo terminal
            var com = await sp.GetRequiredService<Scout.Application.Chat.PontosParaComentar>()
                .Gerar(partidaCom, args.Length >= 3 && int.TryParse(args[2], out var tc) ? tc : null, cts.Token);
            if (com is null) { Console.WriteLine("Jogo sem placar ou não encontrado."); break; }
            Console.WriteLine($"{com.Partida.Mandante} x {com.Partida.Visitante} · do ponto de vista do {com.Time}");
            foreach (var pt in com.Pontos) Console.WriteLine($"- [{pt.Tema}] {pt.Frase}");
            break;

        case "estilo" when args.Length >= 2 && int.TryParse(args[1], out var clubeEst):
            // o estilo do time na liga, como a tela mostra (métricas de time da PitchAPI ranqueadas)
            var est = await new Scout.Application.Consultas.ObterEstiloNaLigaHandler(sp.GetRequiredService<ScoutDbContext>())
                .Handle(new Scout.Application.Consultas.ObterEstiloNaLiga(clubeEst), cts.Token);
            if (est is null) { Console.WriteLine("Sem métricas de time para esse clube."); break; }
            Console.WriteLine($"{est.Time} · {est.Competicao} {est.Temporada} · {est.Jogos} jogos");
            foreach (var mt in est.Metricas) Console.WriteLine($"  {mt.Posicao,2}º de {mt.Total} | {mt.Nome}: {mt.Valor} (média {mt.MediaDaLiga}) | {mt.Frase}");
            break;

        case "chat" when args.Length >= 2:
        {
            // uma conversa de várias perguntas, separadas por "||", como a tela manda (com o contexto de IDs da resposta anterior)
            var assistente = sp.GetRequiredService<Scout.Application.Chat.AssistenteScout>();
            var conversa = new List<Scout.Application.Chat.MensagemChat>();
            foreach (var pergunta in string.Join(' ', args[1..]).Split("||", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                conversa.Add(new("user", pergunta));
                var resp = await assistente.Responder(conversa, cts.Token);
                Console.WriteLine($"> {pergunta}\n{resp.Texto}\n  [contexto: {resp.Contexto ?? "(nenhum)"}]\n");
                conversa.Add(new("assistant", resp.Texto, resp.Contexto));
            }
            break;
        }

        case "detalhe" when args.Length >= 2 && int.TryParse(args[1], out var atletaDet):
        {
            // o mesmo perfil que o chat pede (detalhar_atleta), para ver pelo terminal por que ele volta vazio ou com erro
            int? tempDet = args.Length >= 3 && int.TryParse(args[2], out var t3) ? t3 : null;
            var det = await sp.GetRequiredService<Scout.Application.IQueryHandler<Scout.Application.Consultas.ObterAtleta, Scout.Application.Consultas.DetalheAtleta?>>()
                .Handle(new Scout.Application.Consultas.ObterAtleta(atletaDet, tempDet, ComTrajetoria: false), cts.Token);
            if (det is null) { Console.WriteLine("Sem perfil (o chat cai na ficha)."); break; }
            Console.WriteLine($"{det.Resumo.Nome} · {det.Resumo.Clube} · {det.Resumo.Competicao} · nota {det.Resumo.Nota} · {det.Atributos.Count} atributos · {det.Copas.Count} copas");
            break;
        }

        case "atleta" when args.Length >= 2:
            await Diagnostico.Atleta(sp.GetRequiredService<ScoutDbContext>(), string.Join(' ', args[1..]), cts.Token);
            break;

        case "nascimento" when args.Length >= 4 && int.TryParse(args[1], out var idAtleta) && DateOnly.TryParseExact(args[2], "yyyy-MM-dd", out var data):
            // Data de uma fonte pública (site do clube, BID da CBF) para atleta que o provedor não tem
            var dbN = sp.GetRequiredService<ScoutDbContext>();
            var atletaN = await dbN.Atletas.FindAsync([idAtleta], cts.Token);
            if (atletaN is null) { Console.Error.WriteLine("Atleta não encontrado."); return 1; }
            atletaN.Nascimento = data;
            atletaN.FonteNascimento = string.Join(' ', args[3..]);
            await dbN.SaveChangesAsync(cts.Token);
            Console.WriteLine($"{atletaN.Nome}: nascimento {data:dd/MM/yyyy} (fonte: {atletaN.FonteNascimento})");
            break;

        case "sem-nascimento":
            await Diagnostico.SemNascimento(sp.GetRequiredService<ScoutDbContext>(), cts.Token);
            break;

        case "diagnostico" when args.Length >= 3 && int.TryParse(args[1], out var ligaD) && int.TryParse(args[2], out var temporadaD):
            var dbD = sp.GetRequiredService<ScoutDbContext>();
            await Diagnostico.CompeticoesDosElencos(dbD, ligaD, temporadaD, cts.Token);
            await Diagnostico.ConsistenciaDosLados(dbD, ligaD, temporadaD, cts.Token);
            break;

        case "criar-usuario" when args.Length >= 3:
            await sp.GetRequiredService<ScoutDbContext>().Database.MigrateAsync(cts.Token);
            // A senha é digitada aqui, sem aparecer na tela e sem passar por argumento (não fica no histórico)
            Console.Write("Senha: ");
            var senha = LerSenha();
            Console.Write("Repita a senha: ");
            if (LerSenha() != senha) { Console.Error.WriteLine("As senhas não conferem."); return 1; }
            var u = await sp.GetRequiredService<Scout.Infrastructure.Acesso.Usuarios>().Criar(args[1], string.Join(' ', args[2..]), senha, cts.Token);
            Console.WriteLine($"Usuário pronto: {u.Email}");
            break;

        case "reimportar-partida" when args.Length >= 2 && int.TryParse(args[1], out var partidaId):
            await sp.GetRequiredService<Importador>().ReimportarPartida(partidaId, cts.Token);
            Console.WriteLine($"Partida {partidaId} reimportada. Consultas hoje: {await sp.GetRequiredService<ApiFootballClient>().UsadasHoje(cts.Token)}");
            break;

        case "remover-usuario" when args.Length >= 2:
            var removido = await sp.GetRequiredService<Scout.Infrastructure.Acesso.Usuarios>().Remover(args[1], cts.Token);
            Console.WriteLine(removido ? $"Usuário removido: {args[1]}" : "Usuário não encontrado.");
            break;

        default:
            Console.WriteLine("Comandos: migrar | cota | importar <liga> <temporada> [--sem-escalacoes] | criar-usuario <email> <nome> | remover-usuario <email>");
            Console.WriteLine("Ligas: 71 Série A · 72 Série B · 75 Série C · 76 Série D · 128 Argentina · 239 Colômbia · 242 Equador · 94 Portugal · 262 México · 253 MLS");
            return 1;
    }
    return 0;
}
catch (CotaEsgotadaException e)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

static string LerSenha()
{
    if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
    var senha = new System.Text.StringBuilder();
    while (true)
    {
        var tecla = Console.ReadKey(intercept: true);
        if (tecla.Key == ConsoleKey.Enter) break;
        if (tecla.Key == ConsoleKey.Backspace) { if (senha.Length > 0) senha.Length--; continue; }
        if (!char.IsControl(tecla.KeyChar)) senha.Append(tecla.KeyChar);
    }
    Console.WriteLine();
    return senha.ToString();
}
