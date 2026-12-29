// Tipos e chamadas da API do Scout (o Vite repassa /api para a API .NET).

export type Destaque = { nome: string; percentil: number; observacao?: string | null }

export type ResumoAtleta = {
  id: number
  nome: string
  idade: number
  nacionalidade?: string | null
  alturaCm?: number | null
  foto?: string | null
  clube: string
  competicao: string
  temporada: number
  setor: string
  funcao?: string | null
  lado?: string | null
  esquemaMaisComum?: string | null
  jogos: number
  titular: number
  minutos: number
  gols: number
  assistencias: number
  participacaoMinutos: number
  nota?: number | null
  notaEncaixe?: number | null
  /** Atleta de liga de fora: a nota convertida para a escala da Série A pela força da liga */
  notaSerieA?: number | null
  notaSerieAEstimada?: boolean
  /** Saiu do clube ou não joga há mais de 60 dias ("saiu: joga pelo Fluminense desde 09/2026") */
  situacao?: string | null
  /** Valor de mercado em euros e fim de contrato (Bzzoiro, estimativa pública) */
  valorMercado?: number | null
  contratoAte?: string | null
  /** Liga de fora sem régua da Série A: a nota é só a da própria liga */
  semReguaSerieA?: boolean
  destaques: Destaque[]
  experienciaNoEsquema?: string | null
}

export type NotaNoJogo = { partidaId: number; data: string; adversario: string; emCasa: boolean; placar: string; minutos: number; nota: number | null; gols: number; assistencias: number }
export type NotasDoAtleta = { atletaId: number; competicao: string; temporada: number; media: number | null; jogos: NotaNoJogo[] }

export type JogoNaLinhaDoTempo = {
  data: string
  rodada?: string | null
  adversario: string
  emCasa: boolean
  placar?: string | null
  titular: boolean
  funcao?: string | null
}

export type DetalheAtleta = {
  resumo: ResumoAtleta
  escudoClube?: string | null
  funcoes: Record<string, number>
  esquemas: Record<string, number>
  atributos: Destaque[]
  indicadores: { nome: string; percentil: number }[]
  cartoes: { amarelos: number; vermelhos: number; porNoventaMinutos?: number | null }
  presenca: { jogosDoClube: number; comoTitular: number; sequenciaAtual: number; maiorSequencia: number }
  linhaDoTempo: JogoNaLinhaDoTempo[]
  posicoes: { x: number; y: number; jogos: number; funcao: string }[]
  estilo?: { indice: number; rotulo: string; ofensivo: number; defensivo: number; explicacao: string } | null
  copas?: { competicaoId: number; competicao: string; temporada: number; jogos: number; minutos: number; gols: number; assistencias: number; nota?: number | null; destaques: Destaque[] }[]
  trajetoria?: {
    clubes: { clube: string; escudo?: string | null; temporadas: number[]; numeros?: NumerosNaTemporada[] | null; selecao?: boolean }[]
    transferencias: { data?: string | null; de?: string | null; para?: string | null; tipo?: string | null }[]
  } | null
}

export type ComentarioDoJogo = { partida: ResumoPartida; time: string; pontos: { tema: string; frase: string }[] }

/** O que o atleta fez por um clube numa temporada (liga + copas). */
export type NumerosNaTemporada = { temporada: number; jogos: number; minutos: number; gols: number; assistencias: number }

/** `percentilSerieA`: o percentil levado para a régua da Série A pela força da liga (só atleta de liga de fora). */
export type ItemDoCartao = { chave: string; nome: string; valor: number | null; porcentagem: boolean; percentil: number | null; posicao: number | null; total: number; percentilSerieA?: number | null }
export type CartaoDoAtleta = {
  resumo: ResumoAtleta; competicao: string; comparacao: string; comparados: number; nota: number | null; posicaoNaNota: number | null
  blocos: { nome: string; itens: ItemDoCartao[] }[]
  outrasCompeticoes?: string[] | null
  /** Liga de fora: a força dela na régua da Série A (deslocamento em desvios; negativo = mais fraca) */
  regua?: { liga: string; deslocamento: number; estimativa: boolean } | null
}

/** Uma linha do "lado a lado": número de cada um (por 90 min ou %), percentil no setor da liga dele e quem vence ("a", "b" ou null). */
export type LinhaLadoALado = { chave: string; nome: string; porcentagem: boolean; valorA: number | null; percentilA: number | null; valorB: number | null; percentilB: number | null; vence: 'a' | 'b' | null }
/** Candidato (a) x outro atleta (b); notas na régua da Série A ("≈" quando estimada). */
export type LadoALado = { a: ResumoAtleta; b: ResumoAtleta; notaA: number | null; notaB: number | null; estimadaA: boolean; estimadaB: boolean; linhas: LinhaLadoALado[]; explicacao: string }

/** Comparação de 2 a 4 atletas (item 26, tela 2). `vencedor`: índice em `atletas` de quem vai melhor na linha (null = empate ou falta número). */
export type AtletaNaComparacao = { atleta: ResumoAtleta; nota: number | null; estimada: boolean; vence: number; semelhancaComOPrimeiro: number | null; outroSetor?: string | null }
export type LinhaComparacao = { chave: string; nome: string; grupo: string; porcentagem: boolean; inverso: boolean; valores: (number | null)[]; percentis: (number | null)[]; vencedor: number | null }
export type Comparacao = { atletas: AtletaNaComparacao[]; linhas: LinhaComparacao[]; linhasDecididas: number; explicacao: string }

export type AlertaDoAlvo = { tipo: 'jogou' | 'vai-jogar' | 'contrato' | 'saiu'; texto: string }
export type JogoDoAlvo = { partidaId: number; data: string; mandante: string; visitante: string; golsMandante?: number | null; golsVisitante?: number | null; titular?: boolean | null }
export type AlvoNaLista = {
  atletaId: number; nome: string; foto?: string | null; posicao: string; ordem: number; anotacao?: string | null; atualizadoEm: string
  atleta?: ResumoAtleta | null; notaSerieA?: number | null; valorMercado?: number | null; contratoAte?: string | null
  ultimoJogo?: JogoDoAlvo | null; proximoJogo?: JogoDoAlvo | null; alertas: AlertaDoAlvo[]
}
export type ListaCurta = { posicoes: string[]; alvos: AlvoNaLista[] }
export type Parecidos = { referencia: ResumoAtleta; parecidos: { atleta: ResumoAtleta; semelhanca: number }[] }

export type ResumoTime = {
  id: number
  nome: string
  escudo?: string | null
  competicaoId: number
  competicao: string
  temporada: number
  posicao?: number | null
  jogos: number
  vitorias: number
  empates: number
  derrotas: number
  golsPro: number
  golsContra: number
  pontos: number
  aproveitamento?: number | null
  esquemaMaisUsado?: string | null
  estilo?: string | null
  dimensoes: Destaque[]
  carencias: string[]
  copa?: boolean
}

export type TitularNaFuncao = { id: number; nome: string; jogos: number; nota?: number | null }

export type NecessidadeNaFuncao = {
  funcao: string
  setor: string
  jogos: number
  porJogo: number
  notaTitulares?: number | null
  percentil?: number | null
  carencia: boolean
  titulares: TitularNaFuncao[]
}

export type DetalheTime = {
  resumo: ResumoTime
  esquemas: { esquema: string; jogos: number; emCasa: number; fora: number; aproveitamento?: number | null }[]
  dimensoes: Destaque[]
  indicadores: { nome: string; percentil: number }[]
  estilo?: { rotulo: string; percentilPosse?: number | null; explicacao: string } | null
  elenco: { idadeMedia?: number | null; percentualMinutosAte23?: number | null; atletasUsados: number; rodizio?: string | null; explicacao: string }
  funcoes: NecessidadeNaFuncao[]
  principais: ResumoAtleta[]
  treinadores: ResumoTreinador[]
  observacoes: string[]
}

export type EncaixeEmTime = {
  time: ResumoTime
  funcao: string
  notaTitulares?: number | null
  notaAtleta: number
  ganho: number
  experienciaNoEsquema?: string | null
  titularesAtuais: TitularNaFuncao[]
}

export type LadoTimeXTime = { time: ResumoTime; xgPorJogo: number | null; xgSofridoPorJogo: number | null; jogosComXg: number; melhor: ResumoAtleta | null }
export type TimeXTime = { a: LadoTimeXTime; b: LadoTimeXTime; confrontos: ResumoPartida[]; estiloA: EstiloNaLiga | null; estiloB: EstiloNaLiga | null }

export type TimesParaAtleta = { atleta: ResumoAtleta; times: EncaixeEmTime[]; observacoes: string[] }

export type Mensagem = { papel: 'user' | 'assistant'; texto: string; contexto?: string; atletas?: ResumoAtleta[]; times?: ResumoTime[]; treinadores?: ResumoTreinador[]; partidas?: ResumoPartida[] }

/** Avisa a tela quando o login expira, para voltar à tela de entrada. */
export const EVENTO_SESSAO_EXPIRADA = 'scout:sessao-expirada'

export class ErroDeAcesso extends Error {}

const SEM_CONEXAO = 'o Scout ficou sem conexão. Tente de novo em um minuto.'

/** Mensagem de erro para a tela. Quando o túnel cai, o Cloudflare devolve uma página HTML inteira (502, 530): ela não vai para a conversa. */
export function mensagemDeErro(status: number, corpo: string): string {
  if (/^\s*</.test(corpo)) return status >= 500 ? SEM_CONEXAO : `Erro ${status}`
  try { return JSON.parse(corpo).detail ?? corpo } catch { /* texto simples */ }
  return corpo || `Erro ${status}`
}

async function pedir<T>(url: string, init?: RequestInit): Promise<T> {
  let r: Response
  try {
    r = await fetch(url, { headers: { 'Content-Type': 'application/json' }, credentials: 'same-origin', ...init })
  } catch {
    throw new Error(SEM_CONEXAO)
  }
  if (r.status === 401 && !url.endsWith('/login')) {
    window.dispatchEvent(new Event(EVENTO_SESSAO_EXPIRADA))
    throw new ErroDeAcesso('Sua sessão expirou. Entre de novo.')
  }
  if (r.status === 429) throw new Error('Muitas tentativas. Aguarde um minuto e tente de novo.')
  if (r.status === 204) return undefined as T
  if (!r.ok) throw new Error(mensagemDeErro(r.status, await r.text()))
  return r.json() as Promise<T>
}

export const api = {
  sessao: () => pedir<{ nome: string }>('/api/sessao'),
  login: (email: string, senha: string) =>
    pedir<{ nome: string }>('/api/login', { method: 'POST', body: JSON.stringify({ email, senha }) }),
  logout: () => pedir<unknown>('/api/logout', { method: 'POST' }),
  chat: (mensagens: Mensagem[]) =>
    pedir<{ texto: string; contexto?: string; atletas: ResumoAtleta[]; times: ResumoTime[]; treinadores: ResumoTreinador[]; partidas: ResumoPartida[] }>('/api/chat', {
      method: 'POST',
      body: JSON.stringify({ mensagens: mensagens.map(({ papel, texto, contexto }) => ({ papel, texto, contexto })) }),
    }),
  atleta: (id: number, temporada: number) => pedir<DetalheAtleta>(`/api/atletas/${id}?temporada=${temporada}`),
  /** `todos`: compara com todos os jogadores de linha da liga, e não só com o setor. */
  cartaoDoAtleta: (id: number, temporada: number, todos = false) => pedir<CartaoDoAtleta>(`/api/atletas/${id}/cartao?temporada=${temporada}${todos ? '&todos=true' : ''}`),
  /** Nota jogo a jogo (item 26): analisa cada partida no servidor, então só sob demanda. */
  notasPorJogo: (id: number, temporada: number) => pedir<NotasDoAtleta>(`/api/atletas/${id}/notas-por-jogo?temporada=${temporada}`),
  parecidos: (id: number, temporada: number) => pedir<Parecidos>(`/api/atletas/${id}/parecidos?temporada=${temporada}`),
  ladoALado: (id: number, outro: number) => pedir<LadoALado>(`/api/atletas/${id}/lado-a-lado/${outro}`),
  /** Lista curta e time sombra do usuário logado (item 26, tela 4). */
  listaCurta: () => pedir<ListaCurta>('/api/lista-curta'),
  salvarAlvo: (atletaId: number, alvo: { posicao: string; ordem: number; anotacao?: string | null }) =>
    pedir<void>(`/api/lista-curta/${atletaId}`, { method: 'PUT', body: JSON.stringify(alvo) }),
  removerAlvo: (atletaId: number) => pedir<void>(`/api/lista-curta/${atletaId}`, { method: 'DELETE' }),
  comparar: (ids: number[]) => pedir<Comparacao>(`/api/atletas/comparar?ids=${ids.join(',')}`),
  procurarAtleta: (nome: string) => pedir<{ id: number; nome: string; onde?: string | null }[]>(`/api/atletas/procurar?nome=${encodeURIComponent(nome)}`),
  /** Busca por perfil (a mesma do chat); com mercado=true junta a Série A e as ligas de fora na régua da Série A. */
  busca: (filtros: Record<string, unknown>) =>
    pedir<{ encontrados: number; atletas: ResumoAtleta[]; observacoes: string[]; pontos?: Record<string, number | null>[] | null }>('/api/busca', { method: 'POST', body: JSON.stringify(filtros) }),
  /** Ligas e copas com atletas, por temporada (a mais recente primeiro). */
  competicoes: () => pedir<{ id: number; nome: string; temporada: number; atletas: number; copa: boolean }[]>('/api/competicoes'),
  resumoIa: (id: number, temporada: number) => pedir<{ texto: string }>(`/api/atletas/${id}/resumo-ia?temporada=${temporada}`),
  /** Times de uma liga e temporada (a tabela). */
  times: (competicao: number, temporada: number) => pedir<ResumoTime[]>(`/api/times?competicao=${competicao}&temporada=${temporada}`),
  /** Time x time nos números do ano (item 20): campanha, gols, xG, melhor jogador, clássicos do ano e o estilo de cada um. */
  timeXTime: (id: number, outro: number, competicao: number, temporada: number) =>
    pedir<TimeXTime>(`/api/times/${id}/contra/${outro}?competicao=${competicao}&temporada=${temporada}`),
  time: (id: number, competicao: number, temporada: number) =>
    pedir<DetalheTime>(`/api/times/${id}?competicao=${competicao}&temporada=${temporada}`),
  /** Estilo do time na liga (pressão, recuperações altas, field tilt...); null quando não há métricas de time. */
  estiloNaLiga: async (id: number, competicao?: number, temporada?: number) => {
    const q = competicao && temporada ? `?competicao=${competicao}&temporada=${temporada}` : ''
    const r = await fetch(`/api/times/${id}/estilo${q}`, { credentials: 'same-origin' })
    return r.status === 204 ? null : (r.ok ? (r.json() as Promise<EstiloNaLiga>) : Promise.reject(new Error(`Erro ${r.status}`)))
  },
  timesParaAtleta: (id: number, temporada: number) => pedir<TimesParaAtleta>(`/api/atletas/${id}/times?temporada=${temporada}`),
  treinador: (id: number) => pedir<DetalheTreinador>(`/api/treinadores/${id}`),
  atletasDoTreinador: (id: number) => pedir<AtletaDoTreinador[]>(`/api/treinadores/${id}/atletas`),
  sugestoesParaTreinador: (id: number) => pedir<SugestoesParaTreinador>(`/api/treinadores/${id}/sugestoes`),
  partida: (id: number) => pedir<AnalisePartida>(`/api/partidas/${id}`),
  /** Prancheta tática: vagas do esquema com a escalação provável e o elenco (sem esquema, o mais usado nos últimos jogos). */
  prancheta: (id: number, esquema?: string) =>
    pedir<Prancheta>(`/api/times/${id}/prancheta${esquema ? `?esquema=${encodeURIComponent(esquema)}` : ''}`),
  /** Roteiro do pós-jogo guardado (null se ainda não há) e o pedido para a IA escrever agora. */
  posJogo: async (id: number) => {
    const r = await fetch(`/api/partidas/${id}/pos-jogo`, { credentials: 'same-origin' })
    return r.status === 204 ? null : (r.ok ? (r.json() as Promise<RoteiroPosJogo>) : Promise.reject(new Error(`Erro ${r.status}`)))
  },
  gerarPosJogo: (id: number) => pedir<RoteiroPosJogo>(`/api/partidas/${id}/pos-jogo`, { method: 'POST' }),
  /** "Comentar o jogo" (item 19): os números do jogo com a frase pronta, do ponto de vista do Galo (ou do time pedido). */
  comentar: (id: number, time?: number) => pedir<ComentarioDoJogo>(`/api/partidas/${id}/comentar${time ? `?time=${time}` : ''}`, { method: 'POST' }),
  /** Palpite do modelo (feito/atualizado até o apito; depois, o guardado e se acertou). */
  palpite: (id: number) => pedir<ResultadoPalpite>(`/api/partidas/${id}/palpite`),
  palpites: (time?: string) => pedir<HistoricoDePalpites>(`/api/palpites${time ? `?time=${encodeURIComponent(time)}` : ''}`),
  /** Placar e números do jogo na hora, direto do provedor (intervalo e fim de jogo). */
  aoVivo: (id: number) => pedir<PlacarAoVivo>(`/api/partidas/${id}/ao-vivo`),
  /** Palpite do próximo jogo do time (404 se não houver jogo marcado). */
  proximoPalpite: (time: string) => pedir<ResultadoPalpite>(`/api/palpites/proximo?time=${encodeURIComponent(time)}`),
  /** Mapa de finalizações e de calor (só ligas e pós-jogo); null quando a fonte não tem o jogo. */
  mapa: async (id: number) => {
    const r = await fetch(`/api/partidas/${id}/mapa`, { credentials: 'same-origin' })
    return r.ok && r.status !== 204 ? (r.json() as Promise<MapaDaPartida>) : null
  },
}

export type Palpite = {
  partida: ResumoPartida; chanceMandante: number; chanceEmpate: number; chanceVisitante: number; favorito: 'mandante' | 'empate' | 'visitante'
  placarProvavel: string; chancePlacar: number; feitoEm: string; congelado: boolean
  resultado: 'mandante' | 'empate' | 'visitante' | null; acertou: boolean | null; acertouPlacar: boolean | null
  campoNeutro?: boolean
}
export type LadoAoVivo = { clubeId: number; time: string; gols: number | null; posse: number | null; finalizacoes: number | null; noAlvo: number | null; escanteios: number | null; xg: number | null }
export type PlacarAoVivo = { partidaId: number; status: string; minuto: number | null; mandante: LadoAoVivo; visitante: LadoAoVivo; intervalo: boolean; encerrado: boolean }
export type ResultadoPalpite = { palpite: Palpite | null; partida: ResumoPartida | null; explicacao: string }
export type HistoricoDePalpites = { time: string | null; jogos: number; acertos: number; acertosDePlacar: number; aproveitamento: number | null; palpites: Palpite[] }

export type VagaNaPrancheta = { grade: string; funcao: string; x: number; y: number; atletaId: number | null; nome: string | null }
export type AtletaDaPrancheta = { id: number; nome: string; funcao: string | null; setor: string; titularidades: number; recentes: number }
export type Prancheta = {
  clubeId: number; time: string; temporada: number; esquema: string; esquemas: { esquema: string; jogos: number }[]
  vagas: VagaNaPrancheta[]; elenco: AtletaDaPrancheta[]; explicacao: string
}

// Modo gravação: esconde as fotos dos atletas e treinadores (direito de imagem) para vídeos públicos; os escudos ficam.
const CHAVE_GRAVACAO = 'scout:modo-gravacao'
export function lerModoGravacao(): boolean {
  try { return localStorage.getItem(CHAVE_GRAVACAO) === '1' } catch { return false }
}
export function salvarModoGravacao(ativo: boolean) {
  try { localStorage.setItem(CHAVE_GRAVACAO, ativo ? '1' : '0') } catch { /* sem armazenamento: vale só nesta sessão */ }
}

export type ResumoTreinador = {
  id: number
  nome: string
  foto?: string | null
  clubeId: number
  clube: string
  escudo?: string | null
  competicaoId: number
  competicao: string
  temporada: number
  noCargo: boolean
  inicio: string
  fim: string
  jogos: number
  vitorias: number
  empates: number
  derrotas: number
  aproveitamento?: number | null
  esquemaPreferido?: string | null
  estilo?: string | null
  dimensoes: Destaque[]
  titularesAte23?: number | null
  copa?: boolean
}

export type PassagemDetalhada = {
  passagem: ResumoTreinador
  esquemas: DetalheTime['esquemas']
  indicadores: { nome: string; percentil: number }[]
  estilo?: DetalheTime['estilo']
  idadeMediaTitulares?: number | null
  percentilJovens?: number | null
  noMesmoClube: { id: number; nome: string; inicio: string; fim: string; jogos: number; aproveitamento?: number | null }[]
  comparacao?: string | null
}

export type DetalheTreinador = {
  resumo: ResumoTreinador
  passagens: PassagemDetalhada[]
  carreira?: { idade?: number | null; nacionalidade?: string | null; passagens: { clube: string; escudo?: string | null; inicio?: string | null; fim?: string | null }[] } | null
  observacoes: string[]
}

export type ResumoPartida = {
  id: number
  data: string
  rodada?: string | null
  competicaoId: number
  competicao: string
  temporada: number
  status: string
  mandanteId: number
  mandante: string
  escudoMandante?: string | null
  visitanteId: number
  visitante: string
  escudoVisitante?: string | null
  golsMandante?: number | null
  golsVisitante?: number | null
}

export type LadoDaPartida = {
  clubeId: number
  time: string
  esquema?: string | null
  treinadorId?: number | null
  treinador?: string | null
  /** x/y (0–100): lugar no desenho tático; x da esquerda para a direita do time, y do próprio gol ao adversário. */
  titulares: { id?: number | null; nome: string; funcao?: string | null; x?: number | null; y?: number | null }[]
  reservas: { id?: number | null; nome: string }[]
}

export type EventoDaPartida = {
  minuto: number
  acrescimo?: number | null
  clubeId: number
  tipo: string
  jogador?: string | null
  outro?: string | null
  detalhe?: string | null
  jogadorId?: number | null
  outroId?: number | null
}

/** Percentil do rendimento no jogo (levado a 90 min) contra o setor na temporada. */
export type IndicadorNoJogo = { chave: string; nome: string; percentil?: number | null; doSetor: boolean }

export type DesempenhoNoJogo = {
  atletaId: number
  nome: string
  clubeId: number
  funcao?: string | null
  setor: string
  minutos: number
  /** Nota do jogo (0–100); nula quando jogou pouco para medir. */
  nota?: number | null
  gols: number
  assistencias: number
  amarelos: number
  vermelhos: number
  indicadores: IndicadorNoJogo[]
}

export type AnalisePartida = {
  partida: ResumoPartida
  mandante: LadoDaPartida
  visitante: LadoDaPartida
  eventos: EventoDaPartida[]
  aspectos: { aspecto: string; vantagem?: string | null; percentilMandante?: number | null; percentilVisitante?: number | null }[]
  observacoes: string[]
  desfecho?: string | null
  desempenhos?: DesempenhoNoJogo[] | null
  /** Jogos anteriores entre os dois (só os que estão na base); V/E/D do lado do mandante deste jogo. */
  confronto?: { vitoriasMandante: number; empates: number; vitoriasVisitante: number; desdeAno?: number | null; ultimos: ResumoPartida[] } | null
  /** O jogo seguinte de cada time depois desta partida. */
  jogosSeguintes?: ResumoPartida[] | null
}

/** Métrica de time por jogo e a posição na liga (1 = quem mais tem; no PPDA, quem mais pressiona). `frase` pronta para vídeo. */
export type MetricaNaLiga = { chave: string; nome: string; valor: number; posicao: number; total: number; mediaDaLiga: number; maisEhMais: boolean; frase: string }
export type EstiloNaLiga = { clubeId: number; time: string; competicaoId: number; competicao: string; temporada: number; jogos: number; metricas: MetricaNaLiga[]; fonte: string }

/** Finalização no campo de 105x68 m, sempre atacando para a direita; xg de 0 a 1. */
export type FinalizacaoNoMapa = {
  clubeId: number; jogador: string; minuto: number; x: number; y: number; xg: number
  noAlvo: boolean; gol: boolean; dentroDaArea: boolean; situacao?: string | null
  /** travada por um defensor (não conta como no alvo) */
  bloqueada?: boolean
}
/** Mapa de uma fonte externa: finalizações e grade de calor 16x12 ([x, y, ações]) com o mandante atacando para a direita. */
/** O mapa de um jogador, com o nome da fonte do mapa (pode diferir do nosso; ver ligarJogador). */
export type CalorDoJogador = { clubeId: number; nome: string; camisa?: number | null; acoes: number; celulas: number[][] }
export type MapaDaPartida = {
  finalizacoes: FinalizacaoNoMapa[]; calor: { clubeId: number; acoes: number; celulas: number[][] }[]; fonte: string
  jogadores?: CalorDoJogador[] | null
}

/** Roteiro do Short de pós-jogo (canal Galo na Lupa), escrito pela IA. */
export type RoteiroPosJogo = { partidaId: number; texto: string; criadoEm: string; avisadoEm?: string | null }

export type AtletaDoTreinador = { atleta: ResumoAtleta; jogosComEle: number; funcaoComEle?: string | null }

export type SugestoesParaTreinador = {
  treinador: ResumoTreinador
  funcoes: {
    funcao: string
    jogos: number
    notaTitulares?: number | null
    percentilNaCompeticao?: number | null
    perfil: Destaque[]
    quemEleEscala: string[]
    sugestoes: { atleta: ResumoAtleta; semelhanca: number }[]
  }[]
  observacoes: string[]
}
