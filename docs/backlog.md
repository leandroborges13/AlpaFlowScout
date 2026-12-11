# Backlog do AlpaFlow Scout

Ideias guardadas para depois. Desde 03/11/2026 o canal do YouTube e do TikTok é a vitrine do Scout (desde 12/11/2026 "Galo na Lupa", @galonalupa): entra primeiro
o que faz o vídeo sair mais rápido, mais bonito ou com um gancho melhor. Cada item sai daqui quando for feito.

## Para o canal (conteúdo mais rápido e com gancho)

1. **Pós-jogo automático** — FEITO em 03/11/2026 (RoteiristaPosJogo + AcompanhamentoPosJogo; ligar com SCOUT_POSJOGO_TIMES=1062
   e SCOUT_WHATSAPP_* no servidor). O maior ganho: quem publica primeiro depois do apito pega a busca.
   - Quando um jogo do Galo termina e as estatísticas chegam, o Scout monta sozinho "onde ganhou/perdeu", as notas e um roteiro
     curto de 40 s, e avisa no WhatsApp do Leandro. Ele só grava a fala por cima.
   - Usa o que já existe: analisar_partida, notas do jogo e percentis.

2. **Cartão vertical da resposta** — FEITO em 03/11/2026 (web/src/ParaVideo.ts: botão em cada resposta e 3 cartões no painel da partida)
   - Gera a resposta em 1080x1920, com letra grande, os números em destaque e o escudo, pronta para o Short.
   - Hoje a resposta é gravada da tela do computador e ampliada na edição: o texto fica pequeno e às vezes cortado.

3. **Sequências e marcas** — FEITO em 08/11/2026 (ferramenta `sequencias` do chat, ObterSequenciasHandler) (gancho de título: "o Galo não perde há 7 jogos")
   - Ferramenta do chat: invencibilidade, jogos sem sofrer gol, sequência de vitórias, maior goleada da temporada, "desde X".
   - A base já tem os placares; é conta em cima de procurar_partidas.

4. **Palpite da IA antes do jogo, e "acertou ou errou?" depois** — FEITO em 08/11/2026 (PalpitesHandler: chances exatas pela força
   Elo + Poisson, guardado em palpites e congelado no apito; ferramentas `palpite` e `historico_palpites` no chat; bloco e cartão
   "Palpite para vídeo" no painel da partida; o AcompanhamentoPosJogo faz o palpite dos jogos do Galo nas 48 h antes)
   - Chance de vitória, empate e derrota do próximo jogo pela força tipo Elo do modelo de chances da liga.
   - Gera dois vídeos por jogo (véspera e pós-jogo) e um motivo para voltar ao canal. Guardar o palpite para mostrar o histórico de acertos.

5. **Página pública de cada análise** (link da bio) — FEITO em 09/11/2026: scout.alpaflow.tec.br/jogo/<id> sem login (placar, gols,
   onde o jogo foi decidido, destaques e palpite; sem foto de atleta nem menor de 18; nunca consulta o provedor), botão
   "🔗 Link público" no painel da partida. Prévia no WhatsApp e no X FEITA em 26/11 (meta tags montadas no servidor em
   /jogo/<id>: título com o placar ou "o palpite do modelo", descrição com gols e se o modelo acertou, imagem og-galonalupa.png).
   - scout.alpaflow.tec.br/a/<id> com a resposta e os cartões, sem login, e um botão "pergunte você também" (cadastro).
   - Transforma quem vem do vídeo em usuário da plataforma.

13. **Palpite em campo neutro** (16/11/2026, por causa da final Galo x Boca em Barranquilla) — FEITO em 16/11/2026
    (ObterCopasDoTimeHandler.CampoNeutro: final da Libertadores e da Sul-Americana; vale no palpite, na força Elo e na
    simulação; `campoNeutro` no palpite e "campo neutro" no painel, na página pública e no cartão. Final Galo x Boca passou
    de 53/26/21 e 1 x 0 para 42/27/31 e 1 x 1.)
    - Hoje o modelo dá vantagem de mando a quem a API lista como mandante, mesmo em final de jogo único em campo neutro.
    - Tirar o mando quando o jogo for em campo neutro (final de copa em jogo único, ou estádio que não é de nenhum dos dois)
      e dizer isso no palpite ("campo neutro").

14. **Cartões do "Para vídeo" na marca Galo na Lupa** (12/11/2026 o canal virou Galo na Lupa, @galonalupa) — FEITO em 16/11/2026
    (ParaVideo.ts: paleta preta/grafite/dourada, listrado da camisa no fundo, selo dourado e rodapé com a lupa desenhada no
    canvas, "Galo na Lupa" e "@galonalupa · dados: AlpaFlow Scout"; prancheta e página pública /jogo no mesmo visual, link do
    canal youtube.com/@galonalupa; roteiro do pós-jogo fecha com "Se inscreve no Galo na Lupa pra ver se o modelo acerta o
    próximo"; clube fora da tabela de cores fica azul claro e o Boca entrou na tabela.)
    - Os cartões do Scout (jogo, atleta, palpite, prancheta) ainda saem no verde do "Futebol em Números".
    - Passar para preto, grafite, branco e dourado (#f5c400), com o logo da lupa (marketing/identidade-lupa no repositório
      do kazapet), para o vídeo sair sem remendo na edição.

15. **Cartão "placar do modelo"** (gancho de inscrição combinado em 13/11/2026) — FEITO em 16/11/2026
    (ParaVideo.cartaoPlacarDoModelo e botão "🎯 Placar do modelo" no palpite do painel da partida: acertos do Galo em
    grande, % e placares cravados, os últimos 5 jogos com ✅/❌/🎯 e o próximo palpite; rota GET /api/palpites/proximo?time=.)
    - "O modelo está em X de Y": acertos de resultado e placares cravados, a partir de `historico_palpites`.
    - Vai no fim do pós-jogo e no fixado dos vídeos ("se inscreve pra ver se ele acerta").

16. **Cartões de intervalo e fim de jogo direto do Scout** — FEITO em 16/11/2026
    (botão "📺 Placar agora" no painel da partida: GET /api/partidas/{id}/ao-vivo busca placar e números no provedor sem
    guardar nada (ApiFootballClient.Consultar com guardar: false, 2 consultas da cota) e gera o cartão do X 1600x900 e o do
    Short 1080x1920 com selo Intervalo, Ao vivo ou Fim de jogo e o que o modelo disse: cravou, acertou ou errou.)
    - Hoje saem de um HTML preenchido à mão (marketing/x/jogo no kazapet): placar, posse, finalizações, no alvo, escanteios e o
      veredito do palpite (cravou, acertou ou errou).
    - O Scout já tem esses números depois do apito: gerar os cartões 1600x900 (X) e 1080x1920 (Shorts) sozinho.

17. **"No alvo" do mapa conta chute bloqueado** (achado no pós-jogo Mirassol 0 x 0 Galo, 16/11/2026) — FEITO em 17/11/2026: no alvo = `is_on_target` sem `is_blocked`
    (Mirassol x Galo agora dá 1 e 2, igual à estatística), campo `Bloqueada` no mapa, "(7 travadas)" na frase do roteiro e no cartão,
    e o próximo jogo do roteiro diz "final única em campo neutro" (CampoNeutro por competição e rodada).
    - A PitchAPI marca `noAlvo` em chute bloqueado: Galo 8 "no alvo" = 1 no alvo + 7 bloqueados da API-Football; Mirassol 5 = 2 + 3.
    - O roteiro automático (FraseDoMapa) e o cartão do mapa usam esse número e contradizem a estatística do jogo e o aspecto
      "Finalizações no alvo" (percentil 3).
    - Corrigir: no roteiro e nos cartões, o "no alvo" vem da estatística da API-Football; no mapa, separar bloqueado (cor própria)
      quando der para saber, ou só "finalizações" sem dizer no alvo.
    - Junto: o roteiro disse "o Galo recebe o Boca" numa final em campo neutro; usar o CampoNeutro (item 13) no próximo jogo.

18. **Métricas de time da PitchAPI (/v1/matches/{id}/advanced)** — ideia de 18/11/2026, a partir do perfil @ovitorscout (Instagram, 15 mil)
    - **FEITO em 18/11/2026 (menos o cartão do Para vídeo):**
      - tabela estilos_no_jogo, preenchida por ColetaPitch.ColetarEstilos na AtualizacaoDiaria (até 150 jogos/dia) e pelo comando
        `pitch-estilos <liga> <temporada> [max]`;
      - consulta ObterEstiloNaLiga (média por jogo, posição e frase pronta, com mínimo de 5 jogos), servida em
        GET /api/times/{id}/estilo e pelo comando `estilo <clube>`;
      - seção "Como joga, na <liga>" no painel do time;
      - no roteiro do pós-jogo: EstiloDoJogo (do banco ou direto da PitchAPI logo depois do apito, por IEstiloDaPartida) e as
        frases do ranking em que o time está entre os 3 de cima ou de baixo.
    - **Cartão FEITO em 26/11/2026** (cartaoEstiloNaLiga no ParaVideo.ts): "🎬 Para vídeo" na seção "Como joga" do painel do time
      (título = a métrica mais na ponta) e "📊 Como joga cada um" no palpite do painel da partida (posição dos dois times lado a
      lado, para o pré-jogo). Dourado = 3 de cima ou de baixo.
    - O endpoint traz por jogo e por time:
      - pressão e recuperação: ppda, high_turnovers (recuperações no campo adversário), counterpress_regains_5s;
      - posição: avg_defensive_action_x (altura da defesa), field_tilt;
      - estilo de ataque: direct_attacks e buildup_attacks;
      - também passes progressivos, xT e VAEP do time.
    - Nada disso é guardado hoje.
    - "Onde o time perde a bola" = high_turnovers do adversário no jogo.
    - Teste em 18/11 (Série A e liga argentina de 2026, todos os jogos):
      - Galo: 2º que mais perde a bola no próprio campo (9,1 por jogo) e 17º em PPDA (pressiona pouco).
      - Boca: 5º em PPDA na Argentina e 1º em ataques diretos.
    - Fazer:
      - tabela de desempenho do time por jogo vinda do /advanced, coletada na AtualizacaoDiaria;
      - ranking na liga (posição e média) no painel do time e da partida;
      - frase no roteiro automático ("o Galo é o 2º que mais perde a bola no próprio campo");
      - cartão "ranking do time na liga" no Para vídeo.
    - Cuidado: a métrica é da PitchAPI. O Wyscout mede diferente, e números de fontes diferentes não se comparam.

19. **"Leandro Borges comenta": opinião com o rosto e os números, depois de cada jogo** — ideia de 18/11/2026, a partir do vidIQ
    - **Fazer:** a partir do pós-jogo da final (21/11) ou na semana seguinte.
    - **"Pontos para comentar" FEITO em 26/11/2026** (PontosParaComentar, sem IA): botão "🗣️ Comentar o jogo" no pós-jogo do
      painel da partida (POST /api/partidas/{id}/comentar, atualiza o jogo dos últimos 3 dias antes) e o comando
      `comentar <partida> [time]` na coleta (sem login, pelo ssh). Pontos: placar com gols e expulsão, finalizações do mapa,
      melhor do time pela nota (com os chutes no alvo dele), de que lado saiu o passe de cada gol sofrido (X da escalação do
      rival), perdas de bola no próprio campo x média na liga, o que o modelo disse e o próximo jogo.
    - **Por quê:**
      - Nos Shorts do Galo que mais estouraram no mês, o formato "torcedor comenta" se destaca. O "HG Comenta empate do Galo contra
        o Mirassol" (GALO SEMPRE) fez 118 mil views em 3 dias, com 2 a 3 minutos de opinião com o rosto.
      - Ninguém no nicho faz isso com dados.
    - **Formato:**
      - Short de 2 a 3 min, gravado logo depois do apito.
      - Na tela: os cartões do Scout (placar, onde o jogo foi ganho ou perdido, nota da IA, a frase do estilo na liga).
      - Na fala: opinião do Leandro.
      - Título com nome próprio e afirmação, como "LEANDRO BORGES COMENTA: ...".
    - **No Scout:**
      - O roteiro do pós-jogo já existe.
      - Falta uma versão "pontos para comentar": 4 ou 5 números com a frase pronta, em vez de uma fala lida.
      - Pode virar um botão "Comentar o jogo" no painel da partida.

20. **Galo x Cruzeiro nos números do ano** — ideia de 18/11/2026, a partir do vidIQ
    - **Cartão "time x time" FEITO em 02/12/2026** (ObterTimeXTime, GET /api/times/{id}/contra/{outro}; cartaoTimeXTime no
      ParaVideo.ts): no painel do time, o seletor "⚖️ Time x time: comparar com…" (times da mesma liga pela posição) gera dois
      cartões: os números do ano (posição, pontos, campanha, gols pró e sofridos, xG feito e sofrido por jogo somado dos atletas
      na PitchAPI, melhor jogador pela nota entre quem segue no clube e jogou 40%+ dos minutos do mais usado, sem goleiro) com o
      dourado em quem leva a melhor, e embaixo os clássicos do ano em todas as competições (até 4, com o saldo); mais o "como joga
      cada um" do estilo na liga. Galo x Cruzeiro 2026 (banco local): 8º x 3º, 52 x 69 pontos, xG 1,29 x 1,60, Vitor Hugo 63 x
      Jonathan 79; clássicos Galo 2 · 1 empate · Cruzeiro 1.
    - **Roteiro e cartões prontos em 11/12/2026** (marketing/video/scout-galo-x-cruzeiro no kazapet, local): 6 takes, tela cheia.
      Números finais da Série A: Galo 10º 52 pts x Cruzeiro 3º 72; 6 clássicos no ano (Mineiro incluído, que o Scout não tem):
      Galo 3 · 1 empate · Cruzeiro 2. `json contra <clube> <outro>` no coletor tira o time x time sem login. Falta gravar.
    - **Por quê:** entre os Shorts que mais estouraram no nicho do Galo no mês, a rivalidade com o Cruzeiro (zoação e "reação dos
      rivais") aparece várias vezes, com 50 a 200 mil views. Com dados dá para entrar nesse assunto sem baixar o nível.
    - **Conteúdo, os dois em 2026:**
      - campanha e pontos no Brasileirão;
      - gols pró e contra;
      - xG;
      - estilo na liga (item 18: quem pressiona, quem perde a bola no próprio campo);
      - melhor jogador de cada um pela nota da IA;
      - o clássico do ano.
    - **Formato:** Short de 45 s com 4 ou 5 cartões ("lado a lado") e um post no X com os mesmos cartões.
    - **No Scout:**
      - Quase tudo já sai das consultas de time e do estilo na liga.
      - Falta um cartão "time x time" no Para vídeo, aproveitando o lado a lado do raio-x de atletas.

21. **Atleta que saiu do clube continua no elenco** (achado em 21/11/2026, véspera da final)
    - **FEITO em 24/11/2026 (ElencoAtual.Avaliar/Decidir):** jogo = titular na escalação ou minutos na estatística por partida
      (PitchAPI, pega quem saiu do banco). Fora do elenco: jogou por outro clube depois do último jogo pelo clube ("saiu: joga pelo
      X desde MM/AAAA"), ou sem jogo pelo clube há mais de 60 dias contados até o último jogo do clube ("fora dos jogos desde...";
      saída, empréstimo ou lesão). Sem jogo registrado (liga sem escalação), fica. Aplicado na prancheta (some), no elenco do time
      e no chat (lista à parte ForaDoElenco, só na temporada atual) e na busca (campo Situacao; SoElencoAtual tira).
      Conferido no banco em 24/11: Hulk (Fluminense), J. Alonso (Atlanta United) e I. Román (fora desde 31/05) saem; os outros 30 ficam.
      **Principais da tela do time FEITO em 04/12/2026:** a lista "principais" (ObterTime) ainda trazia o Hulk com nota 84 e a linha
      somada de Galo e Fluminense; agora, na temporada mais recente, passa pelo mesmo ElencoAtual (vínculo pelo clube da tela).
      O card do atleta mostra a Situacao em cor de aviso. **Confirmação pela transferência FEITA em 26/11** (ElencoAtual.
      ConfirmarPelaTransferencia): o "fora dos jogos" vira "emprestado ao X"/"transferido para o X" pelas transferências da API-Football
      já guardadas no banco (sem gastar consulta), ou "sem transferência registrada: lesão ou fora dos planos".
    - **O problema:** a prancheta e o elenco do time (/api/times/{id}/prancheta) listam quem tem estatística pelo clube na
      temporada. Por isso o Hulk, que foi para o Fluminense, aparecia no Galo com nota 83, a 2ª maior do elenco. Também
      apareciam o Junior Alonso e o Iván Román, sem jogo pelo Galo desde 15/09.
    - **O risco:** vídeo ou roteiro citando jogador que não está mais no time.
    - **Fazer:**
      - marcar como "fora do elenco" quem não aparece em nenhuma escalação ou banco do clube nos últimos 60 dias;
      - quando der, confirmar pela transferência (API-Football /transfers ou Bzzoiro: elenco por time e transferências);
      - na prancheta, no elenco, na provável e no chat, só entra quem está no elenco atual;
      - na nota da temporada, mostrar "saiu em <mês>" em vez de sumir com o atleta.

22. **Ferramentas para crescer o canal: testar no planejamento de segunda (23/11/2026)** — conversa de 22/11/2026
    - **Fazer:** na manhã de segunda (23/11), antes do pré-jogo do Galo x Corinthians de quarta.
    - **Por quê:**
      - Os Shorts alternam picos (provável: 387) e quedas, o X quase não entrega e o TikTok novo não pegou.
      - Dos vídeos longos, os que funcionaram foram os de antes do jogo, com rosto na miniatura:
        - Os garotos do Galo: 91;
        - Galo x Grêmio: dá pra virar?: 68;
        - Paredes x Fred: 52.
      - Os de depois do jogo com miniatura só de cartão ficaram em 42 e 5.
    - **Para testar:**
      - **YouTube Studio, grátis:**
        - Insights → aba "Pesquisa": o que o público busca. Usar no título do pré-jogo do Corinthians.
        - "Testar e comparar": A/B de título e miniatura no próximo vídeo longo, com rosto x só cartão.
      - **Metricool, plano grátis:**
        - Painel único de YouTube, IG, FB, TikTok e X, com relatório semanal e melhores horários de cada rede.
        - O Leandro cria a conta e conecta as redes. Depois disso, o planejamento usa os dados de lá.
      - **Google Trends:** buscas sobre o Galo em MG antes e depois do jogo, para escolher título e gancho.
      - **TikTok Creative Center:** hashtags e sons em alta no Brasil, para o @galoemnumeros.
      - **vidIQ, funções que ainda não usamos:**
        - comment_insights e subscriber_insights;
        - title_thumbnail_wins;
        - postagem social: se publicar Reels e TikTok pelo vidIQ, troca parte do trabalho manual no Chrome. Testar com 1 vídeo.
    - **Fora:** TubeBuddy (faz o mesmo que o vidIQ) e corte automático tipo Opus Clip (a edição já é nossa).
    - **Resultado esperado:** decidir quais ficam na rotina semanal e registrar no plano da semana.

23. **Mapa de mercado fora do Brasil: "o centroavante que o Galo precisa"** — ideia de 23/11/2026 (depois do vice e do "Barba ou Bracks")
    - **O problema:** o Scout só ranqueia atletas da Série A. Em jogos de copa entram só os times da Série A, e a liga argentina
      está na PitchAPI e na Bzzoiro, mas não está cadastrada. Então não dá pra responder "quem o Galo deveria contratar" olhando
      a América do Sul.
    - **Por quê:** o assunto da semana é a falta de centroavante (artilheiro do Galo na Série A tem 5 gols; Cassierra 3 em 1.215
      min). Short e vídeo longo do tipo "5 centroavantes que cabem no Galo" com nota da IA é pauta da janela (dez a fev).
    - **Fazer, nesta ordem:**
      1. Cadastrar ligas sul-americanas 2026 — **Argentina FEITA em 23/11/2026** (`importar 128 2026`: 30 clubes, 1.203 atletas,
         501 jogos com escalação, ~1.100 consultas; PitchApi.Ligas[128]). Liga de fora do Brasil só entra em ranking, busca e
         lista de times quando pedida (`incluirExterior` em CarregarLinhas/CompeticoesAlvo/CarregarTimes); atleta, time e
         treinador de lá abrem normalmente. Centroavantes 900+ min com maior nota na liga: Passerini (Belgrano) 78,6, N. Fernández
         (Belgrano) 63,3, R. Martínez (Talleres, 14 gols) 60,9, Módica (Gimnasia M., 14 gols) 58,6, Merentiel 58,6.
         **Colômbia (239) e Equador (242) FEITAS em 23/11/2026** (815 e 564 atletas; PitchAPI l_1xXulJ e l_1dmt9H). Centroavantes:
         Bustos (Santa Fe) 81,5, Morelos (Nacional, 16 gols) 79,8, Sandoval (Tolima) 79,2, Muriel (Junior, 16 gols) 75,9;
         Equador: Reasco (IDV) 66,7, Fajardo (U. Católica, 13 gols) 64,3. **Uruguai pelas copas (24/11/2026):** a liga segue sem estatística por atleta (API-Football 2026 só traz 8 atletas sem minutos; 2025 só minutos e gols), mas os clubes uruguaios, paraguaios, chilenos, peruanos, bolivianos e venezuelanos têm Libertadores e Sul-Americana completas na base. Consulta BuscarRevelacoesDeCopa (ferramenta revelacoes_de_copa do chat): atletas de clubes sem liga na base, pela nota na copa contra todos do torneio (o caminho do Arrascaeta). **Uruguai (268) fora da importação de liga:** a API-Football não traz
         estatística de temporada por atleta da liga uruguaia (só da Libertadores), e nem a Bzzoiro nem a PitchAPI têm a liga.
         Uruguaio que joga em outra liga aparece por ela. Chile: a Bzzoiro tem (liga 111); conferir na API-Football antes.
         - Argentina (PitchAPI l_45VZuL, Bzzoiro 85, API-Football 128);
         - depois Colômbia, Uruguai, Equador, Chile e Paraguai (conferir cobertura na PitchAPI e na Bzzoiro; a API-Football
           cobre todas enquanto o Pro durar, até ~09/12).
         - Começar só pelos atacantes e meias, para caber na cota.
      2. **FEITO em 23/11/2026 (ForcaDasLigas, NotaNaReferencia; GET /api/ligas/forca; comando `placares <liga> <temporada>`).**
         Força pelos jogos de Libertadores e Sul-Americana de 2025 e 2026 entre clubes de ligas diferentes, com mando, descontando
         o nível do clube na própria liga (saldo por jogo no nacional) e prior que puxa para zero (liga com menos de 20 jogos fica
         sem ajuste). Em 23/11: Argentina −0,07 gol/jogo (97 jogos), Equador −0,21 (62), Colômbia −0,79 (50). Nota convertida:
         percentil do atleta no setor da liga dele → normal → + deslocamento (força ÷ (desvio do saldo dos times da Série A × √11))
         → nota no mesmo percentil da Série A. Busca com liga de fora ordena por ela; card e painel mostram "na Série A" e "na liga".
         Ex.: Morelos 79,8 na Colômbia → 67,5 na Série A; Passerini 78,6 → 79,1.
         **Portugal (94), México (262) e MLS (253), 2026: importação em 23/11 à noite, direto no servidor.** Ponte com o Brasil pelo
         Mundial de Clubes 2025 (15), Leagues Cup (772) e Champions da Concacaf (16). Liga com menos de 10 jogos diretos contra a
         Série A sai como estimativa ("≈"); sem 20 jogos na amostra, fica fora da busca misturada com aviso.
         Plano original:
         **Nota comparável entre ligas:** hoje a nota e o percentil são calculados dentro da competição. Um 85 na liga uruguaia não
         vale um 85 na Série A. Criar um fator de força da liga (Elo dos clubes, resultados em Libertadores e Sul-Americana) e
         mostrar sempre "nota na liga dele" e "nota ajustada à Série A".
      3. **Busca "perfil de mercado":** função, idade máxima, minutos mínimos, liga e contrato/valor (Bzzoiro tem contrato e
         valor de mercado), ordenada pela nota ajustada.
         **FEITO em 24/11/2026 (menos contrato e valor):** BuscarPorPerfil ganhou `Mercado` (sem liga pedida: Série A + todas as
         ligas de fora na régua da Série A; Série B e C saem por não terem conversão), `MinutosMinimos`, `ExcluirClubeId` (o próprio
         Galo) e `SoElencoAtual`; cada resultado traz `Situacao` (item 21). POST /api/busca e a ferramenta buscar_atletas do chat
         (mercado, minutosMinimos, excluirClube, soElencoAtual). Tela FEITA em 26/11: botão "🔎 Mercado" (PainelMercado.tsx).
         **Valor de mercado e contrato FEITO em 24/11/2026** (pedido do Leandro: "não dá pra propor um Mbappé; o valor tem que ser
         equiparado ao de quem atua no Brasil"): colunas valor_mercado (euros), contrato_ate e valor_lido_em em atletas;
         ColetaBzzoiro.PreencherValores (elenco /api/players/?team=, ligado por nome; LigasDeValor mapeia 17 ligas, sem Rússia,
         Ucrânia, Catar e Emirados; cada clube relido a cada 7 dias, 60 clubes/dia na AtualizacaoDiaria; comando `valores-bzzoiro`).
         Busca: `RealidadeBrasileira` (teto por setor = percentil 90 dos valores conhecidos da Série A; padrão no chat em modo mercado
         e no "sem espaço") e `ValorMaximo`. Sem valor conhecido, entra sem o número. Card e lado a lado mostram valor e contrato.
      4. **Cartão "lado a lado" para vídeo:** candidato x Cassierra, com gols por 90, finalização, duelos aéreos e participação.
         **FEITO em 24/11/2026:** GET /api/atletas/{id}/lado-a-lado/{outro} (ObterLadoALado: 8 linhas do setor do candidato, número por
         90 min ou %, percentil no setor da liga de cada um, quem vence pelo número; notas na régua da Série A com "≈"; Situacao de
         cada um) e GET /api/atletas/procurar?nome= (busca tolerante, só quem tem nota). Na tela: botão "⚖️ Lado a lado" no painel do
         atleta → digita o nome → escolhe → cartão 1080x1920 (cartaoLadoALado no ParaVideo.ts). Duelo aéreo ainda é aproximação
         (duelos ganhos no geral; o provedor não separa).
    - **Depois (internacional):** Portugal, México, MLS e ligas de onde o Brasil costuma comprar (Bzzoiro e PitchAPI cobrem várias).
      Avaliar custo antes.
    - **Cuidados:**
      - Não afirmar que o clube "vai contratar": é sugestão pelos números.
      - Conferir se o atleta ainda está no clube (item 21).

24. **Mercado além da América do Sul: Leste Europeu, Oriente Médio e sul-americanos sem espaço na Europa** — combinado em 23/11/2026
    - **Prazo:** antes do fim do API-Football Pro (~09/12/2026). A cota é de 7.500 consultas por dia e zera às 21h (meia-noite UTC).
    - **TUDO FEITO em 24/11/2026 (adiantado; ~2.560 consultas no dia), rodando no alpaflow-casa (`coleta-fila.sh`):**
      - Portugal completo; pontes 15/772/16 importadas. `pitch 262 2026` dava 0 jogos: **resolvido em 26/11** (a PitchAPI usa
        "2026/2027" no México e no calendário europeu; PitchApi.Temporada converte). Ligadas também: Portugal 94, MLS 253, Rússia 235,
        Emirados 301 e Catar 305. Arábia Saudita e Uruguai não estão na PitchAPI.
      - Rússia 235, Arábia 307, Ucrânia 333, Emirados 301 e Catar 305, temporada 2026 completa com escalação (120, 105, 96, 56 e 60
        jogos; 223, 218, 164, 83 e 114 atletas com 450+ min), já na SCOUT_ATUALIZAR. Sem ponte com a Série A: nota só na liga.
      - Europa (39, 140, 135, 78, 61, 203, 88, 144) temporadas 2026 e 2025 com `--sem-escalacoes` (~740 consultas, ~10 mil atletas).
      - Consulta "sem espaço": BuscarSemEspaco (GET /api/mercado/sem-espaco e ferramenta sul_americanos_sem_espaco do chat).
        Encostado = sul-americano (ou nacionalidade pedida) com menos de 30% dos minutos do clube na temporada atual (clube com 5+
        jogos; jogos do clube ≈ máximo de jogos de um atleta dele, porque não há escalação); referência = a liga mais recente com
        450+ min, com a nota daquela liga. Conferido em 24/11: Richarlison (Tottenham, 7%), Endrick (Real, 9%), Neres (Napoli, 12%).
      - Atenção: nomes de liga repetidos ("Premier League" da Inglaterra, Rússia e Ucrânia; "Serie A" da Itália): mostrar o país junto.
    - **Ordem combinada:**
      1. **24/11:**
         - terminar Portugal (`importar 94 2026`, que parou na cota em 23/11);
         - placares das pontes (`placares 15 2025`, `772 2025`, `772 2026`, `16 2025`, `16 2026`);
         - `pitch 262 2026`.
      2. **25–26/11:** importação completa (~1.000 consultas cada) de:
         - Rússia (235) e Ucrânia (333);
         - Arábia Saudita (307), Emirados (301) e Catar (305).
         Conferir os ids e a temporada atual em /leagues antes.
         - Ponte com o Brasil quase nula (Fluminense x Al Hilal no Mundial de Clubes): nota na liga e "≈ na Série A" como
           estimativa, ou fora da busca misturada se não houver 20 jogos na amostra.
      3. **27/11: sul-americanos sem espaço na Europa.**
         - **Ligas:** Inglaterra 39, Espanha 140, Itália 135, Alemanha 78, França 61, Turquia 203, Holanda 88, Bélgica 144.
         - **Temporadas:** atual e anterior.
         - **Importação:** `importar <liga> <temporada> --sem-escalacoes`. Só elencos e minutos da temporada, ~60–100 consultas
           por liga; ~1.200 no total.
         - **Consulta nova "sem espaço":**
           - atleta de nacionalidade sul-americana com pouca participação na temporada atual (ex.: < 30% dos minutos possíveis);
           - com o que fez na anterior, ou na última liga em que jogou com 450+ minutos;
           - filtros de posição e idade.
         - **Atenção:** o motor de nota exige 450 minutos. Quem está encostado não tem nota na temporada atual, então a lista usa
           a temporada anterior. Sem escalação, a função vem da posição do provedor, que é mais grosseira.
         - **Conferir transferência recente antes de citar** (item 21).
    - **Para o canal:**
      - "o centroavante que o Galo precisa" com América do Sul, Oriente Médio e os encostados na Europa;
      - "brasileiros sem espaço na Europa que caberiam no Galo".
      Sempre como sugestão pelos números, sem dizer que o clube vai contratar.

25. **Trajetória com gols e assistências por clube** — pedido do Leandro em 24/11/2026 (no painel do Boyé)
    - **FEITO em 26/11/2026 (menos o cartão):** HistoricoDoAtleta.NumerosPorTemporada busca /players?id=&season= das últimas 8
      temporadas da trajetória (1 consulta por temporada; temporada passada guardada para sempre, a atual por 1 dia; a que falhar
      fica de fora). Cada clube traz Numeros (jogos, minutos, gols, assistências por temporada, liga + copas somadas) e Selecao
      (time com o nome do país, fora dos totais de clube). O painel mostra o total por clube, gol por 90 min e a linha por
      temporada. **Cartão FEITO em 26/11** (cartaoTrajetoria: "🎬 Trajetória em gols" na seção Trajetória do painel do atleta, até 9
      linhas clube x temporada com barras de gols e assistências). Comando `trajetorias [max]` da coleta guarda a trajetória dos
      candidatos de mercado (G+A por 90 nas ligas de fora + sem espaço) antes do fim do Pro.
    - **Antes:** a seção "Trajetória" do painel do atleta lista só clube e temporadas (HistoricoDoAtleta: /players/teams e
      /transfers da API-Football). Não diz o que ele fez em cada passagem.
    - **Por quê:** é o argumento de mercado: "fez 11 gols no Alavés, 9 no Oviedo, 15 no Elche". Mostra se o atleta repete o
      desempenho de clube em clube ou se teve um ano fora da curva (caso do Arce: 5 gols em 2025, 9+9 em 2026).
    - **Fazer:**
      - em cada linha da trajetória: jogos, gols e assistências por clube e temporada (e minutos, para dar o gols por 90);
      - temporadas que já estão na base: direto da tabela estatisticas (liga e copas), sem custo;
      - temporadas antigas: /players?id={atleta}&season={ano} da API-Football (1 consulta por temporada, guardar em cache como as
        respostas do provedor); fazer só sob demanda (quando o painel abre) e com limite, para não estourar a cota;
      - depois do fim do Pro (~09/12): ver se a Bzzoiro tem o histórico por temporada (o elenco traz `transfers`); senão, fica
        só o que já estiver em cache e o que está na base;
      - cartão "Trajetória em gols" para vídeo (barras por clube), no visual do canal.
    - **Cuidado:** seleção (Argentina 2022) aparece na trajetória: separar seleção de clube nos totais.

26. **Scout visual: dashboards de comparação e de garimpagem** — pedido do Leandro em 24/11/2026
    - **Por quê:** é o produto que a lista de espera vai receber (degrau 3: Scout aberto, torcedor e pro). Hoje o Scout é bom em
      dado e em cartão de vídeo (canvas), mas a tela de análise é texto e tabela. Quem paga quer explorar sozinho.
    - **Referências para estudar antes de desenhar:**
      - **Simonetti (Felipe Simonetti, Futebol Máximo 939 mil inscritos e Simonetti Análises 106 mil)**. Vídeo de 24/11/2026,
        "3 contratações arrumam o Galo para 2027" (youtu.be/r8bfJhMf4AQ): ele usa a própria ferramenta, simonettistats.com.br.
        - **Perfil:** radar e barras de percentil por posição e liga, ou contra todas as ligas, em grupos com nomes simples:
          ameaça criativa, defesa proativa, eficiência no desarme, progressão por passe, jogo de ligação e volume aéreo. Tem
          tabela verde/vermelho e as "bolinhas" com a distribuição da liga.
        - **"Gêmeo":** % de similaridade, com filtro de liga e posição (nós temos /parecidos).
        - **Comparar:** "vence em 17 de 24 indicadores", lista de quais ganha e "pontos de atenção" (os 6 piores).
        - **Gráficos:** dispersão com eixos livres, Venn de até 3 limiares e evolução de um indicador por temporada.
        - **Ranking:** total ou por 90; ranking só com quem jogou ≥ 40% dos minutos do mais usado da posição.
        - **Mais:** 200+ indicadores e 12 ligas (as 5 grandes, Holanda, Portugal, Rússia, Brasil A/B, Argentina, Colômbia e Chile).
          Grátis com anúncio; "Stats vitalício R$ 97" na Black Friday.
        - **Planejador de elencos (planejadordeelencos.com.br):**
          - FICA, SAI ou EMPRESTA por jogador, com saldo de compra e venda em €;
          - reforço buscado na base;
          - escalação com titular, reserva e 3ª opção, que vira imagem;
          - dados do SportsBase, Transfermarkt e 365Scores.
        - **No vídeo:** cita o histórico de lesões (Transfermarkt) e a carreira temporada a temporada (365Scores). Indica 3 nomes
          por posição, um por faixa de preço, e entre eles o **Arce**, o mesmo do nosso vídeo de 27/11.
        - **O que nos falta para ficar nesse nível:** radar e percentil por grupo, dispersão livre, "vence X de Y", evolução por
          temporada (item 25), lesões e planejador com saldo (a prancheta já existe).
        - **Telas que o Leandro gostou (prints de 24/11, comparação Bareiro x Arce e Venn):**
          - **Cabeçalho da comparação:** cartão por atleta com foto, "VENCE 9 de 13" e "parecido com X: 63%"; abaixo, a barra
            "placar" de quem vai melhor em cada indicador (4 x 9, com os empates à parte).
          - **Radar:** sobreposto, com curva suavizada e preenchimento translúcido na cor de cada atleta.
          - **Linhas de bolinhas:** por indicador, uma bolinha por atleta no percentil, um traço na mediana e o valor de quem
            vence em destaque. Ficam em "Fundamentais da posição" e depois em "Outros indicadores", por grupo (chutes, criação,
            xG, passes, duelos).
          - **Venn:** até 3 limiares (ex.: gols ≥ 5, assistências ≥ 4, chances criadas ≥ 15), com o avatar de cada atleta na
            interseção e "+N" quando não cabe.
          - **Fraqueza:** o percentil é "na posição, todas as ligas", sem ajuste pelo nível da liga. Nós temos a régua da Série A:
            mostrar os dois percentis (na liga dele e na régua).
          - **Cuidado com amostra pequena:** "passes decisivos certos 100%" aparece para os dois. Esconder percentual com poucas
            tentativas.
        - **Nosso diferencial:** régua entre ligas (ForcaDasLigas), teto financeiro pela Série A, contrato, palpite do modelo e
          chat em linguagem natural.
      - o que os clubes usam para garimpar: Wyscout, Hudl StatsBomb, SkillCorner (físico), TransferRoom (mercado),
        SciSports e Scout7. O fluxo deles: filtro por dado → vídeo → observação ao vivo → lista curta → "time sombra"
        (shadow team) por posição → relatório.
    - **Raio-X do atleta FEITO em 02/12/2026** (cartão de vídeo, botão "🩻 Raio-X" no painel do atleta), inspirado no card de jogador
      do Simonetti: iniciais nas cores do clube e a nota em destaque; 6 barras de atributo (FIN, DRI, CRI, PAS, DEF, DUE = média dos
      percentis no setor; goleiro só DEF e PAS), o mais forte em dourado; "onde joga" pela posição na escalação (não temos mapa de
      calor da temporada); 4 parecidos com %; até 3 pontos fortes (metade de cima do setor) com o ranking e 1 ponto de atenção
      tirado só dos blocos principais da posição.
    - **Tela 1 FEITA em 04/12/2026 (menos a nota jogo a jogo):** no "Perfil de atributos" do painel do atleta, radar dos 6
      atributos do raio-x (média dos percentis no setor) e barras de percentil por grupo (os blocos do cartão, com o número por
      90 min). Atleta de liga de fora ganha o 2º polígono, azul tracejado: cada percentil levado para a régua da Série A como na
      nota (percentil → desvio + deslocamento da liga → percentil; `PercentilSerieA` no cartão, `ReguaSerieA` com a força).
      **O que faltava, FEITO em 06/12/2026:**
      - nota jogo a jogo (ObterNotasPorJogo, GET /api/atletas/{id}/notas-por-jogo): botão "📈 Ver a nota jogo a jogo" no Perfil de
        atributos, sob demanda porque analisa cada partida (últimos 20 jogos na competição de mais minutos; titular pela escalação
        ou com minutos na PitchAPI). Gráfico de barras com a linha de 50 e a média; contorno = jogo com gol ou assistência.
      - % com poucas tentativas: finalização, drible e duelo já tinham piso (10, 10 e 20); a precisão de passe ganhou piso de 50
        passes na temporada (MotorDeAnalise.MinimoPassesPrecisao; 54 de 9.911 atletas com 450+ min perderam o número).
      - radar no cartão de vídeo: cartão "Radar" (cartaoRadar) sai junto com o Raio-X, com o polígono da régua da Série A em azul
        tracejado para atleta de fora. Achado no teste: o cartão do Y. Arce (Liga Pro 2026, 2.763 min) vinha nulo.
      Causa: sem data de nascimento, o motor deixa o atleta de fora (regra dos 18, de propósito). Eram 164 atletas com 450+ min em
      2026, quase todos de liga de fora: o PreencherNascimentos só lê clubes das ligas brasileiras e das copas. CORRIGIDO em 04/12:
      a coleta de valores (que já lê o elenco dos clubes de fora na Bzzoiro) completa a data quando falta; `valores-bzzoiro 1000 sem-data`
      relê os clubes com atleta sem data. Rodado em 04/12: 376 datas completadas, os sem data com 450+ min em 2026 caíram de 164
      para 70 (a Bzzoiro não tem a data ou o nome é ambíguo). O Arce entrou: nota 53, régua da Liga Pro -0,12 desvio. A ligação de
      nomes passou a exigir a inicial (o "Kener Arce" ligava com o nosso "Y. Arce" e o conflito apagava a data).
      **A Bzzoiro aposentou a API v1 (410 Gone, visto em 04/12/2026):** tudo migrado para /api/v2/ no mesmo dia (agenda, copas,
      buracos da PitchAPI, nascimentos e valores). Mudanças: times do evento por `home_team_id`/`home_team`; temporada por
      `season_id` (o ano vem de /api/v2/leagues/{id}/ → current_season); elenco por `team_id`; `market_value_eur`; desempenho por jogo
      em /api/v2/events/{id}/player-stats/ (só ids: nome pelo elenco dos dois times; drible = total_contest/won_contest).
    - **Telas (ordem sugerida):**
      1. Painel do atleta com radar de percentis por função (contra a liga dele e na régua da Série A), barras de percentil por
         grupo (finalização, criação, defesa, posse) e linha do tempo da nota por jogo.
      2. Comparação de 2 a 4 atletas: radares sobrepostos, tabela por 90 com destaque de quem ganha cada linha (evolução do
         "⚖️ Lado a lado"). **FEITA em 09/12/2026:** botão "⚖️ Comparar" no painel junta até 3 atletas (de qualquer liga) e
         "📊 Comparar" abre a tela: cartão por atleta com nota na régua da Série A, "VENCE X de N" e "parecido com o 1º %",
         barra do placar, radar sobreposto e linhas de bolinhas (percentil de cada um, traço na mediana) por grupo; atleta de
         outra posição vem marcado e sem "parecido". Endpoint `GET /api/atletas/comparar?ids=`. "🎬 Cartão lado a lado" segue
         para vídeo (1 escolhido).
      3. Garimpagem: dispersão (ex.: gols/90 x xG/90, idade x nota, valor x nota), com filtros de liga, idade, valor, contrato e
         minutos; clicar no ponto abre o atleta. Quadrante "barato e bom" em destaque. **FEITA em 09/12/2026:** no "🔎 Mercado",
         botão "📍 Dispersão" (ao lado de "📋 Lista") com os mesmos filtros e mais Liga e "Contrato até". A busca vai com
         `dispersao: true` (até 400 atletas, os de nota mais alta, com os números por 90 em `Pontos`). Eixos livres: nota na
         régua da Série A, valor (escala log), idade, minutos, meses de contrato e os indicadores por 90. As linhas tracejadas
         são as medianas; o quadrante bom nos dois eixos fica destacado ("barato e bom" com valor × nota) e os 8 mais
         extremos ganham nome. Cor: liga brasileira, de fora convertida, e bolinha vazada para liga sem régua (nota da
         própria liga). Não temos xG, então não há gols × xG. Junto veio a compressão de respostas na API (Brotli/Gzip): os
         512 KB da dispersão levavam 13 s pelo túnel da Cloudflare.
      4. Lista curta e time sombra: salvar alvos por posição, notas do usuário, alerta quando o alvo joga ou o contrato entra no
         último ano. **FEITA em 09/12/2026:** botão "⭐ Lista curta" no topo e "☆ Lista curta" no painel do atleta (posição do
         time sombra sugerida pela função, ordem 1ª/2ª/3ª ou "só observar", anotação). Tabela `alvos_lista_curta`, um alvo por
         usuário e atleta, pelo id do login. A tela tem duas vistas: o time sombra num 4-3-3 com as 3 opções de cada posição,
         e a lista por posição, onde dá para mudar posição e ordem, anotar e tirar. Avisos (ObterListaCurtaHandler.Alertas):
         jogou nos últimos 7 dias (placar, titular ou entrou), joga nos próximos 7, último ano de contrato ou contrato
         vencido (Bzzoiro), e saiu do clube (ElencoAtual). Rotas: GET /api/lista-curta, PUT e DELETE
         /api/lista-curta/{atletaId}. Falta: aviso por WhatsApp ou e-mail (hoje só aparece ao abrir a tela).
      5. Relatório do atleta em PDF (para empresário e jornalista: faixa pro). **FEITA em 09/12/2026:** botão "📄 Relatório
         PDF" no painel do atleta abre uma folha A4 (Relatorio.tsx, portal no body, sempre no tema claro). "🖨️ Salvar em PDF"
         usa a impressão do navegador, e o título da página vira o nome do arquivo. Conteúdo: identidade e notas (liga e régua
         da Série A); mercado (valor, contrato, situação, ranking da nota); números da temporada e copas; resumo do analista
         (IA); até 5 pontos fortes (percentil ≥ 75) e 3 de atenção (≤ 25); radar e barras; onde joga, funções, esquemas,
         regularidade e estilo; trajetória; perfis parecidos; a anotação da lista curta (opcional); rodapé com a metodologia.
         Não gera arquivo no servidor (sem biblioteca de PDF): se precisar mandar pelo WhatsApp sem passar pelo navegador,
         fica para depois.
    - **Tecnologia:** gráficos no próprio front, com uma biblioteca (ECharts ou Recharts; D3 só para o que elas não fizerem),
      no visual da marca, modo claro e escuro. Um MCP não desenha gráfico dentro do Scout: ele ajuda no desenho (Figma, se
      houver) e não substitui a biblioteca.
    - **Dados que faltam para ficar no nível dos clubes:** métricas por 90 de passe progressivo, condução e ações defensivas
      (a PitchAPI /advanced/players cobre parte, item 9), físico (não temos: deixar de fora) e vídeo (não temos direito: link
      para o lance, nunca a imagem).
    - **Quando:** desenhar e prototipar no ritmo do canal; investir pesado na interface aberta só quando a lista de espera tiver
      algumas dezenas de pessoas.

27. **Histórico 2022 a 2024 pela cota grátis da API-Football** — combinado em 04/12/2026, depois de desligar o Pro
    - **Por quê:** o banco só tem 2025 e 2026 (~12,5 mil jogos). O plano grátis (100 consultas/dia) libera exatamente 2022 a
      2024, então a chave grátis ainda serve para história, não para o dia a dia.
    - **Para quê, em ordem:**
      1. **Régua de transferências:** como rendeu na Série A quem veio de cada liga (Colômbia, Equador, Argentina, Portugal...).
         Com cinco anos a amostra de quem mudou de liga cresce; serve para a nota de mercado (item 23/24, a "régua da Série A")
         e para análises como a do Cassierra e do Minda.
      2. **Comparações para os vídeos:** "pior ataque desde 2022", Galo de 2026 x 2023/2024, melhor turno em cinco anos, sem
         depender de levantamento de site.
      3. **Calibrar o palpite:** testar o modelo em mais temporadas (as porcentagens acertam?).
    - **Como:** fila diária no alpaflow-casa (`coleta-fila.sh`) que para na cota de 100. Primeiro a Série A dos três anos
      (jogos + estatística dos atletas), depois as ligas de fora usadas no mercado. Conferir se o `importar` aceita a chave
      grátis com SCOUT_SEM_PRO=1 sem criar jogo duplicado (o id do Pro é positivo; o que a PitchAPI/Bzzoiro cria é negativo,
      mas em 2022 a 2024 só o Pro tem os jogos). Conta grátis: o Leandro cria (ou reaproveita a do Pro, que cai para o grátis).
    - **Sem pressa:** entressafra (dezembro e janeiro).
    - **Adiantado em 06/12/2026 com o Pro ainda ativo (vence 09/12, 7.500 consultas/dia):** fila no alpaflow-casa com a Série A
      2022 a 2024 completa (com escalações), placares de Libertadores e Sul-Americana 2022 a 2024 e Argentina, Colômbia e Equador
      2023 e 2024 sem escalações. Seguro para o resto do Scout: a régua das ligas usa só as 2 últimas temporadas de copa e o
      elenco atual, a temporada mais recente. A cota grátis fica para o que faltar depois (outras ligas de fora).
      Antes, no mesmo dia: `trajetorias 250` rodado de novo (268 de 269 com números).
      **Resultado (06/12, 5.460 consultas no dia):** Série A 2022, 2023 e 2024 com as 380 partidas e escalações cada; a Série A
      2025 também faltava no banco e entrou (380 com escalação). Libertadores e Sul-Americana 2022 a 2024 (placares), Colômbia e
      Equador 2023 e 2024, Argentina 2024. Argentina 2023 veio sem atletas (a API não tem estatística de jogador nessa temporada).
      Galo na Série A, gols pró/contra: 2022 45/37 · 2023 52/32 · 2024 47/54 · 2025 43/44 · 2026 46/45.
      **Linhas de atleta no clube errado (09/12/2026):** o `/players?team=&season=` devolveu atletas com números de outro clube
      (Tiquinho com 17 gols no Botafogo e no Santos em 2023; Dudu, Natanael e Cuello no Galo em 2023). 168 linhas saíram do banco
      (Série A 2023: 43, 2024: 30, mais ligas de fora de 2025), com backup em /srv/dados/estatisticas-antes-fantasmas-0912.sql.gz e a
      lista na tabela `fantasmas_0912`. Regra: titular no clube, fora de todas as escalações guardadas (titulares e reservas) dele na
      temporada, com o clube escalado em todos os jogos. O importador passou a aplicar a mesma regra no fim de cada importação.
      **Gols pelos lances (09/12/2026):** mesmo sem as linhas erradas, o `/players` errava gols de alguns atletas (Paulinho 2023:
      18, os lances e a CBF dão 20; 2024: 4 → 8). Com os lances dos 1.520 jogos da Série A 2022 a 2025 (/fixtures/events, guardados em
      /srv/dados/eventos-serie-a), 45 linhas tiveram os gols trocados pela soma dos lances (valores antigos na tabela
      `gols_corrigidos_0912`). Agora gols dos jogos = gols dos atletas + gols contra em cada temporada (2025: falta 2 gols de um atleta
      sem linha no banco). Assistências ficaram como o provedor deu (o lance é menos confiável para o passe).

## Mapa de calor e finalizações no campo (levantamento de 03/11/2026)

FEITO em 03/11/2026 com a PitchAPI (Série A 2023-2026 confirmada): 4º cartão do "Para vídeo" e contagens de finalização no roteiro.

A API-Football (a nossa) não tem coordenadas de lance. Opções vistas:
- **PitchAPI** (pitchapi.dev): grátis, chave por cadastro, só pós-jogo. Finalizações com x/y em metros, xG e xGOT, e mapa de calor
  em grade 16x12 por time e atleta. Cita a Série B do Brasil (desde 2024); a Série A não aparece nomeada (conferir em /v1/leagues).
  Sem termos de uso publicados nem SLA: serviço pequeno, pode sumir. **Primeiro teste.**
- **TheStatsAPI**: a partir de US$ 50/mês (7 dias grátis), todas as ligas no mesmo plano. Anuncia mapa de calor e shot map, mas o
  exemplo do Brasileirão vem com "xg_available": false. Só pagar depois de ver no teste grátis que a Série A tem os dois.
- **Sportmonks**: €29 a €249/mês por nº de ligas; xG da Série A do Brasil (liga 648) como add-on. Não vende mapa de calor.
- **Hudl StatsBomb**: o dado de verdade (eventos com posição e 360), preço sob consulta, para clubes (Galo e Cruzeiro são clientes).
- **SofaScore / FotMob**: têm mapa de calor, mas sem API oficial; raspar viola os termos. Fora, ainda mais num canal público.

- **Prancheta: setas e os dois times** — FEITO em 09/11/2026: modo seta (movimento amarelo, passe branco tracejado; clique apaga),
  "Mostrar o adversário" quando aberta de um jogo (escalação provável dele espelhada, cores dele ou cinza se parecerem), selo com
  os dois esquemas; tudo também no modo grande e na imagem baixada.

## Para a ferramenta

6. **"Mais de dois gols" ambíguo** — FEITO em 09/11/2026 (golsNoJogoMinimo no procurar_partidas; na dúvida, as duas leituras): quando a pergunta puder ser soma ou diferença, responder as duas leituras em uma linha
   (hoje vale a diferença, regra de 03/11).
7. **Data relativa nas respostas** — FEITO em 09/11/2026 (campos Quando e JogosDepois): além de 12/08/2026, dizer "há 12 semanas, 21 jogos", que é o que a gente fala no vídeo.
8. **Banco local desatualizado** — FEITO em 09/11/2026 (`deploy/banco-local.sh usuario@servidor`): script para trazer os placares mais recentes de produção (ou rodar a coleta) antes de testar.

## Custos

9. **Sair do Pro da API-Football (US$ 19/mês)** — revisto em 08/11/2026.
    - **Checagem da 1ª madrugada só com a chave grátis (10/12/2026):**
      - A soma da temporada pelos jogos (TemporadaPelosJogos) substituía o número do Pro desde 05/12 e ficava abaixo da real onde
        a coleta jogo a jogo tem buraco: Rússia 65% dos minutos, Argentina 92%, MLS 95%, Série A 98%. **Corrigido:** a base é a
        última leitura do Pro (tabela `estatisticas_pro`, criada à mão no servidor a partir do backup de 05/12, antes da 1ª soma) e
        só os jogos depois dela são somados (Juntar). Recalculado em 12 ligas: Série A e B batem 100% com o Pro.
      - Rússia: apelidos para Dynamo Moscow, Dynamo Makhachkala e Lokomotiv Moscow (ApelidosPitch). Emirados: a coleta de atletas
        acha o jogo pelo id da PitchAPI já ligado. Arábia (307): atletas jogo a jogo pela Bzzoiro (LigasSoBzzoiro; 96 jogos, 28 sem par).
      - A API-Football grátis só é consultada em 2022 a 2024 (PlanoGratis).
      - **Sem fonte:** Ucrânia (333) não está na PitchAPI nem na Bzzoiro; fica com a última leitura do Pro (09/12) parada.
      - Ligas grandes da Europa e Bélgica (39, 135, 140, 61, 78, 88, 203, 144) **incluídas em 10/12** no SCOUT_ATUALIZAR, na PitchAPI
        e na agenda da Bzzoiro (estavam sem placar desde 06/12). Recuperados ~90 placares e os atletas dos 60 jogos mais recentes de
        cada liga; a temporada é a foto do Pro (24/11) + jogos depois. O histórico jogo a jogo de agosto a novembro entra aos poucos
        na atualização diária (150 PitchAPI + 40 Bzzoiro por liga e dia).
    - **Sobras fechadas em 11/12/2026:**
      - **Ids duplicados do Pro:** a escalação e os lances do Pro às vezes usam um id e a estatística outro (Carlos Eduardo do
        Mirassol 520668 x 9935; Neto Moura 504957 x 9613; o atleta "sem linha" com 2 gols em 2025 era isso). 71 ids juntados
        (812 escalações; só mesmo sobrenome, inicial compatível e candidato único; nunca escalados juntos). Cópia: tabelas
        `juncao_520668_1112` e `juncao_ids_1112` no servidor. Ficaram de fora os ambíguos (J. Mina com 4 candidatos etc.).
      - **Jogos abaixo dos minutos:** ~300 linhas por temporada (2025 e 2026) com minutos que não cabem nos jogos (Neto Moura
        2 jogos e 1.656 min). Piso pelos dados que temos: jogos ≥ titular pelas escalações e ≥ jogos coletados um a um (quando os
        minutos batem); 195 linhas da `estatisticas` e 191 da `estatisticas_pro` (só jogos até a foto). Cópia: `pisos_jogos_1112`.
        Seguem com defeito ~480 linhas sem dado por jogo (Colômbia e Arábia 2025, sobretudo): o por 90 não muda (minutos certos).
      - **Goleiros:** o religar de 02/12 já resolvia quase tudo; sobravam 16 linhas, 11 do Petrović do Bournemouth ("Đ. Petrović" x
        "Djordje Petrović": o Đ não perde o acento). LigarNomes translitera đ, ø, ł, æ, œ, ß, ı, þ, ð, e o religar ganhou o 3º caminho:
        o nome, pela regra da coleta, contra o elenco do clube na temporada.
      - **Pênalti:** os lances da PitchAPI marcam `is_penalty`; o gol de pênalti vai no Bruto (cards.penalty_goals) e a soma da
        temporada separa. A Bzzoiro não separa (fica só o gol). Jogos antigos: `cartoes-pitch <liga> <temporada> [max]`.
        Rodado nos 60 jogos mais recentes de cada liga: Premier +7 pênaltis depois da foto do Pro, La Liga +8.
      - **Arábia:** 29 jogos sem par porque a comparação de clubes era a de nome de atleta ("Al-Hilal Saudi FC" x "Al-Hilal").
        MesmoClubeNoJogo (palavras sem as genéricas, uma contida na outra) no pareamento: 27 recuperados (814/849 atletas);
        sobram 2 (um sem atletas na Bzzoiro ainda).
      - **Dois jogadores da fonte no mesmo atleta:** 124 jogos com duas linhas no mesmo atleta (os dois Danilos do mesmo clube;
        "Junior Alexis Hernández Angulo" e "Anderson Angulo" em "A. Angulo"). Fica o jogador da fonte com mais jogos; o outro foi
        desligado em todos os jogos (206 linhas, cópia em `desligados_1112`). O religar pelo nome não liga atleta que já é de outro
        jogador da mesma fonte.
   - **Descoberta:** o plano grátis só libera as temporadas 2022 a 2024 (temporada atual devolve "Free plans do not have access
     to this season"). Cortar para 100 requisições/dia NÃO resolve: no grátis o Scout não recebe nada de 2026.
   - **Decisão do Leandro (08/11):** renovar o Pro por mais 1 mês para fechar a temporada 2026 com o Scout completo e, nesse mês,
     construir a coleta pela PitchAPI (grátis) para 2027 não depender do Pro.
   - Plano da migração:
     1. Tabela nova de estatística por partida e atleta, vinda da PitchAPI (/v1/matches/{id}/players e /advanced/players),
        ligando o atleta da PitchAPI ao nosso por nome + time (como ligarJogador no ParaVideo.ts). Serve também ao item 10 v2.
        **FEITO em 08/11/2026:** tabela desempenhos_avancados (ColetaPitch + LigarNomes), roda na AtualizacaoDiaria depois da
        API-Football (até 150 jogos/dia) e pelo comando `pitch <liga> <temporada> [max]` do Scout.Coleta. Teste local: 10 jogos,
        250 de 254 atletas ligados ao cadastro (os 4 restantes ficam sem ligação de propósito, na dúvida não liga).
     2. Placar, escalação, lances e estatísticas do time por jogo pela PitchAPI, no lugar das 3-4 consultas por jogo.
        **Placar e estatística do time FEITOS em 29/11/2026** (ColetaPitch.ColetarPartidas; roda na AtualizacaoDiaria antes da
        coleta dos atletas e pelo comando `partidas-pitch <liga> <temporada> [max] [criar]`): preenche o placar do jogo que ficou
        sem resultado e grava a estatística do time (/v1/matches/{id}/stats: posse, finalizações, no alvo, na área, escanteios,
        faltas, impedimentos, cartões, defesas, passes, xG). Só cria jogo que falta na base com `criar` ou SCOUT_SEM_PRO=1
        (id negativo, para não bater com a API-Football); com o Pro ativo, só mostra os que faltariam.
        - **Comparação (`comparar-pitch <liga> <temporada> [n]`, 29/11):** Série A, 15 jogos: placar igual em 15; no alvo,
          escanteios e faltas iguais em 30 de 30; finalizações em 27 de 30 (diferença de 1); posse em 26 de 30; xG com
          diferença média de 0,02. Teste local: 31 jogos de 07 a 29/11 ganharam placar e estatística pela PitchAPI.
        - **Limites:** a PitchAPI só lista jogo encerrado; escalação e lances ainda não (a /lineups tem titulares com
          pitch_x/pitch_y e a /events tem gols, mas a escalação precisa virar a grade da API-Football para a FuncaoTatica).
        - **Agenda pela Bzzoiro FEITA em 29/11/2026** (ColetaBzzoiro.ColetarAgenda; na AtualizacaoDiaria, 7 dias para trás e 45 à
          frente, e pelo comando `agenda-bzzoiro <liga> <temporada> [dias] [criar]`): jogos marcados com rodada ("Regular
          Season - N", como o Pro) ou fase da copa, placar de jogo encerrado sem resultado (inclusive copas) e, sem o Pro, jogo
          novo e remarcação. Ligas: Série A e B, Copa do Brasil, Libertadores, Sul-Americana, Argentina, Colômbia, Equador,
          Portugal, México (Apertura e Clausura), MLS e Arábia. Sem par na Bzzoiro: Série C, Rússia, Ucrânia, Emirados e Catar.
          Teste local: Série A com todos os clubes ligados (apelido "Athletico" = Atletico Paranaense); a final da Copa do
          Brasil criada pela Bzzoiro ganhou palpite (Grêmio 24%) e imagem do link.
        - **Se o Pro voltar** (FEITO em 29/11): o Importador junta o jogo criado sem o Pro (id negativo) ao do Pro, levando
          palpite, roteiro, estatística, desempenhos e estilo. Teste local: final da Copa do Brasil -1 → 1649553.
        - **Escalação e lances FEITOS em 30/11/2026** (DetalhesPelaPitch: /lineups, /events e /players): a tela do jogo, o pós-jogo
          e o "Comentar o jogo" leem do Pro e, se ele não tiver o jogo, da PitchAPI. A posição no campo (pitch_x/pitch_y) vira a
          grade da API-Football pelo esquema (4-2-3-1 = 4, 2, 3, 1; coluna 1 = esquerda), então a FuncaoTatica segue igual. Sem o
          Pro, a coleta também grava a escalação na tabela (só atleta ligado). Comando `detalhes-pitch <partida>`. Galo x Vasco:
          22 titulares, 21 ligados (Léo, goleiro do Vasco, não), funções certas (Natanael lateral direito, Lodi esquerdo).
          Limites: a PitchAPI não diz quem deu a assistência (só deduzida quando o time fez 1 gol e 1 atleta tem assistência);
          técnico só com o nome (sem id, não entra na carreira do treinador).
        - **Publicado no alpaflow-casa em 01/12/2026:** cartoes-pitch (311 jogos) e buracos-bzzoiro rodados. Achado: 21 jogos vinham marcados como importados da PitchAPI sem nenhum atleta (o do Galo em 14/11 entre eles); agora os buracos pegam esses também (+18 jogos). Produção x Pro (Série A 2026, 734 atletas): jogos 11.250 x 11.403, gols 927 x 939, assist. 637 x 643, amarelos 1.636 x 1.665, pênaltis iguais; defesas 2.139 x 2.366 e gols sofridos 843 x 897 (goleiros sem ligação). Faltam 3 jogos sem par na Bzzoiro (dois são 132 x 134).
        - **Religar e atleta novo FEITOS em 02/12/2026 (ReligarDesempenhos; comandos `religar` e `atletas-novos <temporada> [criar]`):**
          - **Religar** (roda todo dia, com ou sem o Pro): linha sem atleta ganha o atleta do mesmo jogador da fonte em outro jogo e o
            goleiro ganha o da escalação do jogo (a PitchAPI manda "Léo", "Marcelo", "Neto"). Produção: 347 pelo id e 331 goleiros.
            Série A x Pro: defesas 2.379 x 2.421 (antes 2.139), jogos 11.356 x 11.437, gols 930 x 939; gols sofridos 965 x 929 (4% acima).
          - **Atleta novo** (só com SCOUT_SEM_PRO=1 ou `criar`): no cadastro inteiro só liga com o nome igual (nome e sobrenome);
            sem ninguém parecido, cria com id negativo; nome de uma palavra que aparece no cadastro ("Léo") fica na dúvida.
            Simulação 2026: 96 criados (MLS, Turquia, base: Gui Lobo, Gui Negão, Vinicinho), 9 ligados, 389 na dúvida. Não rodado
            com `criar` enquanto o Pro está ativo (ele traz os mesmos atletas com o id dele). Se o Pro voltar, atleta de id negativo
            não é juntado ao do Pro (diferente dos jogos): ficaria duplicado.
        - **Teste sem o Pro FEITO em 02/12/2026 (banco local com a produção do dia):** apagados os 30 jogos da Série A desde 20/11
          (rodadas 36 e 37 encerradas e a 38 marcada para 02/12) e refeitos só com Bzzoiro e PitchAPI, na ordem da atualização
          diária com SCOUT_SEM_PRO=1 e sem a chave do Pro. Contra o que o Pro tinha trazido:
          - jogos: os 30 recriados (id negativo; a agenda da Bzzoiro criou 20, a PitchAPI os 10 mais antigos), com data, hora,
            status e placar iguais em 30 de 30; rodada vazia nos 10 que a PitchAPI criou (ela não informa; no dia a dia a agenda
            da Bzzoiro, que tem a rodada, cria o jogo antes);
          - estatística do time: amarelos 94 x 94, finalizações 566 x 566, escanteios 218 x 217, faltas 565 x 566, defesas
            150 x 149, impedimentos e vermelhos iguais; posse igual em 22 de 40 lados (diferença de 1 ponto) e passes ~0,3% abaixo;
          - escalação: 419 de 436 titulares iguais (96%), mesma função em 392, esquema igual em 35 de 40 lados (o resto é leitura
            diferente: 3-4-1-2 x 3-5-2);
          - desempenho dos atletas: 627 x 627 linhas; temporada somada igual à de antes do teste (gols 939 x 930, jogos 11.437 x
            11.355, defesas 2.421 x 2.374);
          - **técnico: faltava** (o jogo criado sem o Pro ficava sem técnico, e o painel do treinador parava no 20/11). **Corrigido**
            (ColetaPitch.GravarTecnicos/EscolherTreinador): o nome do técnico vem na escalação da PitchAPI; liga entre os técnicos
            do clube (mesmas palavras em qualquer ordem: "Ceni Rogerio" = "Rogério Ceni"; empate fica com o mais recente, porque
            o Pro tem o mesmo técnico com dois ids: Cuca 2417 e 28282), senão no cadastro inteiro com as mesmas palavras e um
            só dono, senão cria com id negativo. No teste: 36 de 38 lados com a pessoa certa (21 com o mesmo id do Pro, 15 no
            id duplicado); os 2 do Vitória viraram técnico novo ("Lacerda" e "João António", o Pro diz Rafael Lacerda).
        - **Para desligar o Pro:** SCOUT_SEM_PRO=1 no .env e no compose do alpaflow-casa e tirar o APIFOOTBALL_KEY (ou deixar: o
          Importador falha por liga e segue). Ainda depende do Pro só o
          placar ao vivo.
     3. Somar a temporada a partir dos jogos (hoje vem pronta do /players da API-Football).
        **FEITO em 01/12/2026 (TemporadaPelosJogos; comando `temporada-jogos <liga> <temporada> [gravar]`):** soma o desempenho
        jogo a jogo (PitchAPI nas ligas, Bzzoiro nas copas e nos jogos que a PitchAPI não tem) e as escalações (titular). Sem
        `gravar`, compara com o Pro só nos jogos até a última leitura dele; com SCOUT_SEM_PRO=1 a AtualizacaoDiaria grava sozinha.
        - **Cartões:** o /players da PitchAPI não tem; a coleta agora busca também /events (1 consulta a mais por jogo) e guarda
          os cartões no Bruto. Jogos coletados antes: `cartoes-pitch <liga> <temporada>`.
        - **Buraco da PitchAPI:** a Série A 2026 não tem 38 jogos (16/07 a 09/08). `buracos-bzzoiro <liga> <temporada>` cobre pela
          Bzzoiro (roda sozinho sem o Pro). A Bzzoiro escreve "Atlético Mineiro", "Bragantino": quando só um time casa pelo nome,
          o outro é o adversário (TimesDoJogo).
        - **Ajustes para bater com o Pro:** finalização travada pelo adversário sai da conta (blocked_shots); gol sofrido só do
          goleiro (a Bzzoiro dá a todos em campo); pênaltis perdidos, defendidos, sofridos e cometidos pelo Bruto.
        - **Comparação (local, Série A 2026, jogos até 08/11):** Galo com jogos, titular, gols, assistências, cartões e pênaltis
          iguais em todos os atletas; minutos de 1 a 3% abaixo (acréscimos) e passes/duelos com diferença de 1 a 5. Na liga
          inteira: gols 827 x 862, assistências 571 x 592, finalizações 6.837 x 6.899, cartões 1.428 x 1.494, pênaltis iguais;
          jogos 9.904 x 10.429 (5% abaixo: atleta de outros clubes sem ligação de nome; goleiros puxam defesas e gols sofridos
          ~13% abaixo). Falta: conferir os goleiros sem ligação e o pênalti convertido (a fonte não separa do gol).
     4. O que a PitchAPI não tem (conferido em 08/11): copas (Copa do Brasil, Libertadores, Sul-Americana; no Brasil só tem
        Série A, Série B e Paulistão), data de nascimento (regra dos 18) e elenco do time (/teams/{id}/squad dá 404).
        Testar a Bzzoiro (item 11) e o ESPN para isso.
   - Antes de vencer o mês renovado: decidir se 2027 começa só com a PitchAPI ou se renova de novo.
   - **Decisão do Leandro (04/12/2026): NÃO renovar o Pro.** Comparação de 04/12 (`comparar-pitch 71 2026 20`, jogos de 21 a 29/11):
     placar igual em 20 de 20; no alvo, escanteios e faltas iguais em 39 de 40 lados; finalizações em 36 de 40; posse em 22 de 40
     (0,5 ponto); xG com diferença média de 0,1 (maior que os 0,02 de 29/11; Galo x Corinthians 1,33 x 1,08).
     Feito no alpaflow-casa em 04/12: `trajetorias 250` rodado com o Pro (temporada guardada), SCOUT_SEM_PRO no compose
     (deploy/docker-compose.yml) e SCOUT_SEM_PRO=1 no .env, container recriado (cópias em *.antes-sem-pro). O APIFOOTBALL_KEY
     segue no .env até o vencimento (~09/12); depois o Importador falha por liga e segue. Cancelar a assinatura: o Leandro.

## Cartões de atleta

10. **Cartão do atleta para vídeo (por 90 min, percentil e ranking)** — ideia de 06/11/2026, a partir de um "playercard" de outro perfil.
    - **Bloco avançado FEITO em 26/11/2026:** "Avançado (PitchAPI)" no cartão, com 4 métricas por 90 min por setor (ataque: xG, xA,
      toques na área, conduções progressivas; meio: passes progressivos, xA, chances criadas, recuperações; defesa: passes
      progressivos, recuperações, aéreos ganhos, cortes), percentil e "Nº de N" contra o mesmo setor da liga com 450+ min na fonte
      (soma jogo a jogo da tabela desempenhos_avancados). Com o bloco, a "Disciplina" sai do cartão. Comando `cartao <atleta>` na coleta.
    - **v1 feita em 08/11/2026** (só API-Football): GET /api/atletas/{id}/cartao e botão "Cartão para vídeo" no painel do
      atleta; ranking contra o mesmo setor na liga. Comparação com todos os de linha FEITA em 26/11 (botão "🎬 Contra todos de
      linha"; percentil recalculado na hora, sem a posição na nota) e as métricas da PitchAPI no bloco avançado.
    - No "Para vídeo" do painel do atleta, no visual do canal (Galo na Lupa), 1080x1920.
    - Blocos com o que a API-Football tem: Passe (passes certos, precisão, passes decisivos, assistências), Defesa (desarmes,
      interceptações, bloqueios), Duelos (ganhos e %, faltas sofridas), Ataque (finalizações, no alvo, gols, dribles certos e %),
      Disciplina (faltas, cartões). Cada número por 90 min, com percentil (cor) e "3º de 413" contra atletas com 450+ min
      (MotorDeAnalise.MinutosMinimos), comparando com o mesmo setor e com todos os de linha.
    - PitchAPI tem quase tudo do cartão, POR JOGO (conferido em 06/11 com Botafogo x Galo, m_2KAgmB):
      /v1/matches/{id}/players (passes certos, passes_into_final_third, long_balls_accurate, touches, recoveries, duelos,
      xG, xA) e /v1/matches/{id}/advanced/players (progressive_passes, passes_into_box, switches, through_balls, crosses,
      progressive_carries, carries_into_final_third, take_ons, sca/gca, xag, xg_chain, xt, vaep, tackles, interceptions).
      Não há total da temporada: somar jogo a jogo numa tabela nova (estatística avançada por partida e atleta), ligando o
      atleta da PitchAPI ao nosso pelo nome + time (como ligarJogador no ParaVideo.ts).
    - Carga inicial ~700 consultas (34 rodadas x 10 jogos x 2), depois ~20 por rodada; sem cota publicada, só freio de
      excesso (429 com Retry-After): ir devagar.
    - Primeira versão pode sair só com a API-Football (o que já está no banco); a avançada entra depois.

## Fontes de dados para testar

11. **Bzzoiro Sports Data (sports.bzzoiro.com)** — TESTADA em 08/11/2026 com a chave (BZZOIRO_KEY no .env local; header
    `Authorization: Token <chave>`). Cobre o que falta na PitchAPI:
    - Ligas e copas de 2026: Série A (9), Série B (34), **Copa do Brasil (35), Libertadores (32), Sul-Americana (33)**.
    - **Elenco por time** (/api/players/?team=155 = Galo, 46 atletas) com **data de nascimento** (Gutte 2008-04-05, igual à
      ficha do Sub-17), posição, altura, peso, pé, contrato, valor de mercado e transferências.
    - Jogo (/api/events/{id}/): placar, xG real, treinadores, escalações com nota, desfalques, árbitro, público, confronto.
      Galo x Grêmio da Copa do Brasil (602319) veio completo.
    - **Estatística por atleta e jogo** (/api/player-stats/?event={id}): minutos, nota, gols, xA, finalizações, passes, passes
      decisivos, cruzamentos, bolas longas, toques, dribles, duelos, aéreos, desarmes, cortes, interceptações, recuperações,
      faltas, cartões, defesas, pênaltis.
    - Cuidados: há duplicata no cadastro (Gutte aparece duas vezes, com 04 e 05/04/2008); ids próprios (ligar por nome + time,
      como na PitchAPI); serviço novo e sem garantia, igual à PitchAPI.
    - **Conclusão:** PitchAPI (ligas: mapas e métricas avançadas) + Bzzoiro (copas, elencos, nascimento, estatística por jogo)
      cobrem o Scout sem o Pro da API-Football. Próximo passo: ColetaBzzoiro (elencos e nascimento primeiro, depois os jogos de
      copa) e, em dezembro, um teste de uma semana com o Scout lendo só das duas antes de decidir não renovar.
    - **Nascimentos FEITO em 08/11/2026** (ColetaBzzoiro.PreencherNascimentos; roda na AtualizacaoDiaria e pelo comando
      `nascimentos-bzzoiro <temporada>`): só preenche quem está sem data, ignora 1º de janeiro (data de quem só sabe o ano) e
      duplicatas com datas diferentes. Teste local: 141 de 516 atletas sem data (41 de 110 clubes ligados; os demais são de
      competições que a Bzzoiro não tem).
    - **Jogos de copa FEITO em 08/11/2026** (ColetaBzzoiro.ColetarCopas; até 40 jogos/dia e comando `copas-bzzoiro <temporada>
      [max]`): desempenho por atleta nos jogos de Copa do Brasil, Libertadores e Sul-Americana com time da Série A, na mesma
      tabela da PitchAPI (desempenhos_avancados, coluna fonte). Teste local: 15 jogos, 390 de 398 atletas ligados.
    - **Argentina (conferido em 17/11/2026):** a PitchAPI tem a Liga Profesional 2024-2026 (l_45VZuL, grátis: 497 jogos em 2026,
      33 do Boca, com /advanced/players: xT, VAEP, passe progressivo, SCA) e a Bzzoiro também (liga 85). Serve para analisar o
      adversário argentino (Boca na final) e, se quiser, cadastrar a liga no Scout.
    - (FEITO em 29-30/11, ver item 9) Falta para 2027 sem o Pro: criar a partida a partir da Bzzoiro/PitchAPI quando a API-Football não tiver o jogo (hoje a
      coleta só complementa jogos que já estão na base) e montar escalação, placar e estatística do time a partir delas.
    - **Cobertura da PitchAPI conferida em 23/11/2026 (grátis, 2026/27):**
      - América do Sul: Brasil A/B, Argentina, Colômbia, Equador, Chile, Paraguai;
      - Portugal, Liga MX, MLS;
      - Arábia Saudita, Rússia, Emirados, Catar;
      - Inglaterra (até a League Two), Espanha, Itália, Alemanha, França, Holanda, Bélgica.
      - **Não tem:** Ucrânia e Turquia.
      Então o mapa de mercado (itens 23 e 24) sobrevive sem o Pro.
    - **Plano para o fim do Pro (~09/12):**
      1. O que foi importado fica (estoque de 2026).
      2. Em dezembro (entressafra), montar a estatística da temporada do atleta somando os jogos da PitchAPI
         (desempenhos_avancados, com xG, xA e xT a mais), criar jogo e atleta quando a API-Football não tiver, e ligar
         pelo nome (92% hoje).
      3. Testar uma semana só com PitchAPI e Bzzoiro. **Feito em 02/12/2026** com as rodadas 36 a 38 no banco local (ver item 9).
      4. Se faltar, assinar o Pro só nos meses de janela (dez e jun, US$ 19).

## Imagem e direitos (escudos, fotos, cores)

12. **Modo gravação com escudos e cores dos clubes, sem fotos** — conversa de 06/11/2026.
    - **Feito em 08/11/2026:** escudos aparecem no modo gravação (fotos seguem escondidas); cores por clube em web/src/Cores.ts
      nos cartões do jogo (placar, barras, destaques, anel das notas, mapas) e nas bolinhas da prancheta. Times de cores
      parecidas: o segundo fica cinza.
    - Hoje o "Modo gravação" esconde escudos e fotos. Mudar para: escudos aparecem (pequenos, em placar e tabela: uso
      informativo, sem parecer oficial), fotos de atletas continuam escondidas.
    - Cartões do "Para vídeo" e da prancheta com as cores de cada clube (ex.: Grêmio azul e preto) no lugar do verde único.
      Cor sozinha não é protegida.
    - Fotos nos vídeos: só de divulgação do clube para a imprensa, sempre com crédito ("Foto: Atlético/divulgação"), ou com
      licença livre (Wikimedia Commons). Evitar foto de agência (Getty, AGIF, Reuters): é de onde vêm as denúncias de direito
      autoral (3 derrubam o canal). Menor de 18: só foto de divulgação, nunca de rede social pessoal.
    - Nunca imagem de transmissão (direito de arena): o maior risco de bloqueio.
    - Quando o canal monetizar ou o Scout for vendido a clubes: consultar advogado de direito desportivo.
