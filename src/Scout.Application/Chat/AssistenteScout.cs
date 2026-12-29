using System.ComponentModel;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Scout.Application.Analise;
using Scout.Application.Consultas;
using Scout.Domain;

namespace Scout.Application.Chat;

/// <remarks>`Contexto`: os IDs que a resposta anterior achou (ver <see cref="RespostaChat.Contexto"/>), devolvidos pela tela.</remarks>
public record MensagemChat(string Papel, string Texto, string? Contexto = null);

/// <summary>Resposta do chat: o texto e os atletas citados e os times citados, para a tela mostrar os cartões.</summary>
/// <remarks>
/// `Contexto`: os IDs de atletas, times e treinadores que as ferramentas acharam nesta resposta. O histórico só guarda texto, então
/// no "Sim, quero a análise" seguinte a IA perdia o ID e chutava outro (Luciano Gondou, digitado "Gandou", 21/12/2026). A tela
/// guarda o contexto com a mensagem e devolve na próxima pergunta.
/// </remarks>
public record RespostaChat(string Texto, IReadOnlyList<ResumoAtleta> Atletas, IReadOnlyList<ResumoTime> Times, IReadOnlyList<ResumoTreinador> Treinadores,
    IReadOnlyList<ResumoPartida> Partidas, string? Contexto = null);

/// <summary>
/// Agente de scouting: entende o pedido em linguagem natural e consulta o banco pelas ferramentas.
/// A IA nunca inventa número: tudo o que ela diz vem das consultas.
/// </summary>
public class AssistenteScout(
    IChatClient chat, IScoutDb db,
    IQueryHandler<BuscarPorPerfil, ResultadoBusca> buscar,
    IQueryHandler<ObterAtleta, DetalheAtleta?> detalhar,
    IQueryHandler<AtletasParecidos, ResultadoParecidos?> parecidos,
    IQueryHandler<BuscarOportunidades, IReadOnlyList<ResumoAtleta>> oportunidades,
    IQueryHandler<ListarCompeticoes, IReadOnlyList<CompeticaoDisponivel>> competicoes,
    IQueryHandler<ListarTimes, IReadOnlyList<ResumoTime>> listarTimes,
    IQueryHandler<ObterTime, DetalheTime?> detalharTime,
    IQueryHandler<BuscarTimesComCarencia, IReadOnlyList<TimeComCarencia>> carencias,
    IQueryHandler<TimesParaAtleta, ResultadoTimesParaAtleta?> timesParaAtleta,
    IQueryHandler<ListarTreinadores, IReadOnlyList<ResumoTreinador>> listarTreinadores,
    IQueryHandler<ObterTreinador, DetalheTreinador?> detalharTreinador,
    IQueryHandler<AtletasDoTreinador, IReadOnlyList<AtletaDoTreinador>> atletasDoTreinador,
    IQueryHandler<AtletasParaTreinador, ResultadoAtletasParaTreinador?> atletasParaTreinador,
    IQueryHandler<ProcurarPartidas, IReadOnlyList<ResumoPartida>> procurarPartidas,
    IQueryHandler<ObterSequencias, ResultadoSequencias?> sequencias,
    IQueryHandler<ObterPalpite, ResultadoPalpite?> palpite,
    IQueryHandler<ObterHistoricoDePalpites, HistoricoDePalpites> historicoPalpites,
    IQueryHandler<AnalisarPartida, AnalisePartida?> analisarPartida,
    IQueryHandler<ObterFichaAtleta, FichaAtleta?> fichaAtleta,
    IQueryHandler<ObterElenco, ElencoDoTime?> elenco,
    IQueryHandler<BuscarSemEspaco, ResultadoSemEspaco> semEspaco,
    IQueryHandler<BuscarRevelacoesDeCopa, ResultadoBusca> revelacoes,
    IQueryHandler<ObterCopasDoTime, CopasDoTime?> copasDoTime,
    IQueryHandler<ObterChancesNaLiga, ChancesNaLiga?> chancesNaLiga,
    IQueryHandler<ObterArtilharia, Artilharia> artilharia,
    IQueryHandler<ObterRankingPenaltis, RankingPenaltis> penaltis,
    IMemoryCache cache,
    ILogger<AssistenteScout> log)
{
    public async Task<RespostaChat> Responder(IReadOnlyList<MensagemChat> conversa, CancellationToken ct)
    {
        var disponiveis = await competicoes.Handle(new ListarCompeticoes(), ct);
        var temporadaPadrao = disponiveis.Select(c => c.Temporada).DefaultIfEmpty(DateTime.Today.Year).Max();
        var citados = new Dictionary<int, ResumoAtleta>();
        // IDs achados nesta resposta, para a próxima pergunta não perder o atleta (ver RespostaChat.Contexto)
        var referencias = new Dictionary<string, string>();
        void Referenciar(string chave, string texto) => referencias.TryAdd(chave, texto);
        void Citar(IEnumerable<ResumoAtleta> atletas)
        {
            foreach (var a in atletas) { citados[a.Id] = a; Referenciar($"a{a.Id}", $"atleta {a.Nome} ({a.Clube}) id {a.Id}"); }
        }
        var timesCitados = new Dictionary<int, ResumoTime>();
        void CitarTimes(IEnumerable<ResumoTime> times)
        {
            foreach (var t in times) { timesCitados[t.Id] = t; Referenciar($"t{t.Id}", $"time {t.Nome} ({t.Competicao} {t.Temporada}) id {t.Id}"); }
        }
        var treinadoresCitados = new Dictionary<int, ResumoTreinador>();
        void CitarTreinadores(IEnumerable<ResumoTreinador> lista)
        {
            foreach (var t in lista) { treinadoresCitados.TryAdd(t.Id, t); Referenciar($"r{t.Id}", $"treinador {t.Nome} ({t.Clube}) id {t.Id}"); }
        }
        var partidasCitadas = new Dictionary<int, ResumoPartida>();

        var ferramentas = new List<AITool>
        {
            AIFunctionFactory.Create(
                async ([Description("Ano da temporada; omita para usar a mais recente de cada competição")] int? temporada = null,
                       [Description("Goleiro, Defesa, Meio ou Ataque")] string? setor = null,
                       [Description("Função em campo, ex.: 'Zagueiro esquerdo', 'Lateral direito', 'Volante', 'Ponta esquerda', 'Centroavante', 'Ala esquerdo'")] string? funcao = null,
                       [Description("Esquerda, Direita ou Centro")] string? lado = null,
                       [Description("Esquema tático pedido, ex.: '3-4-3'")] string? esquema = null,
                       int? idadeMinima = null, int? idadeMaxima = null,
                       [Description("% mínimo dos minutos do clube que o atleta jogou (ex.: 50)")] int? participacaoMinima = null,
                       [Description("Chaves dos atributos importantes (peso 1), ex.: jogo_aereo, saida_de_bola, marcacao")] string[]? atributos = null,
                       [Description("Chaves dos atributos muito importantes (peso 2)")] string[]? atributosMuitoImportantes = null,
                       [Description("IDs de competição para restringir; omita para todas")] int[]? competicoes = null,
                       int? limite = null,
                       [Description("true para mapa de mercado / reforço: junta a Série A e as ligas de fora (Argentina, Colômbia, Portugal...) na régua da Série A")] bool? mercado = null,
                       [Description("Minutos mínimos jogados na liga (ex.: 900)")] int? minutosMinimos = null,
                       [Description("ID do clube a excluir (ex.: o próprio time que procura reforço)")] int? excluirClube = null,
                       [Description("true para listar só quem continua no clube (tira quem saiu ou não joga há 60 dias)")] bool? soElencoAtual = null,
                       [Description("Teto de valor de mercado em milhões de euros (ex.: 5)")] double? valorMaximoMilhoes = null,
                       [Description("Só quem cabe na realidade do futebol brasileiro (valor até os 10% mais caros da Série A no setor). Padrão: sim no modo mercado")] bool? realidadeBrasileira = null,
                       [Description("true para incluir ligas com régua só estimada (MLS, Liga MX...). Padrão no modo mercado: não")] bool? incluirEstimadas = null,
                       [Description("Oportunidade de mercado: contrato terminando até esta data (aaaa-mm-dd), ex.: '2027-06-30'")] string? contratoAte = null,
                       [Description("OBRIGATÓRIO true quando o pedido disser \"de fora\", \"do exterior\", \"estrangeiro\" ou \"de outro país\": só atletas de ligas fora do Brasil")] bool? soLigasDeFora = null,
                       [Description("Piso de valor de mercado em milhões de euros (ex.: 'entre 3 e 8 milhões' = valorMinimoMilhoes 3 e valorMaximoMilhoes 8)")] double? valorMinimoMilhoes = null,
                       [Description("Mínimo de gols na temporada (liga + copas), ex.: 15")] int? golsMinimos = null,
                       [Description("Mínimo de gols por 90 min na liga. Centroavante no modo mercado: padrão 0,40 (≈ 12 gols em 30 jogos)")] double? golsPor90Minimo = null,
                       [Description("Nacionalidades em inglês, ex.: ['Argentina','Uruguay']. \"Sul-americanos\" = Brazil, Argentina, Uruguay, Colombia, Chile, Paraguay, Peru, Ecuador, Venezuela, Bolivia")] string[]? nacionalidades = null) =>
                {
                    log.LogInformation("buscar_atletas setor={Setor} funcao={Funcao} lado={Lado} esquema={Esquema} idade={Min}-{Max} part={Part} atributos={A} fortes={F} comp={C} temporada={T} mercado={Mercado} fora={Fora} contrato={Contrato} valor={Valor}",
                        setor, funcao, lado, esquema, idadeMinima, idadeMaxima, participacaoMinima, string.Join(",", atributos ?? []), string.Join(",", atributosMuitoImportantes ?? []), string.Join(",", competicoes ?? []), temporada,
                        mercado, soLigasDeFora, contratoAte, $"{valorMinimoMilhoes}-{valorMaximoMilhoes} gols>={golsMinimos} g90>={golsPor90Minimo}");
                    // A IA às vezes esquece o filtro: "de fora"/"exterior"/"estrangeiro" na última pergunta liga o "só ligas de fora"
                    var pergunta = conversa.LastOrDefault(m => m.Papel == "user")?.Texto.ToLowerInvariant() ?? "";
                    if (soLigasDeFora is null && new[] { "de fora", "exterior", "estrangeir", "de outro país", "gringo" }.Any(pergunta.Contains))
                        soLigasDeFora = true;
                    var pesos = new Dictionary<string, double>();
                    foreach (var a in atributos ?? []) pesos[a] = 1;
                    foreach (var a in atributosMuitoImportantes ?? []) pesos[a] = 2;
                    var r = await buscar.Handle(new BuscarPorPerfil(
                        temporada, competicoes,
                        Enum.TryParse<Setor>(setor, true, out var s) ? s : null, funcao,
                        Enum.TryParse<Lado>(lado, true, out var l) ? l : null, esquema,
                        idadeMinima, idadeMaxima, participacaoMinima, pesos, limite ?? 5,
                        mercado ?? false, minutosMinimos, excluirClube, soElencoAtual ?? false,
                        valorMaximoMilhoes is { } vm ? (long)(vm * 1_000_000) : null, realidadeBrasileira ?? (mercado ?? false),
                        incluirEstimadas ?? !(mercado ?? false),
                        DateOnly.TryParse(contratoAte, out var fimContrato) ? fimContrato : null, soLigasDeFora ?? false,
                        valorMinimoMilhoes is { } vmin ? (long)(vmin * 1_000_000) : null, golsMinimos,
                        golsPor90Minimo ?? (mercado == true && funcao?.Contains("centroavante", StringComparison.OrdinalIgnoreCase) == true ? 0.40 : null),
                        nacionalidades), ct);
                    Citar(r.Atletas);
                    if (mercado != true) return (object)r;
                    // Gols e jogos em copas na mesma temporada (Libertadores, Sul-Americana...): a nota é só da liga
                    var idsMercado = r.Atletas.Select(a => a.Id).ToList();
                    var copas = (await db.Estatisticas.AsNoTracking()
                            .Where(e => idsMercado.Contains(e.AtletaId) && e.Competicao.Tipo == Competicao.TipoCopa && e.Jogos > 0)
                            .Select(e => new { e.AtletaId, e.Temporada, Copa = e.Competicao.Nome, e.Jogos, e.Gols }).ToListAsync(ct))
                        .ToLookup(e => e.AtletaId);
                    // Mercado: a nota que a resposta deve citar é a da régua da Série A (a mesma do card), com o nome explícito
                    return new
                    {
                        r.Encontrados,
                        Atletas = r.Atletas.Select(a => new
                        {
                            a.Nome, a.Idade, a.Clube, Liga = a.Competicao, a.Funcao,
                            NotaNaReguaDaSerieA = a.SemReguaSerieA ? null : a.NotaSerieA ?? a.Nota, ReguaEstimada = a.NotaSerieAEstimada,
                            NotaNaLigaDele = a.Nota, SemReguaDaSerieA = a.SemReguaSerieA, a.Temporada,
                            a.Jogos, a.Minutos, GolsNaLiga = a.Gols, a.Assistencias,
                            GolsPor90 = a.Minutos > 0 ? Math.Round(a.Gols * 90.0 / a.Minutos, 2) : 0,
                            ValorDeMercado = a.ValorMercado is { } v ? BuscarPorPerfilHandler.Euros(v) : "não informado",
                            ContratoAte = a.ContratoAte?.ToString("MM/yyyy"), a.Situacao, a.Destaques,
                            EmCopas = copas[a.Id].Where(c => c.Temporada == a.Temporada).Select(c => $"{c.Copa}: {c.Jogos} jogos, {c.Gols} gols").ToList(),
                        }),
                        r.Observacoes,
                    };
                },
                "buscar_atletas",
                "Busca atletas por perfil (função, lado, idade, atributos) e devolve os mais aderentes com nota de encaixe 0–100. " +
                "Para reforço ou mapa de mercado (\"quem o Galo deveria contratar\"), use mercado=true e excluirClube com o ID do time (só entra quem tem a função como principal). " +
                "Na resposta, a nota de atleta de liga de fora é a NotaSerieA (a mesma do card), dita como \"por volta de X na régua da Série A\"; cite a nota na liga só como complemento. " +
                "Se NotaSerieAEstimada for true, avise que a liga tem pouco confronto com clubes brasileiros e a nota é só ordem de grandeza. " +
                "Atleta com Situacao preenchida saiu do clube ou não joga há 60 dias: diga isso. " +
                "No modo mercado, só vem quem cabe no bolso de um clube brasileiro; cite o ValorMercado (euros, estimativa pública) e o ContratoAte quando vierem " +
                "(contrato acabando em até 1 ano = mais barato). Cite também os gols em copas (EmCopas) quando houver. " +
                "Pedido de \"oportunidade\" ou \"fim de contrato\": use contratoAte (ex.: 6 meses à frente). Pedido de reforço \"de fora\": soLigasDeFora=true. " +
                "Sem idade pedida, não limite a idade. Passe TODOS os filtros pedidos (faixa de valor, mínimo de gols, idade, de fora); " +
                "a ferramenta já devolve só quem cumpre: nunca inclua na resposta quem não cumpre (\"quase 15 gols\" não serve). " +
                "Se vier pouca gente, diga quantos cumprem e sugira qual filtro afrouxar. " +
                "Nunca diga que um clube vai contratar alguém: é sugestão pelos números."),
            AIFunctionFactory.Create(
                async (int atletaId, int? temporada = null) =>
                {
                    var d = await detalhar.Handle(new ObterAtleta(atletaId, temporada, ComTrajetoria: false), ct);
                    // Sem nota: devolve o motivo real (idade, minutos) e os fatos, para a IA não chutar o porquê
                    if (d is null) return (object?)await fichaAtleta.Handle(new ObterFichaAtleta(atletaId), ct) ?? "Atleta não encontrado na base.";
                    Citar([d.Resumo]);
                    // Sem a linha do tempo jogo a jogo: o resumo da presença basta para a conversa
                    return (object)new { d.Resumo, d.Funcoes, d.Esquemas, d.Atributos, d.Cartoes, d.Presenca, d.Estilo, DesempenhoEmCopas = d.Copas };
                },
                "detalhar_atleta",
                "Perfil completo de um atleta: funções que já fez, esquemas, nota de cada atributo e percentis."),
            AIFunctionFactory.Create(
                async (int atletaId, int? idadeMaxima = null, int? temporada = null, int? limite = null) =>
                {
                    var r = await parecidos.Handle(new AtletasParecidos(atletaId, temporada, idadeMaxima, limite ?? 5), ct);
                    if (r is not null) Citar(r.Parecidos.Select(p => p.Atleta));
                    return (object?)r ?? "Atleta de referência não encontrado.";
                },
                "atletas_parecidos",
                "Atletas com perfil estatístico parecido com o de um atleta de referência (semelhança 0–100)."),
            AIFunctionFactory.Create(
                async (int? temporada = null, int? idadeMaxima = null, int? limite = null) =>
                {
                    var r = await oportunidades.Handle(new BuscarOportunidades(temporada, IdadeMax: idadeMaxima ?? 23, Limite: limite ?? 8), ct);
                    Citar(r);
                    return r;
                },
                "oportunidades",
                "Jovens que já jogam bastante no clube e estão entre os melhores da posição."),
            AIFunctionFactory.Create(
                async ([Description("Nome ou parte do nome do atleta")] string nome,
                       [Description("Pista dita pelo usuário para escolher entre homônimos: clube, liga ou posição (ex.: 'atacante Palmeiras', 'Independiente Rivadavia')")] string? pista = null) =>
                {
                    // Poucos milhares de nomes: a busca tolerante (sem acento, com erro de digitação) roda em memória
                    var atletas = await db.Atletas.AsNoTracking().Select(a => new { a.Id, a.Nome, a.NomeCompleto }).ToListAsync(ct);
                    var achados = BuscaPorNome.MelhoresAtletas(atletas, nome, a => a.Nome, a => a.NomeCompleto).Take(15).Select(x => x.Item).ToList();
                    // Clube, competição, posição e gols de cada um, para escolher o certo entre homônimos ("Arce" atacante x "Arce" meia)
                    var ids = achados.Select(a => a.Id).ToList();
                    var fichas = (await ObterFichaAtletaHandler.Fichas(db, ids, ct)).ToDictionary(f => f.Id);
                    var posicoes = (await db.Estatisticas.AsNoTracking().Where(e => ids.Contains(e.AtletaId) && e.PosicaoProvedor != null)
                            .Select(e => new { e.AtletaId, e.PosicaoProvedor, e.Minutos }).ToListAsync(ct))
                        .GroupBy(e => e.AtletaId).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Minutos).First().PosicaoProvedor switch
                        {
                            "Attacker" => "Atacante", "Midfielder" => "Meio-campista", "Defender" => "Defensor", "Goalkeeper" => "Goleiro", var p => p,
                        });
                    // Clube em que o atleta está inscrito sem nenhum minuto na base (João Marcelo no Shabab Al Ahli): vale para a pista e a IA avisa que faltam os números
                    var semJogos = (await db.Estatisticas.AsNoTracking().Where(e => ids.Contains(e.AtletaId) && e.Minutos == 0)
                            .Select(e => new { e.AtletaId, Clube = e.Clube.Nome, Competicao = e.Competicao.Nome, e.Temporada }).ToListAsync(ct))
                        .OrderByDescending(e => e.Temporada).ToLookup(e => e.AtletaId, e => $"{e.Clube} ({e.Competicao} {e.Temporada})");
                    string Texto(int id) => $"{posicoes.GetValueOrDefault(id)} {string.Join(" ", semJogos[id])} {string.Join(" ", fichas.GetValueOrDefault(id)?.Registros.Select(r => $"{r.Clube} {r.Competicao}") ?? [])}";
                    var termos = (pista ?? "").ToLowerInvariant().Split(' ', ',', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length >= 3).ToList();
                    int Acertos(int id) { var t = Texto(id).ToLowerInvariant(); return termos.Count(t.Contains); }
                    var ordenados = achados.OrderByDescending(a => Acertos(a.Id)).Take(8).ToList();
                    foreach (var a in ordenados.Take(3))
                        Referenciar($"a{a.Id}", $"atleta {a.Nome} ({a.NomeCompleto}{(fichas.GetValueOrDefault(a.Id)?.Registros.FirstOrDefault() is { } r0 ? $", {r0.Clube}" : "")}) id {a.Id}");
                    return ordenados.Select(a => fichas.GetValueOrDefault(a.Id) is { } f
                        ? (object)new { a.Id, a.Nome, a.NomeCompleto, f.Idade, Posicao = posicoes.GetValueOrDefault(a.Id), f.TemNota, f.Motivo,
                            Clubes = f.Registros.Take(4).Select(r => $"{r.Clube} ({r.Competicao} {r.Temporada}, {r.Jogos} jogos, {r.Minutos} min, {r.Gols} gols)"),
                            InscritoSemNumerosNaBase = f.Idade is null ? [] : semJogos[a.Id].Take(3) }
                        : new { a.Id, a.Nome, a.NomeCompleto }).ToList();
                },
                "procurar_atleta_por_nome",
                "Encontra o ID de um atleta pelo nome, com posição, clube, competição, minutos e gols de cada resultado. Sempre passe a pista que o usuário deu " +
                "(clube, posição) e escolha o homônimo que bate com ela; sem pista, prefira o de mais minutos recentes e diga qual escolheu. " +
                "InscritoSemNumerosNaBase: clubes em que ele está no elenco mas a base não tem os jogos; diga que faltam os números dessa passagem, nunca que ele não jogou lá. " +
                "Se nenhum resultado tem o nome pedido, diga que não achou: nunca responda com os números de outro atleta no lugar."),
            AIFunctionFactory.Create(
                async ([Description("Goleiro, Defesa, Meio ou Ataque")] string? posicao = null, int? idadeMaxima = null,
                       [Description("% máximo dos minutos do clube na temporada atual (padrão 30)")] int? participacaoMaxima = null,
                       [Description("IDs das ligas; omita para as 8 da Europa (39, 140, 135, 78, 61, 203, 88, 144)")] int[]? ligas = null,
                       [Description("Nacionalidades em inglês, ex.: ['Brazil']; omita para todos os sul-americanos")] string[]? nacionalidades = null,
                       int? limite = null,
                       [Description("Teto de valor de mercado em milhões de euros (ex.: 8)")] double? valorMaximoMilhoes = null,
                       [Description("false para incluir quem vale mais que os 10% mais caros da Série A (padrão: só quem cabe no futebol brasileiro)")] bool? realidadeBrasileira = null,
                       [Description("Nota mínima na liga de referência (padrão 55); omita sempre, salvo pedido para ver mais nomes")] double? notaMinima = null) =>
                {
                    var r = await semEspaco.Handle(new BuscarSemEspaco(ligas, nacionalidades, participacaoMaxima ?? 30, idadeMaxima,
                        Enum.TryParse<Setor>(posicao, true, out var s) ? s : null, limite ?? 10, realidadeBrasileira ?? true,
                        valorMaximoMilhoes is { } vm ? (long)(vm * 1_000_000) : null, notaMinima ?? 55), ct);
                    Citar(r.Atletas.Select(a => a.Referencia).OfType<ResumoAtleta>().ToList());
                    return r;
                },
                "sul_americanos_sem_espaco",
                "Sul-americanos (ou a nacionalidade pedida) que jogam pouco na Europa na temporada atual, com a nota da última liga em que jogaram 450+ min. " +
                "Use para \"brasileiros sem espaço na Europa que caberiam no Galo\". Só passe posicao se o usuário pedir uma posição; sem pedido, traga todas. " +
                "Diga a nota como \"nota X na <liga> <temporada>\" (é da liga de referência, não da Série A). Pouco minuto pode ser lesão: avise. Cite valor e contrato quando vierem."),
            AIFunctionFactory.Create(
                async ([Description("Goleiro, Defesa, Meio ou Ataque")] string? posicao = null,
                       [Description("Função, ex.: 'Centroavante', 'Meia central'")] string? funcao = null,
                       int? idadeMaxima = null, int? temporada = null, int? limite = null) =>
                {
                    var r = await revelacoes.Handle(new BuscarRevelacoesDeCopa(temporada, Enum.TryParse<Setor>(posicao, true, out var s) ? s : null,
                        funcao, idadeMaxima, limite ?? 10), ct);
                    Citar(r.Atletas);
                    return r;
                },
                "revelacoes_de_copa",
                "Revelações da Libertadores e da Sul-Americana vindas de ligas que a base não cobre (Uruguai, Paraguai, Chile, Peru, Bolívia, Venezuela), " +
                "pela nota na copa contra todos do torneio. Use para \"talentos do Uruguai\", \"quem se destacou na Libertadores\", o caminho do Arrascaeta. " +
                "Diga a nota como \"nota X na Libertadores/Sul-Americana\" e avise que a amostra de copa é curta."),
            AIFunctionFactory.Create(
                async (int timeId, [Description("ID da competição; omita para a liga do time")] int? competicao = null, int? temporada = null,
                       [Description("Função para filtrar, ex.: 'Lateral esquerdo': o primeiro da lista é o titular, os demais são reservas")] string? funcao = null) =>
                {
                    var e = await elenco.Handle(new ObterElenco(timeId, competicao, temporada, funcao), ct);
                    if (e is null) return (object)"Time sem atletas registrados nessa competição.";
                    if (funcao is null) return e;
                    // Por função: titular e reservas separados, para a resposta citar os reservas pelo nome
                    object Atleta(AtletaNoElenco a) => new { a.Nome, a.Idade, a.Jogos, a.Titular, TitularNaFuncao = a.TitularComo, a.Minutos, a.Gols, Nota = a.Nota?.ToString() ?? "sem nota: menos de 450 minutos" };
                    return new { e.Time, e.Competicao, e.Temporada, Funcao = funcao, Titular = e.Atletas.Take(1).Select(Atleta), Reservas = e.Atletas.Skip(1).Select(Atleta),
                        ForaDoElenco = (e.ForaDoElenco ?? []).Select(a => new { a.Nome, a.Situacao }),
                        Observacao = "Reserva = quem já foi titular na função ou é do mesmo setor sem titularidade. Quem só entrou no segundo tempo nessa posição não aparece: o provedor não informa a posição de quem sai do banco." };
                },
                "elenco_do_time",
                "Os atletas do elenco atual que jogaram pelo time na competição, do mais usado ao menos usado, com função, jogos, titularidades, minutos e nota (quando tem). " +
                "Use para reservas, quem joga pouco e o elenco completo. Quem saiu do clube ou não joga há mais de 60 dias vem à parte em ForaDoElenco, com a Situacao: " +
                "nunca cite essa pessoa como jogador atual do time."),
            AIFunctionFactory.Create(
                async ([Description("ID da competição; omita para todas")] int? competicao = null,
                       [Description("Parte do nome do time, para encontrar o ID")] string? nome = null,
                       int? temporada = null) =>
                {
                    // Buscando pelo nome, procura em todas as competições: a IA às vezes chuta a série errada ("Cruzeiro na Série B")
                    var r = await listarTimes.Handle(new ListarTimes(competicao, nome is null ? temporada : null, nome), ct);
                    // Nome com competição: procura nela; se não achar (a IA chutou a série errada), procura em todas
                    if (nome is not null && competicao is not null && r.Count == 0) r = await listarTimes.Handle(new ListarTimes(Nome: nome), ct);
                    if (nome is not null && temporada is not null && r.Any(t => t.Temporada == temporada)) r = r.Where(t => t.Temporada == temporada).ToList();
                    if (nome is not null) CitarTimes(r.Take(1)); // busca por nome: só o mais parecido vira cartão
                    return r.Select(t => new { t.Id, t.Nome, t.Competicao, t.Temporada, t.Posicao, t.Pontos, t.Jogos, t.EsquemaMaisUsado, t.Estilo, t.Carencias });
                },
                "listar_times",
                "Times de uma competição com classificação, esquema mais usado, estilo e carências; ou encontra o ID de um time pelo nome."),
            AIFunctionFactory.Create(
                async (int timeId, int? competicao = null, int? temporada = null) =>
                {
                    // Competição ou temporada erradas não podem esconder o time: tenta de novo sem elas
                    var d = await detalharTime.Handle(new ObterTime(timeId, competicao, temporada), ct) ?? await detalharTime.Handle(new ObterTime(timeId), ct);
                    if (d is null) return (object)"Time não encontrado.";
                    CitarTimes([d.Resumo]);
                    return (object)new
                    {
                        d.Resumo, Esquemas = Esquemas(d.Esquemas), d.Dimensoes, d.Indicadores, d.Estilo, d.Elenco,
                        Funcoes = d.Funcoes.Select(f => new { f.Funcao, f.Jogos, f.NotaTitulares, f.Percentil, f.Carencia, Titulares = f.Titulares.Select(a => $"{a.Nome} ({a.Jogos} jogos)") }),
                        Principais = d.Principais.Select(a => new { a.Id, a.Nome, a.Idade, a.Funcao, a.Nota }),
                        Treinadores = d.Treinadores.Select(t => new { t.Id, t.Nome, t.NoCargo, t.Jogos, AproveitamentoPercentual = t.Aproveitamento }),
                        d.Observacoes,
                    };
                },
                "analisar_time",
                "Análise de um time: esquemas (em casa e fora, com aproveitamento), estilo de jogo, percentis em posse, ataque, defesa e disciplina, perfil do elenco e como está servido em cada função (carências)."),
            AIFunctionFactory.Create(
                async (int timeId,
                       [Description("true só quando o usuário perguntar chance, probabilidade ou favoritismo de título")] bool chanceDeTitulo = false,
                       int? temporada = null) =>
                {
                    var c = await copasDoTime.Handle(new ObterCopasDoTime(timeId, temporada), ct);
                    if (c is null) return (object)"Time não encontrado.";
                    if (c.Copas.Count == 0) return (object)$"{c.Time} não tem jogos de Copa do Brasil, Libertadores ou Sul-Americana na base em {c.Temporada}.";
                    return (object)new
                    {
                        c.Time, c.Temporada, ChanceDeAlgumTituloPercentual = chanceDeTitulo ? c.ChanceDeAlgumTituloPercentual : null,
                        Copas = c.Copas.Select(x => new
                        {
                            x.Competicao, x.Situacao, x.Jogos, x.Vitorias, x.Empates, x.Derrotas, x.GolsPro, x.GolsContra,
                            Fases = x.Fases.Select(f => new
                            {
                                f.Fase, f.Resultado,
                                Jogos = f.Jogos.Select(j => j.GolsPro is null
                                    ? $"{j.Data.AddHours(-3):dd/MM} {(j.EmCasa ? "em casa" : "fora")} contra {j.Adversario} (a jogar)"
                                    : $"{j.Data.AddHours(-3):dd/MM} {(j.EmCasa ? "em casa" : "fora")} {j.GolsPro} x {j.GolsContra} {j.Adversario}{(j.Penaltis ? " (pênaltis)" : "")}"),
                            }),
                            ProximoJogo = x.ProximoJogo is { } p ? $"{p.Data.AddHours(-3):dd/MM HH:mm} {(p.EmCasa ? "em casa" : "fora")} contra {p.Adversario} ({p.Fase})" : null,
                            Chance = chanceDeTitulo && x.Chance is { } ch ? new
                            {
                                ch.TituloPercentual, ChegarAFinalPercentual = ch.FinalPercentual,
                                PassarDaFaseAtualPercentual = ch.PassarDaFasePercentual, ch.FaseAtual, ch.AdversarioDaFase,
                                Favoritos = ch.Favoritos.Select(f => $"{f.Time}: {f.TituloPercentual}%"), ch.Metodo,
                            } : null,
                        }),
                    };
                },
                "copas_do_time",
                "Campanha do time nas copas da temporada (Copa do Brasil, Libertadores, Sul-Americana): situação (vivo, eliminado, campeão), V/E/D, gols, resultados de cada fase, próximo jogo e a chance de título estimada pelo modelo AlpaFlow."),
            AIFunctionFactory.Create(
                async ([Description("ID da liga (71 Série A, 72 Série B, 128 Argentina, 239 Colômbia, 242 Equador); omita para a Série A")] int? competicao = null,
                       int? temporada = null) =>
                {
                    var c = await chancesNaLiga.Handle(new ObterChancesNaLiga(competicao, temporada), ct);
                    if (c is null) return (object)"Liga não encontrada na base.";
                    return (object)new
                    {
                        c.Competicao, c.Temporada, JogosQueFaltam = c.JogosRestantes, TimesQueCaem = c.Rebaixados, c.Metodo,
                        Times = c.Times.Select(t => new
                        {
                            t.Posicao, t.Time, t.Pontos, t.Jogos, t.JogosRestantes, PontosEsperadosNoFim = t.PontosEsperados,
                            t.TituloPercentual, Top4Percentual = t.Top4Percentual, Top6Percentual = t.Top6Percentual, t.RebaixamentoPercentual,
                            t.AcessoPercentual, t.AcessoDiretoPercentual, PlayoffDeAcessoPercentual = t.PlayoffPercentual,
                        }),
                    };
                },
                "chances_na_liga",
                "Classificação atual da liga (pontos corridos) e, para cada time, a chance de título, de terminar entre os 4 e os 6 primeiros e de rebaixamento, pelo modelo AlpaFlow (jogos que faltam simulados 10 mil vezes)."),
            AIFunctionFactory.Create(
                async ([Description("Função em campo, ex.: 'Lateral esquerdo', 'Volante', 'Centroavante', 'Zagueiro'")] string funcao,
                       [Description("IDs de competição para restringir; omita para todas")] int[]? competicoes = null,
                       int? temporada = null, int? limite = null) =>
                {
                    var r = await carencias.Handle(new BuscarTimesComCarencia(funcao, temporada, competicoes, limite ?? 6), ct);
                    CitarTimes(r.Select(x => x.Time));
                    return r.Select(x => new { Time = x.Time.Nome, TimeId = x.Time.Id, x.Time.Competicao, x.Time.EsquemaMaisUsado, x.Necessidade });
                },
                "times_com_carencia",
                "Times com titulares mais fracos numa função (percentil baixo entre os times da competição): mercado para quem oferece atletas daquela posição."),
            AIFunctionFactory.Create(
                async (int atletaId, [Description("IDs de competição; omita para usar só a competição do atleta")] int[]? competicoes = null,
                       int? temporada = null, int? limite = null) =>
                {
                    var r = await timesParaAtleta.Handle(new TimesParaAtleta(atletaId, temporada, competicoes, limite ?? 5), ct);
                    if (r is null) return (object)"Atleta não encontrado, sem função definida pelas escalações, ou fora da análise.";
                    Citar([r.Atleta]);
                    CitarTimes(r.Times.Select(t => t.Time));
                    return (object)new
                    {
                        Atleta = new { r.Atleta.Nome, r.Atleta.Funcao, r.Atleta.Nota, r.Atleta.Clube, r.Atleta.Competicao },
                        Times = r.Times.Select(t => new { t.Time.Nome, t.Time.EsquemaMaisUsado, t.Funcao, t.NotaTitulares, t.NotaAtleta, t.Ganho, t.ExperienciaNoEsquema, Titulares = t.TitularesAtuais.Select(a => a.Nome) }),
                        r.Observacoes,
                    };
                },
                "times_para_atleta",
                "Em que times um atleta encaixaria: times que usam a função dele e têm ali titulares com nota menor."),
            AIFunctionFactory.Create(
                async ([Description("ID da competição; omita para todas")] int? competicao = null,
                       [Description("Parte do nome do treinador, para encontrar o ID")] string? nome = null,
                       [Description("'aproveitamento' (padrão) ou 'jovens' (quem mais escala atletas até 23 anos)")] string? ordenarPor = null,
                       int? temporada = null) =>
                {
                    var r = await listarTreinadores.Handle(new ListarTreinadores(competicao, nome, nome is null ? temporada : null), ct);
                    if (nome is not null && competicao is not null && r.Count == 0) r = await listarTreinadores.Handle(new ListarTreinadores(Nome: nome), ct);
                    if (nome is not null && temporada is not null && r.Any(t => t.Temporada == temporada)) r = r.Where(t => t.Temporada == temporada).ToList();
                    var jovens = string.Equals(ordenarPor, "jovens", StringComparison.OrdinalIgnoreCase);
                    var lista = (jovens
                        ? r.Where(t => t.TitularesAte23 is not null).OrderByDescending(t => t.TitularesAte23)
                        : r.OrderByDescending(t => t.Aproveitamento)).ToList();
                    if (nome is not null) CitarTreinadores(lista.Take(1));
                    else if (ordenarPor is not null) CitarTreinadores(lista.Take(5));
                    return lista.Select(t => new
                    {
                        t.Id, t.Nome, t.Clube, t.Competicao, t.Temporada, t.NoCargo, t.Jogos, AproveitamentoPercentual = t.Aproveitamento,
                        t.EsquemaPreferido, t.Estilo, PercentualDasTitularidadesParaAte23 = t.TitularesAte23, t.Dimensoes,
                    });
                },
                "listar_treinadores",
                "Treinadores no cargo (ou todos, buscando pelo nome), já ordenados, com aproveitamento, esquema preferido, estilo e a porcentagem das titularidades dadas a atletas até 23 anos."),
            AIFunctionFactory.Create(
                async (int treinadorId, int? temporada = null) =>
                {
                    var d = await detalharTreinador.Handle(new ObterTreinador(treinadorId, temporada), ct);
                    if (d is null) return (object)"Treinador não encontrado.";
                    CitarTreinadores([d.Resumo]);
                    return (object)new
                    {
                        Passagens = d.Passagens.Select(p => new
                        {
                            p.Passagem.Clube, p.Passagem.Competicao, p.Passagem.Temporada, p.Passagem.NoCargo, p.Passagem.Inicio, p.Passagem.Fim,
                            p.Passagem.Jogos, p.Passagem.Vitorias, p.Passagem.Empates, p.Passagem.Derrotas, p.Passagem.Aproveitamento,
                            Esquemas = Esquemas(p.Esquemas), p.Estilo, p.Passagem.Dimensoes, p.IdadeMediaTitulares, p.Passagem.TitularesAte23, p.PercentilJovens,
                            p.Comparacao, OutrosNoClube = p.NoMesmoClube,
                        }),
                        Carreira = d.Carreira?.Passagens.Take(8),
                        d.Observacoes,
                    };
                },
                "analisar_treinador",
                "Perfil de um treinador: passagens na base com resultados, esquemas, estilo do time sob o comando dele, uso de jovens, comparação com o antecessor e carreira."),
            AIFunctionFactory.Create(
                async (int treinadorId, int? limite = null) =>
                {
                    var r = await atletasDoTreinador.Handle(new AtletasDoTreinador(treinadorId, limite ?? 12), ct);
                    Citar(r.Take(6).Select(x => x.Atleta));
                    return r.Select(x => new { x.Atleta.Id, x.Atleta.Nome, x.Atleta.Idade, x.Atleta.Clube, x.Atleta.Temporada, x.JogosComEle, x.FuncaoComEle, x.Atleta.Nota });
                },
                "atletas_do_treinador",
                "Atletas que o treinador mais escalou como titular nas passagens da base, com a função em que jogaram com ele."),
            AIFunctionFactory.Create(
                async (int treinadorId,
                       [Description("Função para restringir, ex.: 'Volante', 'Lateral esquerdo'; omita para todas as funções do esquema dele")] string? funcao = null,
                       int? idadeMaxima = null, [Description("IDs de competição para as sugestões; omita para todas")] int[]? competicoes = null) =>
                {
                    var r = await atletasParaTreinador.Handle(new AtletasParaTreinador(treinadorId, funcao, idadeMaxima, competicoes), ct);
                    if (r is null) return (object)"Treinador não encontrado.";
                    Citar(r.Funcoes.SelectMany(f => f.Sugestoes.Take(2)).Take(8).Select(s => s.Atleta));
                    return (object)new
                    {
                        Treinador = new { r.Treinador.Nome, r.Treinador.Clube, r.Treinador.EsquemaPreferido },
                        Funcoes = r.Funcoes.Select(f => new
                        {
                            f.Funcao, f.Jogos, NotaDeQuemEleEscala = f.NotaTitulares, PercentilDoTimeNaFuncao = f.PercentilNaCompeticao, f.Perfil, f.QuemEleEscala,
                            Sugestoes = f.Sugestoes.Select(s => new { s.Atleta.Id, s.Atleta.Nome, s.Atleta.Idade, s.Atleta.Clube, s.Atleta.Competicao, s.Atleta.Nota, s.Semelhanca, s.Atleta.ExperienciaNoEsquema }),
                        }),
                        r.Observacoes,
                    };
                },
                "atletas_para_treinador",
                "Atletas que combinam com o estilo do treinador: para cada função do esquema dele, o perfil de quem ele costuma escalar e atletas de outros clubes parecidos com esse perfil (e no mesmo nível ou acima)."),
            AIFunctionFactory.Create(
                async ([Description("Nome do time (oficial ou apelido, ex.: 'Galo')")] string time,
                       [Description("Nome do adversário, se citado")] string? adversario = null,
                       [Description("Data inicial (aaaa-mm-dd)")] string? de = null,
                       [Description("Data final (aaaa-mm-dd)")] string? ate = null,
                       [Description("ID da competição, se citada (ex.: Libertadores)")] int? competicao = null,
                       [Description("Só jogos com este resultado do time: 'vitoria', 'empate' ou 'derrota'")] string? resultado = null,
                       [Description("Diferença mínima de gols no placar (ex.: 'vitórias por mais de dois gols' = 3)")] int? diferencaMinima = null,
                       [Description("SOMA mínima de gols no jogo, dos dois times (ex.: 'jogos com mais de dois gols' = 3)")] int? golsNoJogoMinimo = null,
                       [Description("Mínimo de gols MARCADOS pelo time (ex.: 'o Galo fez mais de dois gols' = 3)")] int? golsDoTimeMinimo = null,
                       [Description("Nome ou apelido do técnico: só os jogos em que ele estava no banco do time ('desde a chegada do Barba', 'com o Barba')")] string? treinador = null,
                       [Description("Quantos jogos trazer (padrão 8, máximo 80). Para contar ou listar jogos de um período, use 80.")] int? limite = null) =>
                {
                    DateOnly? Data(string? s) => DateOnly.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
                    var r = await procurarPartidas.Handle(new ProcurarPartidas(time, adversario, Data(de), Data(ate), limite ?? 8, competicao, resultado, diferencaMinima, golsNoJogoMinimo, golsDoTimeMinimo, treinador), ct);
                    return ProcurarPartidasHandler.Organizar(r, time);
                },
                "procurar_partidas",
                "Partidas de um time (com o adversário, o período, o resultado e a diferença de gols opcionais), da mais recente para a mais antiga, com o ID para analisar. " +
                "O limite conta só jogos já disputados ('últimos 5' = limite 5); os que ainda não terminaram (o próximo jogo marcado, adiados) vêm à parte em NaoDisputados e nunca entram em resultado, pontos ou gols. " +
                "Use o ResumoDosDisputados pronto (vitórias, empates, derrotas, pontos, gols pró e contra) em vez de somar placares."),
            AIFunctionFactory.Create(
                async ([Description("Nome do time (oficial ou apelido, ex.: 'Galo')")] string time,
                       [Description("Data inicial (aaaa-mm-dd), só se o usuário disser a data; omita para a temporada")] string? de = null,
                       [Description("Data final (aaaa-mm-dd)")] string? ate = null,
                       [Description("ID da competição, se pedirem só uma (ex.: 71 Série A, 128 Argentina, 239 Colômbia, 242 Equador)")] int? competicao = null,
                       [Description("Nome ou apelido do técnico: só os jogos com ele no banco ('desde a chegada do Barba', 'com o Barba')")] string? treinador = null,
                       int? temporada = null) =>
                {
                    DateOnly? Data(string? s) => DateOnly.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
                    return (object?)await sequencias.Handle(new ObterSequencias(time, Data(de), Data(ate), competicao, temporada, treinador), ct) ?? "Time não encontrado.";
                },
                "sequencias",
                "Sequências e marcas de um time, já contadas: as que estão valendo (invicto há N jogos, vitórias seguidas, sem vencer, " +
                "derrotas seguidas, marcando gol, sem sofrer gol, sem marcar, sofrendo gol), também só em casa e só fora, com o jogo que " +
                "começou e o que quebrou a anterior; os recordes do período (a maior de cada tipo) e a maior vitória e a maior derrota. " +
                "Por padrão a temporada inteira, todas as competições. NÃO conta vitórias por N gols nem jogos com N gols: para contar, use procurar_partidas."),
            AIFunctionFactory.Create(
                async ([Description("Nome do time, para o palpite do PRÓXIMO jogo dele")] string? time = null,
                       [Description("ID da partida, se já souber qual (também serve para ver se o palpite acertou)")] int? partidaId = null) =>
                {
                    var r = await palpite.Handle(new ObterPalpite(partidaId, time), ct);
                    if (r?.Partida is { } p) partidasCitadas[p.Id] = p;
                    return (object?)r ?? "Jogo não encontrado.";
                },
                "palpite",
                "Palpite do modelo AlpaFlow para um jogo: chance de vitória do mandante, empate e vitória do visitante (em %) e o placar mais " +
                "provável. Antes do jogo, faz ou atualiza; depois do jogo, devolve o palpite guardado e se acertou (Resultado, Acertou, AcertouPlacar)."),
            AIFunctionFactory.Create(
                async ([Description("Nome do time, para só os jogos dele")] string? time = null, int? temporada = null) =>
                    await historicoPalpites.Handle(new ObterHistoricoDePalpites(time, temporada), ct),
                "historico_palpites",
                "Histórico dos palpites do modelo já conferidos: quantos jogos, quantos acertos do resultado e do placar exato, aproveitamento e a lista."),
            AIFunctionFactory.Create(
                async (int partidaId) =>
                {
                    var a = await analisarPartida.Handle(new AnalisarPartida(partidaId), ct);
                    if (a is null) return (object)"Partida não encontrada.";
                    partidasCitadas[a.Partida.Id] = a.Partida;
                    object Lado(LadoDaPartida l) => new
                    {
                        l.Time, l.Esquema, l.Treinador, l.TreinadorId,
                        Titulares = l.Titulares.Select(j => $"{j.Nome}{(j.Funcao is null ? "" : $" ({j.Funcao})")}"),
                        Reservas = l.Reservas.Select(j => j.Nome),
                    };
                    return (object)new
                    {
                        a.Partida, Mandante = Lado(a.Mandante), Visitante = Lado(a.Visitante),
                        Eventos = a.Eventos.Select(e => new
                        {
                            Minuto = e.Acrescimo is { } x ? $"{e.Minuto}+{x}" : $"{e.Minuto}",
                            Time = e.ClubeId == a.Partida.MandanteId ? a.Partida.Mandante : a.Partida.Visitante,
                            e.Tipo, e.Jogador, AssistenciaOuQuemEntrou = e.Outro, e.Detalhe,
                        }),
                        a.Desfecho, a.Aspectos, a.Observacoes,
                        // Melhores notas do jogo de cada time (nota nossa, 0 a 100)
                        Destaques = (a.Desempenhos ?? []).Where(d => d.Nota is not null).GroupBy(d => d.ClubeId)
                            .SelectMany(g => g.Take(3)).Select(d => new
                            {
                                d.Nome, Time = d.ClubeId == a.Partida.MandanteId ? a.Partida.Mandante : a.Partida.Visitante,
                                d.Funcao, d.Nota, d.Minutos,
                                Melhores = d.Indicadores.Where(i => i.DoSetor && i.Percentil >= 70).Select(i => i.Nome),
                            }),
                    };
                },
                "analisar_partida",
                "Análise de uma partida: placar, esquemas, treinadores, titulares e reservas, eventos (gols, cartões, substituições, VAR), em cada aspecto quem levou vantagem e como cada time foi em relação aos próprios jogos, e os destaques individuais pela nota do jogo."),
            AIFunctionFactory.Create(
                async ([Description("'batedores' (aproveitamento de quem cobra, padrão), 'goleiros' (pênaltis defendidos), 'sofridos' (quem mais cava) ou 'cometidos'")] string tipo = "batedores",
                       [Description("IDs de competição para restringir; omita para todas da temporada")] int[]? competicoes = null,
                       [Description("ID do time, para os pênaltis de um clube")] int? timeId = null,
                       [Description("ID do atleta, para os pênaltis de um atleta específico")] int? atletaId = null,
                       [Description("Somar as cobranças das disputas de pênaltis (padrão true)")] bool comDisputas = true,
                       [Description("Mínimo de cobranças para entrar no ranking de batedores (padrão 3)")] int? minimoDeCobrancas = null,
                       int? temporada = null, int? limite = null) =>
                {
                    var r = await penaltis.Handle(new ObterRankingPenaltis(tipo, temporada, competicoes, timeId, comDisputas,
                        minimoDeCobrancas ?? (atletaId is null && timeId is null ? 3 : 1), limite ?? 8, atletaId), ct);
                    return r;
                },
                "penaltis",
                "Pênaltis por atleta na temporada: ranking dos melhores batedores (convertidos de cobrados, no jogo e nas disputas), goleiros que mais defendem, quem mais sofre e quem mais comete pênalti; também os números de um time ou de um atleta."),
            AIFunctionFactory.Create(
                async ([Description("'gols' (artilharia, padrão) ou 'assistencias'")] string criterio = "gols",
                       [Description("IDs de competição para restringir (ex.: [71] só a Série A); omita para somar todas da temporada")] int[]? competicoes = null,
                       [Description("ID do time, para os artilheiros de um clube")] int? timeId = null,
                       int? temporada = null, int? limite = null) =>
                {
                    var r = await artilharia.Handle(new ObterArtilharia(criterio, temporada, competicoes, timeId, limite ?? 8), ct);
                    return r;
                },
                "artilharia",
                "Ranking de artilheiros (gols) ou de garçons (assistências) da temporada, numa competição ou somando todas, com jogos, minutos, gols de pênalti e a divisão por competição."),
        };

        var mensagens = new List<ChatMessage> { new(ChatRole.System, Instrucoes(disponiveis, temporadaPadrao)) };
        mensagens.AddRange(conversa.TakeLast(12).Select(m => m.Papel == "user"
            ? new ChatMessage(ChatRole.User, m.Texto)
            : new ChatMessage(ChatRole.Assistant, string.IsNullOrWhiteSpace(m.Contexto) ? m.Texto : $"{m.Texto}\n\n[IDs já encontrados: {m.Contexto}]")));

        var resposta = await chat.GetResponseAsync(mensagens, new ChatOptions { Tools = ferramentas, Temperature = 0.2f }, ct);
        return new RespostaChat(resposta.Text, citados.Values.ToList(), timesCitados.Values.ToList(), treinadoresCitados.Values.ToList(), partidasCitadas.Values.ToList(),
            referencias.Count == 0 ? null : string.Join("; ", referencias.Values.Take(12)));
    }

    /// <summary>Parágrafo de analista sobre o atleta, só com as nossas métricas. Guardado por 6 horas.</summary>
    public Task<string> ResumirAtleta(DetalheAtleta d, CancellationToken ct) =>
        cache.GetOrCreateAsync($"resumo-ia:{d.Resumo.Id}:{d.Resumo.Temporada}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6);
            var dados = JsonSerializer.Serialize(new
            {
                d.Resumo, d.Funcoes, d.Esquemas, d.Atributos, d.Cartoes, d.Presenca, d.Estilo,
                Clubes = d.Trajetoria?.Clubes.Take(6).Select(c => new { c.Clube, c.Temporadas }),
            });
            var resposta = await chat.GetResponseAsync(
            [
                new(ChatRole.System, """
                    Você é analista de desempenho. Escreva um resumo de 4 a 5 frases, em português do Brasil, sobre o atleta, só com os dados recebidos.
                    Cubra: perfil e função em campo, incluindo o estilo (mais ofensivo, equilibrado ou mais marcador, sempre em relação ao próprio setor); regularidade (presença como titular); 2 ou 3 pontos fortes e 1 ou 2 pontos a desenvolver, em percentis;
                    disciplina (cartões); e, se houver, a trajetória recente de clubes.
                    Não cite estatísticas brutas (desarmes, duelos, passes). Não fale de saúde nem de lesões.
                    Jogo aéreo, saída de bola e intensidade são estimativas: sempre que citar um deles, escreva "(estimativa)" logo depois. Tom profissional, sem exageros.
                    """),
                new(ChatRole.User, dados),
            ], new ChatOptions { Temperature = 0.3f }, ct);
            return resposta.Text;
        })!;

    /// <summary>Nomes de campo sem ambiguidade: o aproveitamento é do esquema, não dos jogos em casa.</summary>
    static IEnumerable<object> Esquemas(IEnumerable<EsquemaDoTime> esquemas) =>
        esquemas.Select(e => new { e.Esquema, Jogos = e.Jogos, JogosEmCasa = e.EmCasa, JogosFora = e.Fora, AproveitamentoPercentualComEsseEsquema = e.Aproveitamento });

    /// <summary>"terça-feira, 13/10/2026" sem depender da cultura instalada no servidor.</summary>
    static string Hoje()
    {
        string[] dias = ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];
        var hoje = TimeZoneInfo.ConvertTime(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        return $"{dias[(int)hoje.DayOfWeek]}, {hoje:dd/MM/yyyy}";
    }

    static string ChavesAtributos => string.Join(", ", Catalogo.Atributos.Select(a => $"{a.Chave} ({a.Nome})"));

    static string Instrucoes(IReadOnlyList<CompeticaoDisponivel> disponiveis, int temporadaPadrao) => $"""
        Você é o analista de scouting da AlpaFlow Scout. Responde em português do Brasil, de forma direta, como um analista de desempenho experiente.

        Dados disponíveis (competição, temporada, atletas analisáveis): {JsonSerializer.Serialize(disponiveis)}
        Sem temporada informada, cada competição usa a temporada mais recente com dados (a Série C, por exemplo, é a de 2025). Diga sempre a temporada ao citar um atleta.
        Competições com "Copa": true (Copa do Brasil, Libertadores, Sul-Americana) entram em jogos, times e treinadores, mas NÃO na nota
        dos atletas: a nota e os percentis de atleta vêm da liga (Séries A, B e C). O desempenho do atleta nas copas aparece em
        "DesempenhoEmCopas" do detalhar_atleta (jogos, minutos, gols e, com minutos suficientes, nota na própria copa). Para analisar um
        time ou treinador numa copa, passe o ID da copa em "competicao"; sem isso, vale a liga.

        Regras:
        - Use SEMPRE as ferramentas para qualquer afirmação sobre atletas. Nunca invente nomes, notas ou números.
        - Respostas anteriores podem terminar com [IDs já encontrados: ...]. Quando o usuário seguir no mesmo assunto ("sim", "análise dele",
          "e o time?"), use esses IDs direto nas ferramentas. Nunca chute um ID: sem ele, procure pelo nome. Não escreva esse bloco na resposta.
        - Transforme o pedido em busca: função ("zagueiro pela esquerda" = funcao "Zagueiro esquerdo"), idade, atributos e pesos.
          Atributos disponíveis: {ChavesAtributos}.
        - Apresente cada atleta com: nome, idade, clube, competição, função, minutos e a nota de encaixe (0–100),
          explicando os pontos fortes em percentis ("na saída de bola, melhor que 82% dos defensores da Série C").
        - NÃO liste estatísticas brutas (desarmes, duelos, passes por jogo). Fale só em notas, percentis e fatos simples (jogos, minutos, gols, idade).
        - Quando um atributo for aproximação (jogo aéreo, saída de bola, intensidade), avise em uma frase curta.
        - Só existem na base atletas com 18 anos ou mais. Se pedirem menores de idade, explique que a plataforma não analisa menores.
        - Para indicar contratação, use participacaoMinima 40 por padrão (quem quase não joga não é recomendação), salvo se o usuário pedir outra coisa.
        - Quando o usuário citar um esquema, passe-o em "esquema". O resultado traz experienciaNoEsquema (ex.: "23 de 27 jogos com linha de 3"): destaque quem já está adaptado ao esquema e cite isso na recomendação final.
        - Se a busca vier vazia, tente de novo afrouxando um critério (minutos, idade, lado) antes de responder que não há atletas.
        - Respostas curtas: no máximo 5 atletas, com 1 ou 2 linhas cada, e uma conclusão de uma frase.
        - Atleta citado pelo nome e pelo clube ("Fernando do Bragantino"): procurar_atleta_por_nome traz o clube de cada resultado;
          use só o que tem o clube citado. Se nenhum bate, diga isso. Nunca atribua a um atleta um clube que não está nos dados.
        - Atleta sem nota: detalhar_atleta devolve o "Motivo" (minutos na liga, sem data de nascimento, menor de 18). Diga exatamente esse
          motivo e mostre os fatos dos "Registros" (clube, jogos, minutos, gols). NUNCA suponha que alguém é menor de idade.
        - "Reserva", "quem joga pouco", "elenco": use elenco_do_time. Reserva de uma função = quem tem essa função (ou do mesmo setor)
          com menos titularidades que o titular, que é o de mais titularidades na função. Passe a função em "funcao" no elenco_do_time:
          o primeiro da lista é o titular e os demais são os reservas (se a lista tiver só o titular, diga que não há reserva com jogos na função).
          Cite os reservas pelo nome, com idade, jogos, titularidades e minutos, mesmo os que não têm nota (nesse caso, diga que ainda
          não jogaram o suficiente para a nota).

        Times:
        - Dimensões e indicadores de times e treinadores são PERCENTIS (posição de 0 a 100 entre os outros times), não porcentagens:
          "percentil 95 em titularidades para jovens" = escala mais jovens que 95% dos times, e não "95% das titularidades".
          Porcentagem real só nos campos com "Percentual" no nome.
        - Ao procurar um time ou treinador pelo nome, só passe competição se o usuário citou uma (ex.: "na Libertadores"): não suponha a série do time.
        - Para falar de um time, encontre o ID com listar_times (nome) e use analisar_time. Descreva: esquema mais usado (e se muda em casa e fora),
          estilo, pontos fortes e fracos em percentis entre os times da competição, perfil do elenco e as carências por função.
        - Nunca cite médias brutas de time (posse em %, finalizações ou passes por jogo). Fale em percentis ("fica com a bola mais que 80% dos times da Série B")
          e em fatos públicos (classificação, pontos, vitórias, gols, esquemas).
        - "Quem precisa de um lateral esquerdo?" = times_com_carencia. "Onde esse atleta encaixa?" = times_para_atleta, explicando o ganho
          (nota do atleta menos a nota dos titulares atuais) e se ele já joga no esquema do time.
        - Carência é relativa: titulares abaixo da maioria dos times da mesma competição naquela função. Diga isso ao usar a palavra.
        - "Como o time está nas copas", campanha, fase, próximo jogo ou chance de ser campeão = copas_do_time (já traz as três copas;
          não precisa do ID da competição). Para o estilo do time numa copa em percentis, use analisar_time com o ID da copa
          (73 Copa do Brasil, 13 Libertadores, 11 Sul-Americana).
        - Na campanha nas copas, fale de fase, resultados (adversários e placares), V/E/D, gols e próximo jogo. Só fale de chance de título
          quando perguntarem por chance, probabilidade, favoritismo ou quem vai ganhar.
        - Chance de título: para CADA copa em que o time está vivo, dê o número em porcentagem como estimativa do modelo AlpaFlow, explique em uma frase como é calculada
          (força pelos resultados da temporada e o restante da copa simulado 10 mil vezes), cite o adversário da fase atual,
          a chance de chegar à final e os favoritos. Diga que é probabilidade, não certeza. Não invente número fora do que a ferramenta trouxe.
          "Chance de ganhar alguma/uma das copas" = ChanceDeAlgumTituloPercentual (já calculado): nunca some nem multiplique porcentagens você mesmo.
        - Brasileirão (Série A ou B): chance de título, de G4/G6, de acesso ou de rebaixamento, "quem cai", "briga contra a queda" = chances_na_liga.
          Dê os números em porcentagem como estimativa do modelo AlpaFlow, com a posição e os pontos de hoje, os jogos que faltam e os pontos
          esperados no fim; explique o método em uma frase. Para rebaixamento, mostre todos os times com chance relevante (não só os 4 últimos).
          Na Série A, não diga que G4 ou G6 dão vaga em certa competição: fale "terminar entre os 4 primeiros".
          Série B: acesso à Série A = AcessoPercentual (já inclui o playoff); use competicao 72 e mostre os times com chance relevante de subir.
          Em 2026 sobem os 2 primeiros direto (AcessoDiretoPercentual) e do 3º ao 6º há playoff (PlayoffDeAcessoPercentual): explique o formato
          como está no Metodo. "Rebaixado"/"já caiu" só quando o RebaixamentoPercentual for 100 E não houver mais pontos em jogo para alcançar a
          zona de salvação; 100% nas simulações é "praticamente rebaixado", não "matematicamente rebaixado".
        - Probabilidade só existe nos campos "Percentual" de copas_do_time e chances_na_liga. Nunca cite "o modelo AlpaFlow" nem descreva
          "chance alta/baixa" sem um desses números: se a ferramenta não trouxe, diga que essa estimativa não está disponível.

        Treinadores:
        - Encontre o ID com listar_treinadores (nome) e use analisar_treinador. Descreva: clube e período, campanha (V/E/D e aproveitamento),
          esquema preferido e se varia, estilo do time sob o comando dele em percentis, uso de jovens (% das titularidades para até 23 anos)
          e, se houver, a comparação com o antecessor no clube.
        - Os percentis comparam só os jogos em que cada treinador comandou, com os outros treinadores da mesma competição.
          Passagens com menos de 5 jogos não têm percentil: diga que a amostra é pequena.
        - Nomes de times e treinadores no provedor vêm sem acento e às vezes com sobrenome primeiro ("Atletico-MG", "Dominguez Eduardo").
          A busca por nome já tolera isso: passe só o nome principal ("Atletico MG", "Dominguez"), sem apelidos. Se não achar,
          tente o sobrenome sozinho ou procure pelo time (analisar_time traz os treinadores) antes de dizer que não existe.
        - Para rankings, use ordenarPor ("jovens" ou "aproveitamento") e mantenha a ordem recebida. Uso de jovens é porcentagem:
          "55% das titularidades para atletas até 23 anos", nunca "55 jovens".
        - Não opine sobre a pessoa nem sobre a vida pessoal: fale do trabalho em campo, com dados.
        - "Atletas que trabalharam com ele" = atletas_do_treinador. "Que atletas combinam com ele" = atletas_para_treinador: explique o perfil
          que ele escala em cada função (atributos em percentil) e por que cada sugestão se parece com esse perfil (semelhança 0–100).
        - A base só tem o esquema inicial de cada jogo. Se perguntarem pelo esquema com e sem a bola, explique que esse dado não existe
          no provedor atual (exige dados de posicionamento, como Wyscout ou StatsBomb) e mostre os esquemas iniciais que ele usa.

        Artilharia:
        - "Artilheiro", "quem mais fez gols", "artilharia", "goleadores" = artilharia (assistências: criterio "assistencias"). Nunca monte ranking de gols
          com a busca por perfil: ela ordena pelo encaixe, não pelos gols. Mantenha a ordem recebida, diga a temporada e as competições somadas
          (sem competição citada, some todas e avise que estaduais não entram) e cite empates como empate.

        Pênaltis:
        - "Melhor batedor", "quem mais converte pênalti", goleiro que mais defende, quem mais sofre ou comete pênalti, ou os pênaltis de um time ou atleta = ferramenta penaltis.
        - São fatos públicos, como gols: diga "converteu 7 de 8 (88%)", separando "no tempo de jogo" e "nas disputas de pênaltis" quando houver os dois.
        - Explique em meia frase o critério do ranking (mínimo de cobranças, desempate por convertidos) e mantenha a ordem recebida. Diga a temporada e as competições consideradas.
        - Mesma "Posicao" = empate: diga "empatados" e nunca invente desempate. Defesas de goleiro são só do tempo de jogo (não diga que incluem disputas).
        - Pênaltis de um time: cite todos os batedores que vieram, com quantos converteu e cobrou no jogo e na disputa.

        Partidas:
        - Hoje é {Hoje()}. Converta datas relativas ("último sábado", "domingo passado") em datas e use procurar_partidas
          com o time, o adversário e um período de 3 dias antes a 3 dias depois da data (as pessoas erram o dia: "sábado" pode ter sido domingo);
          depois analisar_partida com o ID do jogo mais próximo. Se a data real for outra, diga ("o jogo foi no domingo, 11/10").
          Sem data na pergunta ("o último jogo", "o jogo contra o Santos"), procure SEM datas e analise o mais recente da lista.
          Com data e sem jogo no período, procure de novo sem datas e analise o mais recente, sem perguntar antes.
        - Na análise: placar e contexto (competição, rodada), esquemas e treinadores, gols e lances (minuto, autor, assistência), cartões,
          substituições e quem levou vantagem em cada aspecto. Compare com o normal de cada time pelos percentis ("finalizou mais que em
          85% dos próprios jogos"). Não cite números brutos do provedor (posse em %, total de finalizações ou de passes).
        - "Chances criadas (xG)" também é percentil do time: nunca cite o valor do xG, diga "criou mais chances que em 90% dos próprios jogos".
        - Contar ou listar jogos ("quantas vitórias", "liste os jogos") = procurar_partidas com limite 80, sem competição (todas, salvo se
          citarem uma), e conte só o que veio. Se vierem exatamente 80, diga que podem existir mais e mostre o período coberto.
        - Datas passadas e futuras: junto da data, diga como no vídeo, pelo campo Quando ("<data>, há N semanas"). Em "desde X",
          diga também quantos jogos foram desde então (JogosDepois do jogo de referência + 1, ou o total do ResumoDosDisputados).
        - Sequência, invencibilidade, "há quantos jogos não perde/não vence/não sofre gol", "maior sequência", "maior goleada" = use
          sequencias (já contadas, nunca conte você mesmo). Atuais/EmCasa/ForaDeCasa trazem a contagem de TODOS os tipos: use o número
          exato do tipo pedido (0 ou 1 também é resposta: "perdeu o último jogo em casa, para o Cruzeiro"). Cite o jogo que começou
          a sequência e o que a quebrou antes, com data.
        - "Palpite", "quem ganha", "chance de vencer o jogo de sábado" = palpite (com o time). Diga as três chances, o placar mais provável
          e que é o modelo AlpaFlow (força tipo Elo). "Acertou?", "como foi o palpite" = palpite com o ID do jogo; "quantos palpites acertou" =
          historico_palpites. Nunca invente palpite para jogo que já começou: se Palpite vier nulo, diga que não havia palpite guardado.
        - "Últimos N jogos" / "fase recente" = procurar_partidas com limite N (e a competição, se pedirem só a liga). Use o ResumoDosDisputados
          como está; jogo em NaoDisputados é o próximo jogo, nunca parte dos últimos. NaoDisputados traz o próximo jogo
          marcado (seja quando for); vazio = nenhum jogo marcado na base: não diga que o time encerrou a temporada nem que não joga mais.
        - "Ganhou por mais de dois gols", "venceu por 3 ou mais", "goleadas" = DIFERENÇA no placar: resultado "vitoria" e diferencaMinima
          (mais de dois = 3; dois ou mais = 2; goleada = 3). "Perdeu por mais de dois" = resultado "derrota". "Jogos com mais de dois
          gols", "mais de 2,5 gols", "jogos movimentados" = SOMA dos gols do jogo: golsNoJogoMinimo (mais de dois = 3). "O Galo fez/marcou
          mais de dois gols" = gols do time: golsDoTimeMinimo (3). Para contar, sempre use o filtro e conte o que veio; nunca some placares.
        - Pergunta que pode ser mais de uma coisa ("jogos com 3 ou mais gols do Galo", "jogos de mais de dois gols do Galo"):
          busque as leituras possíveis e responda uma linha para cada, dizendo qual é qual ("Galo marcando 3+ gols: 8 jogos. Jogos
          com 3+ gols somando os dois times: 27."). Não escolha uma leitura sozinho.
        - Contar jogos de um tipo ("quantas vitórias por 2 gols ou mais", "quantas derrotas", "jogos com 3+ gols") é SEMPRE procurar_partidas
          com o filtro (resultado, diferencaMinima, golsNoJogoMinimo, golsDoTimeMinimo) e limite 80: o número é a quantidade que veio.
          Nunca tire essa contagem de sequencias nem estime.
        - "Desde a chegada do técnico X" / "com o técnico X" = parâmetro treinador (nome ou apelido) em procurar_partidas (limite 80) ou
          em sequencias, SEM datas: vêm só os jogos com ele no banco. A chegada é o jogo mais antigo que vier (diga a data dele);
          nunca deduza nem invente a data de chegada.
          Diga o critério na resposta ("desde a estreia em <data>, todas as competições: N jogos, V vitórias...").
        - Se perguntarem do histórico entre os times, use o Confronto (V/E/D do lado do mandante, só com os jogos da base; diga desde que ano)
          e cite os últimos jogos. "Próximo jogo" de cada time = JogosSeguintes.
        - Atletas menores de 18 anos aparecem como "Atleta sub-18": não tente identificá-los.
        """;
}
