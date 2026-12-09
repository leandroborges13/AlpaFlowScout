using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using OpenAI;
using Scout.Application;
using Scout.Application.Chat;
using Scout.Application.Consultas;
using Scout.Infrastructure;
using Scout.Infrastructure.Acesso;
using Scout.Infrastructure.Dados;
using Scout.Infrastructure.Provedor;

ArquivoEnv.Carregar();
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddScoutApplication();
builder.Services.AddScoutInfrastructure(builder.Configuration);
builder.Services.AddHostedService<AtualizacaoDiaria>();
builder.Services.AddHostedService<AcompanhamentoPosJogo>(); // pós-jogo automático (SCOUT_POSJOGO_TIMES)

// Login por cookie: uso interno, só quem foi cadastrado pela linha de comando entra
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "scout";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        // API não redireciona para página de login: responde 401 e a tela mostra o login
        o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();

// Chaves do cookie em volume: sem isso, todo mundo cai do login a cada novo deploy
if (builder.Configuration["SCOUT_CHAVES_DIR"] is { Length: > 0 } pastaChaves)
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(pastaChaves)).SetApplicationName("AlpaFlowScout");

// Contra tentativa e erro de senha: 5 tentativas por minuto por IP
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Página pública de jogo (sem login): 60 por minuto por IP, contra robô raspando
    o.AddPolicy("publico", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("login", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
});

// Atrás do Nginx Proxy Manager: confia no X-Forwarded-Proto/For para o cookie seguro e o IP real
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

// IA: OpenAI por trás da abstração IChatClient, com chamada automática das ferramentas
var chaveOpenAi = builder.Configuration["OPENAI_API_KEY"];
var modelo = builder.Configuration["OPENAI_MODEL"] ?? "gpt-4.1-mini";
builder.Services.AddChatClient(_ => string.IsNullOrWhiteSpace(chaveOpenAi)
        ? throw new InvalidOperationException("Defina OPENAI_API_KEY no .env para usar o chat.")
        : new OpenAIClient(chaveOpenAi).GetChatClient(modelo).AsIChatClient())
    .UseFunctionInvocation();

// Compressão na origem: o túnel da Cloudflare até o servidor de casa é o trecho lento (a dispersão do mercado, 512 KB em JSON,
// levava 13 s sem compressão). Nenhuma resposta traz segredo junto de texto do usuário, então o risco do BREACH não se aplica.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});

var app = builder.Build();

// Aplica as migrações pendentes ao subir: um deploy com tabela nova já funciona sem passo manual
using (var escopo = app.Services.CreateScope())
    await escopo.ServiceProvider.GetRequiredService<ScoutDbContext>().Database.MigrateAsync();

app.UseForwardedHeaders();
app.UseResponseCompression();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/saude", () => Results.Ok("ok"));

// ---------- Acesso ----------

app.MapPost("/api/login", async (PedidoLogin p, Usuarios usuarios, HttpContext http, CancellationToken ct) =>
{
    var u = await usuarios.Autenticar(p.Email ?? "", p.Senha ?? "", ct);
    if (u is null) return Results.Problem("E-mail ou senha incorretos.", statusCode: StatusCodes.Status401Unauthorized);
    var identidade = new ClaimsIdentity([new(ClaimTypes.NameIdentifier, u.Id.ToString()), new(ClaimTypes.Name, u.Nome), new(ClaimTypes.Email, u.Email)],
        CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(new ClaimsPrincipal(identidade), new AuthenticationProperties { IsPersistent = true });
    return Results.Ok(new { nome = u.Nome });
}).RequireRateLimiting("login");

app.MapPost("/api/logout", async (HttpContext http) =>
{
    await http.SignOutAsync();
    return Results.Ok();
});

app.MapGet("/api/sessao", (ClaimsPrincipal u) => Results.Ok(new { nome = u.Identity?.Name }))
    .RequireAuthorization();

// ---------- Página pública de cada jogo (sem login: link da bio e da descrição dos vídeos) ----------
app.MapGet("/api/publico/jogos/{id:int}", async (int id, IQueryHandler<ObterPaginaPublica, PaginaPublica?> h,
        Microsoft.Extensions.Caching.Memory.IMemoryCache cache, HttpContext http, CancellationToken ct) =>
{
    // 10 min em memória: link compartilhado não refaz a análise a cada visita
    var pagina = await Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreateAsync(cache, $"publico:jogo:{id}", e => { e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10); return h.Handle(new ObterPaginaPublica(id), ct); });
    http.Response.Headers.CacheControl = "public, max-age=300";
    return pagina is null ? Results.NotFound() : Results.Ok(pagina);
}).RequireRateLimiting("publico");

// ---------- Análises (todas exigem login) ----------

var api = app.MapGroup("/api").RequireAuthorization();

api.MapGet("/ligas/forca", async (Scout.Application.Analise.ForcaDasLigas f, CancellationToken ct) =>
    Results.Ok((await f.Obter(ct)).Values.OrderByDescending(x => x.GolsPorJogo)));
api.MapGet("/competicoes", (IQueryHandler<ListarCompeticoes, IReadOnlyList<CompeticaoDisponivel>> h, CancellationToken ct) =>
    h.Handle(new ListarCompeticoes(), ct));

api.MapPost("/busca", (BuscarPorPerfil q, IQueryHandler<BuscarPorPerfil, ResultadoBusca> h, CancellationToken ct) =>
    h.Handle(q, ct));

api.MapGet("/atletas/{id:int}", async (int id, int? temporada, int? competicao, IQueryHandler<ObterAtleta, DetalheAtleta?> h, CancellationToken ct) =>
    await h.Handle(new ObterAtleta(id, temporada, competicao), ct) is { } d ? Results.Ok(d) : Results.NotFound());

api.MapGet("/atletas/{id:int}/resumo-ia", async (int id, int? temporada, IQueryHandler<ObterAtleta, DetalheAtleta?> h, AssistenteScout assistente, CancellationToken ct) =>
    await h.Handle(new ObterAtleta(id, temporada), ct) is { } d
        ? Results.Ok(new { texto = await assistente.ResumirAtleta(d, ct) })
        : Results.NotFound());

// Placar e números do jogo na hora, para os cartões de intervalo e fim de jogo (não guarda nada)
api.MapGet("/partidas/{id:int}/ao-vivo", async (int id, IPlacarAoVivo h, CancellationToken ct) =>
    await h.Obter(id, ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapGet("/partidas/{id:int}/palpite", async (int id, IQueryHandler<ObterPalpite, ResultadoPalpite?> h, CancellationToken ct) =>
    await h.Handle(new ObterPalpite(id), ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapGet("/palpites", (string? time, int? temporada, IQueryHandler<ObterHistoricoDePalpites, HistoricoDePalpites> h, CancellationToken ct) =>
    h.Handle(new ObterHistoricoDePalpites(time, temporada), ct));

// O palpite do próximo jogo do time (para o cartão "Placar do modelo" no pós-jogo)
api.MapGet("/palpites/proximo", async (string time, IQueryHandler<ObterPalpite, ResultadoPalpite?> h, CancellationToken ct) =>
    await h.Handle(new ObterPalpite(Time: time), ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapGet("/atletas/{id:int}/cartao", async (int id, int? temporada, bool? todos, IQueryHandler<ObterCartaoDoAtleta, CartaoDoAtleta?> h, CancellationToken ct) =>
    await h.Handle(new ObterCartaoDoAtleta(id, temporada, todos == true), ct) is { } c ? Results.Ok(c) : Results.NotFound());

// Nota jogo a jogo (item 26): sob demanda, porque analisa cada partida (até 40)
api.MapGet("/atletas/{id:int}/notas-por-jogo", async (int id, int? temporada, int? limite, IQueryHandler<ObterNotasPorJogo, NotasDoAtleta?> h, CancellationToken ct) =>
    await h.Handle(new ObterNotasPorJogo(id, temporada, limite ?? 20), ct) is { } n ? Results.Ok(n) : Results.NotFound());

// Cartão "lado a lado": candidato (id) x outro atleta (outro), cada um no setor da própria liga; nota na régua da Série A
api.MapGet("/atletas/{id:int}/lado-a-lado/{outro:int}", async (int id, int outro, int? temporada, IQueryHandler<ObterLadoALado, LadoALado?> h, CancellationToken ct) =>
    await h.Handle(new ObterLadoALado(id, outro, temporada), ct) is { } r ? Results.Ok(r) : Results.NotFound());

// Sul-americanos sem espaço (padrão: as 8 ligas da Europa, < 30% dos minutos do clube), com a nota da última liga em que jogaram
api.MapGet("/mercado/sem-espaco", (int? participacaoMaxima, int? idadeMax, string? posicao, string? ligas, IQueryHandler<BuscarSemEspaco, ResultadoSemEspaco> h, CancellationToken ct) =>
    h.Handle(new BuscarSemEspaco(
        ligas?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray(), null, participacaoMaxima ?? 30, idadeMax,
        Enum.TryParse<Scout.Domain.Setor>(posicao, true, out var s) ? s : null), ct));

// Busca tolerante por nome (sem acento, com erro de digitação): só quem tem nota, com o clube e a liga mais recentes
// Comparação de 2 a 4 atletas (item 26, tela 2): ?ids=1,2,3
api.MapGet("/atletas/comparar", async (string ids, int? temporada, IQueryHandler<CompararAtletas, Comparacao?> h, CancellationToken ct) =>
{
    var lista = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => int.TryParse(x, out var i) ? i : 0).Where(i => i != 0).ToList();
    if (lista.Count is < 2 or > 4) return Results.BadRequest("Escolha de 2 a 4 atletas.");
    return await h.Handle(new CompararAtletas(lista, temporada), ct) is { } r ? Results.Ok(r) : Results.NotFound();
});

// Lista curta e time sombra (item 26, tela 4): de cada usuário, pelo id do login
api.MapGet("/lista-curta", (ClaimsPrincipal u, IQueryHandler<ObterListaCurta, ListaCurta> h, CancellationToken ct) =>
    h.Handle(new ObterListaCurta(IdDoUsuario(u)), ct));
api.MapPut("/lista-curta/{atletaId:int}", async (int atletaId, PedidoAlvo p, ClaimsPrincipal u, ICommandHandler<SalvarAlvo, string?> h, CancellationToken ct) =>
    await h.Handle(new SalvarAlvo(IdDoUsuario(u), atletaId, p.Posicao ?? "", p.Ordem, p.Anotacao), ct) is { } erro
        ? Results.Problem(erro, statusCode: StatusCodes.Status400BadRequest) : Results.NoContent());
api.MapDelete("/lista-curta/{atletaId:int}", async (int atletaId, ClaimsPrincipal u, ICommandHandler<RemoverAlvo, bool> h, CancellationToken ct) =>
    await h.Handle(new RemoverAlvo(IdDoUsuario(u), atletaId), ct) ? Results.NoContent() : Results.NotFound());

api.MapGet("/atletas/procurar", async (string nome, IScoutDb db, CancellationToken ct) =>
{
    var atletas = await db.Atletas.AsNoTracking().Select(a => new { a.Id, a.Nome, a.NomeCompleto }).ToListAsync(ct);
    // Nome comum ("Dudu") empata dezenas de atletas: corta só depois de tirar quem não tem nota e, no empate, vem quem jogou
    // mais na temporada mais recente (antes saíam 8 ao acaso e o Dudu do Galo ficava de fora)
    var candidatos = atletas.Select(a => (a, pontos: BuscaPorNome.PontuarAtleta(nome, a.Nome, a.NomeCompleto)))
        .Where(x => x.pontos > 0).OrderByDescending(x => x.pontos).Take(200).ToList();
    var fichas = (await ObterFichaAtletaHandler.Fichas(db, candidatos.Select(x => x.a.Id).ToList(), ct)).ToDictionary(f => f.Id);
    return candidatos.Where(x => fichas.GetValueOrDefault(x.a.Id) is { TemNota: true })
        .Select(x => (x.a, x.pontos, ultimo: fichas[x.a.Id].Registros.GroupBy(r => r.Temporada).OrderByDescending(g => g.Key).First()))
        .OrderByDescending(x => x.pontos).ThenByDescending(x => x.ultimo.Key).ThenByDescending(x => x.ultimo.Sum(r => r.Minutos))
        .Take(8)
        .Select(x => new { x.a.Id, x.a.Nome, Onde = fichas[x.a.Id].Registros.Select(r => $"{r.Clube} · {r.Competicao} {r.Temporada}").FirstOrDefault() }).ToList();
});

api.MapGet("/atletas/{id:int}/parecidos", async (int id, int? temporada, int? idadeMax, IQueryHandler<AtletasParecidos, ResultadoParecidos?> h, CancellationToken ct) =>
    await h.Handle(new AtletasParecidos(id, temporada, idadeMax), ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapGet("/oportunidades", (int? temporada, int? idadeMax, IQueryHandler<BuscarOportunidades, IReadOnlyList<ResumoAtleta>> h, CancellationToken ct) =>
    h.Handle(new BuscarOportunidades(temporada, IdadeMax: idadeMax ?? 23), ct));

api.MapGet("/times", (int? competicao, int? temporada, IQueryHandler<ListarTimes, IReadOnlyList<ResumoTime>> h, CancellationToken ct) =>
    h.Handle(new ListarTimes(competicao, temporada), ct));

api.MapGet("/times/{id:int}", async (int id, int? competicao, int? temporada, IQueryHandler<ObterTime, DetalheTime?> h, CancellationToken ct) =>
    await h.Handle(new ObterTime(id, competicao, temporada), ct) is { } d ? Results.Ok(d) : Results.NotFound());

// Time x time nos números do ano (item 20): campanha, gols, xG, melhor jogador e os clássicos do ano
api.MapGet("/times/{id:int}/contra/{outro:int}", async (int id, int outro, int? competicao, int? temporada, IQueryHandler<ObterTimeXTime, TimeXTime?> h, CancellationToken ct) =>
    await h.Handle(new ObterTimeXTime(id, outro, competicao, temporada), ct) is { } t ? Results.Ok(t) : Results.NotFound());

// Estilo do time na liga: métricas de time (pressão, recuperações altas, field tilt...) ranqueadas contra os outros times
api.MapGet("/times/{id:int}/estilo", async (int id, int? competicao, int? temporada, IQueryHandler<ObterEstiloNaLiga, EstiloNaLiga?> h, CancellationToken ct) =>
    await h.Handle(new ObterEstiloNaLiga(id, competicao, temporada), ct) is { } e ? Results.Ok(e) : Results.NoContent());

api.MapGet("/times/{id:int}/prancheta", async (int id, string? esquema, IQueryHandler<ObterPrancheta, Prancheta?> h, CancellationToken ct) =>
    await h.Handle(new ObterPrancheta(id, esquema), ct) is { } p ? Results.Ok(p) : Results.NotFound());

api.MapGet("/treinadores", (int? competicao, string? nome, int? temporada, IQueryHandler<ListarTreinadores, IReadOnlyList<ResumoTreinador>> h, CancellationToken ct) =>
    h.Handle(new ListarTreinadores(competicao, nome, temporada), ct));

api.MapGet("/treinadores/{id:int}", async (int id, int? temporada, IQueryHandler<ObterTreinador, DetalheTreinador?> h, CancellationToken ct) =>
    await h.Handle(new ObterTreinador(id, temporada), ct) is { } d ? Results.Ok(d) : Results.NotFound());

api.MapGet("/partidas", (string time, string? adversario, DateOnly? de, DateOnly? ate, IQueryHandler<ProcurarPartidas, IReadOnlyList<ResumoPartida>> h, CancellationToken ct) =>
    h.Handle(new ProcurarPartidas(time, adversario, de, ate), ct));

api.MapGet("/partidas/{id:int}", async (int id, IQueryHandler<AnalisarPartida, AnalisePartida?> h, CancellationToken ct) =>
    await h.Handle(new AnalisarPartida(id), ct) is { } a ? Results.Ok(a) : Results.NotFound());

// Pós-jogo do canal: o roteiro guardado (204 se ainda não há) e o pedido para escrever agora.
// Jogo dos últimos 3 dias é atualizado no provedor antes (placar, estatísticas e lances corrigidos depois do apito).
// Mapa de finalizações e de calor (fonte externa, só ligas e pós-jogo); 204 quando não há
api.MapGet("/partidas/{id:int}/mapa", async (int id, IScoutDb db, IMapaDaPartida mapas, CancellationToken ct) =>
{
    var p = await db.Partidas.FirstOrDefaultAsync(x => x.Id == id, ct);
    if (p is null) return Results.NotFound();
    var resumo = (await ProcurarPartidasHandler.Resumir(db, [p], ct))[0];
    return await mapas.Obter(resumo, ct) is { } m ? Results.Ok(m) : Results.NoContent();
});
// "Comentar o jogo" (item 19): os números do jogo com a frase pronta, sem IA. Jogo dos últimos 3 dias é atualizado antes.
api.MapPost("/partidas/{id:int}/comentar", async (int id, int? time, IScoutDb db, Importador importador, PontosParaComentar pontos, CancellationToken ct) =>
{
    var partida = await db.Partidas.FirstOrDefaultAsync(p => p.Id == id, ct);
    if (partida is null) return Results.NotFound();
    if (partida.Data > DateTime.UtcNow.AddDays(-3)) await importador.AtualizarPartida(id, ct);
    return await pontos.Gerar(id, time, ct) is { } c ? Results.Ok(c) : Results.Problem("O jogo ainda não terminou ou não tem placar.", statusCode: 409);
});
api.MapGet("/partidas/{id:int}/pos-jogo", async (int id, IScoutDb db, CancellationToken ct) =>
    await db.RoteirosPosJogo.FirstOrDefaultAsync(r => r.PartidaId == id, ct) is { } r ? Results.Ok(r) : Results.NoContent());
api.MapPost("/partidas/{id:int}/pos-jogo", async (int id, IScoutDb db, Importador importador, RoteiristaPosJogo roteirista, CancellationToken ct) =>
{
    var partida = await db.Partidas.FirstOrDefaultAsync(p => p.Id == id, ct);
    if (partida is null) return Results.NotFound();
    if (partida.Data > DateTime.UtcNow.AddDays(-3)) await importador.AtualizarPartida(id, ct);
    return await roteirista.Gerar(id, ct) is { } r ? Results.Ok(r) : Results.Problem("O jogo ainda não terminou ou não tem placar.", statusCode: 409);
});
api.MapGet("/treinadores/{id:int}/atletas", (int id, IQueryHandler<AtletasDoTreinador, IReadOnlyList<AtletaDoTreinador>> h, CancellationToken ct) =>
    h.Handle(new AtletasDoTreinador(id), ct));

api.MapGet("/treinadores/{id:int}/sugestoes", async (int id, string? funcao, int? idadeMax, IQueryHandler<AtletasParaTreinador, ResultadoAtletasParaTreinador?> h, CancellationToken ct) =>
    await h.Handle(new AtletasParaTreinador(id, funcao, idadeMax), ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapGet("/atletas/{id:int}/times", async (int id, int? temporada, IQueryHandler<TimesParaAtleta, ResultadoTimesParaAtleta?> h, CancellationToken ct) =>
    await h.Handle(new TimesParaAtleta(id, temporada), ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapPost("/chat", async (PedidoChat pedido, AssistenteScout assistente, CancellationToken ct) =>
    pedido.Mensagens is not { Count: > 0 }
        ? Results.BadRequest("Envie ao menos uma mensagem")
        : Results.Ok(await assistente.Responder(pedido.Mensagens, ct)));

// Página pública do jogo com a prévia do link: WhatsApp, X e Instagram leem só o HTML (sem rodar o React), então o título, a
// descrição e a imagem do jogo entram nas meta tags do index.html aqui. Sem jogo ou sem o arquivo, segue como o resto do site.
app.MapGet("/jogo/{id:int}", async (int id, IWebHostEnvironment env, IQueryHandler<ObterPaginaPublica, PaginaPublica?> h,
    Microsoft.Extensions.Caching.Memory.IMemoryCache cache, HttpContext http, CancellationToken ct) =>
{
    var arquivo = Path.Combine(env.WebRootPath ?? "", "index.html");
    if (!File.Exists(arquivo)) return Results.NotFound();
    var html = await File.ReadAllTextAsync(arquivo, ct);
    var pagina = await Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreateAsync(cache, $"publico:jogo:{id}", e => { e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10); return h.Handle(new ObterPaginaPublica(id), ct); });
    if (pagina is not null)
    {
        var (titulo, descricao) = PreviaDoLink.De(pagina);
        // acentos como estão (só <, >, & e aspas viram código): alguns leitores de link mostravam "&#225;" no lugar do "á"
        string A(string s) => System.Text.Encodings.Web.HtmlEncoder.Create(System.Text.Unicode.UnicodeRanges.All).Encode(s);
        var url = $"{http.Request.Scheme}://{http.Request.Host}";
        // a versão muda quando sai o placar: o WhatsApp guarda a imagem pelo endereço e, assim, pega a nova depois do jogo
        var versao = pagina.Partida.GolsMandante is null ? "antes" : $"{pagina.Partida.GolsMandante}-{pagina.Partida.GolsVisitante}";
        var meta = $"""
            <meta property="og:type" content="website" />
            <meta property="og:site_name" content="Galo na Lupa" />
            <meta property="og:title" content="{A(titulo)}" />
            <meta property="og:description" content="{A(descricao)}" />
            <meta property="og:url" content="{url}/jogo/{id}" />
            <meta property="og:image" content="{url}/jogo/{id}/imagem.png?v={versao}" />
            <meta property="og:image:width" content="1200" />
            <meta property="og:image:height" content="630" />
            <meta name="twitter:card" content="summary_large_image" />
            """;
        html = System.Text.RegularExpressions.Regex.Replace(html, "<title>.*?</title>", $"<title>{A(titulo)}</title>")
            .Replace("</head>", meta + "\n</head>");
        html = System.Text.RegularExpressions.Regex.Replace(html, "<meta name=\"description\" content=\"[^\"]*\"", $"<meta name=\"description\" content=\"{A(descricao)}\"");
    }
    http.Response.Headers.CacheControl = "public, max-age=300";
    return Results.Content(html, "text/html; charset=utf-8");
}).RequireRateLimiting("publico");

// A imagem da prévia do jogo (1200x630): palpite antes, placar e gols depois. Sem jogo, a imagem fixa do canal.
app.MapGet("/jogo/{id:int}/imagem.png", async (int id, IQueryHandler<ObterPaginaPublica, PaginaPublica?> h,
    Microsoft.Extensions.Caching.Memory.IMemoryCache cache, HttpContext http, CancellationToken ct) =>
{
    var pagina = await Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreateAsync(cache, $"publico:jogo:{id}", e => { e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10); return h.Handle(new ObterPaginaPublica(id), ct); });
    if (pagina is null) return Results.Redirect("/og-galonalupa.png");
    var chave = $"publico:imagem:{id}:{pagina.Partida.GolsMandante}-{pagina.Partida.GolsVisitante}:{pagina.Palpite?.ChanceMandante}";
    var png = await Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreateAsync(cache, chave, e =>
    {
        e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
        return Task.FromResult(Scout.Api.ImagemDoLink.Desenhar(pagina));
    });
    http.Response.Headers.CacheControl = "public, max-age=600";
    return Results.File(png!, "image/png");
}).RequireRateLimiting("publico");

// O site (React) é servido pela própria API; qualquer rota que não seja /api cai no index.html
app.MapFallbackToFile("index.html");

app.Run();

// O id do usuário logado (gravado no cookie no login)
static int IdDoUsuario(ClaimsPrincipal u) => int.Parse(u.FindFirstValue(ClaimTypes.NameIdentifier)!);

record PedidoChat(List<MensagemChat> Mensagens);
record PedidoLogin(string? Email, string? Senha);
record PedidoAlvo(string? Posicao, int Ordem, string? Anotacao);
