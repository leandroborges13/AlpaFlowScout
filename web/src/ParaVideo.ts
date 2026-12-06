import type { AnalisePartida, CartaoDoAtleta, ItemDoCartao, Parecidos, LadoALado, HistoricoDePalpites, Palpite, PlacarAoVivo, CalorDoJogador, DesempenhoNoJogo, FinalizacaoNoMapa, MapaDaPartida, EstiloNaLiga, DetalheAtleta, TimeXTime } from './api'
import { comAlfa, coresDoClube, coresDoJogo } from './Cores'

// "Para vídeo": cartões 1080x1920 (9:16) para os Shorts do canal Galo na Lupa (@galonalupa), desenhados em canvas e baixados como PNG.
// O conteúdo fica na janela 1000x735 em (40, 330), a mesma da moldura dos Shorts: o cartão entra direto na montagem.
// Embaixo da janela fica espaço para o rosto e a legenda; no rodapé, a marca do canal.
const L = 1080, A = 1920
const JANELA = { x: 40, y: 330, w: 1000, h: 735 }
// Identidade Galo na Lupa: preto, grafite, branco e dourado (marketing/identidade-lupa no repositório do kazapet)
const COR = { fundo: '#0a0a0a', painel: '#161616', linha: '#2a2a2a', destaque: '#f5c400', texto: '#ffffff', suave: '#bdbdbd', rival: '#6b6b6b', campo: '#1a1a1a', faixa: '#1e1e1e' }
const FONTE = 'Inter, system-ui, sans-serif'

type Ctx = CanvasRenderingContext2D

function novaTela(largura = L, altura = A): [HTMLCanvasElement, Ctx] {
  const c = document.createElement('canvas')
  c.width = largura
  c.height = altura
  const ctx = c.getContext('2d')!
  const g = ctx.createRadialGradient(largura / 2, altura * 0.36, 100, largura / 2, altura * 0.36, altura * 0.68)
  g.addColorStop(0, '#1c1c1c')
  g.addColorStop(1, COR.fundo)
  ctx.fillStyle = g
  ctx.fillRect(0, 0, largura, altura)
  // o listrado da camisa, bem apagado
  ctx.fillStyle = 'rgba(255,255,255,.035)'
  for (let x = 0; x < largura; x += 140) ctx.fillRect(x, 0, 70, altura)
  return [c, ctx]
}

/**
 * O mesmo cartão no formato do feed do Instagram (1080x1350, 4:5), para carrossel. Do cartão vertical (1080x1920) entra do selo
 * até a marca do rodapé, reduzido para caber na altura; do cartão do X (1600x900), a imagem inteira na largura. O que sobra
 * vira o fundo listrado do canal.
 */
export function paraCarrossel({ nome, canvas }: Cartao): Cartao {
  const c = document.createElement('canvas')
  c.width = 1080; c.height = 1350
  const ctx = c.getContext('2d')!
  // fundo liso: o listrado reduzido do cartão não alinharia com um listrado novo
  ctx.fillStyle = COR.fundo; ctx.fillRect(0, 0, 1080, 1350)
  const vertical = canvas.height > canvas.width
  // recorte: no vertical, do topo do selo (y 70) até abaixo do @ do rodapé; o resto do cartão é só fundo
  const [sx, sy, sw, sh] = vertical ? [0, 70, canvas.width, A - 70 - 70] : [0, 0, canvas.width, canvas.height]
  const margem = 36
  const escala = Math.min((1080 - 2 * margem) / sw, (1350 - 2 * margem) / sh)
  const w = sw * escala, h = sh * escala, x = (1080 - w) / 2, y = (1350 - h) / 2
  ctx.save()
  ctx.beginPath(); ctx.roundRect(x, y, w, h, 28); ctx.clip()
  ctx.imageSmoothingQuality = 'high'
  ctx.drawImage(canvas, sx, sy, sw, sh, x, y, w, h)
  ctx.restore()
  ctx.lineWidth = 3; ctx.strokeStyle = COR.linha
  ctx.beginPath(); ctx.roundRect(x, y, w, h, 28); ctx.stroke()
  return { nome: `${nome}-carrossel`, canvas: c }
}

function fonte(ctx: Ctx, tamanho: number, peso = 700) {
  ctx.font = `${peso} ${tamanho}px ${FONTE}`
}

/** Quebra o texto em linhas que cabem na largura (respeita as quebras de linha do texto). */
function linhas(ctx: Ctx, texto: string, largura: number): string[] {
  const saida: string[] = []
  for (const paragrafo of texto.split('\n')) {
    let atual = ''
    for (const palavra of paragrafo.split(/\s+/).filter(Boolean)) {
      const teste = atual ? `${atual} ${palavra}` : palavra
      if (ctx.measureText(teste).width > largura && atual) { saida.push(atual); atual = palavra }
      else atual = teste
    }
    saida.push(atual)
  }
  return saida
}

/** Escreve o texto no maior tamanho (entre max e min) que cabe na caixa; no mínimo, corta com reticências. */
function textoNaCaixa(ctx: Ctx, texto: string, x: number, y: number, w: number, h: number, max: number, min: number, cor = COR.texto, peso = 600) {
  let tam = max
  let ls: string[] = []
  for (; tam >= min; tam -= 2) {
    fonte(ctx, tam, peso)
    ls = linhas(ctx, texto, w)
    if (ls.length * tam * 1.3 <= h) break
  }
  tam = Math.max(tam, min)
  const cabem = Math.floor(h / (tam * 1.3))
  if (ls.length > cabem) ls = [...ls.slice(0, cabem - 1), `${ls[cabem - 1]}…`]
  ctx.fillStyle = cor
  ctx.textBaseline = 'top'
  ls.forEach((l, i) => ctx.fillText(l, x, y + i * tam * 1.3))
  return y + ls.length * tam * 1.3
}

function caixa(ctx: Ctx, x: number, y: number, w: number, h: number, r: number, cor: string) {
  ctx.beginPath()
  ctx.roundRect(x, y, w, h, r)
  ctx.fillStyle = cor
  ctx.fill()
}

/** Selo e título no topo (acima da janela), a janela vazia e a marca no rodapé. */
function moldura(ctx: Ctx, selo: string, titulo: string, tamanhoTitulo = 64) {
  fonte(ctx, 30, 800)
  const ws = ctx.measureText(selo).width + 44
  caixa(ctx, (L - ws) / 2, 90, ws, 52, 26, COR.destaque)
  ctx.fillStyle = COR.fundo
  ctx.textAlign = 'center'
  ctx.textBaseline = 'middle'
  ctx.fillText(selo, L / 2, 117)
  ctx.fillStyle = COR.texto
  fonte(ctx, tamanhoTitulo, 800)
  // o título tem duas linhas; o que passar disso termina em reticências
  let ls = linhas(ctx, titulo, 960)
  if (ls.length > 2) ls = [ls[0], `${ls[1].replace(/[s,.;:]+$/, '')}…`]
  ctx.textBaseline = 'top'
  ls.forEach((l, i) => ctx.fillText(l, L / 2, 168 + i * tamanhoTitulo * 1.12))
  ctx.textAlign = 'left'
  caixa(ctx, JANELA.x, JANELA.y, JANELA.w, JANELA.h, 32, COR.painel)
  marca(ctx, A - 150)
  ctx.textAlign = 'left'
}

/** O logo do canal: a lupa dourada com o listrado da camisa e as três barras dentro da lente (viewBox 120 do logo.svg). */
function lupa(ctx: Ctx, x: number, y: number, tamanho: number) {
  const s = tamanho / 120
  ctx.save()
  ctx.translate(x, y)
  ctx.scale(s, s)
  ctx.strokeStyle = COR.destaque; ctx.lineCap = 'round'; ctx.lineWidth = 15
  ctx.beginPath(); ctx.moveTo(78, 78); ctx.lineTo(108, 108); ctx.stroke()
  ctx.save()
  ctx.beginPath(); ctx.arc(50, 50, 36, 0, Math.PI * 2); ctx.clip()
  ctx.fillStyle = '#0a0a0a'; ctx.fillRect(0, 0, 100, 100)
  ctx.fillStyle = '#f2f2f2'; for (const lx of [20, 42, 64]) ctx.fillRect(lx, 0, 11, 100)
  ctx.fillStyle = 'rgba(10,10,10,.6)'; ctx.fillRect(0, 0, 100, 100)
  ctx.fillStyle = COR.destaque
  for (const [bx, by, bh] of [[29, 54, 20], [45, 42, 32], [61, 29, 45]]) { ctx.beginPath(); ctx.roundRect(bx, by, 11, bh, 3); ctx.fill() }
  ctx.restore()
  ctx.lineWidth = 7; ctx.beginPath(); ctx.arc(50, 50, 38, 0, Math.PI * 2); ctx.stroke()
  ctx.restore()
}

/** Rodapé com a marca: lupa + "Galo na Lupa" e, embaixo, o @ e a fonte dos dados. `y` é o meio da linha do nome. */
function marca(ctx: Ctx, y: number) {
  fonte(ctx, 40, 900)
  const n1 = 'Galo na ', n2 = 'Lupa'
  const wn = ctx.measureText(n1).width + ctx.measureText(n2).width
  const tam = 76, total = tam + 18 + wn
  const x0 = (L - total) / 2
  lupa(ctx, x0, y - tam / 2 + 6, tam)
  ctx.textAlign = 'left'; ctx.textBaseline = 'middle'
  ctx.fillStyle = COR.texto; ctx.fillText(n1, x0 + tam + 18, y)
  ctx.fillStyle = COR.destaque; ctx.fillText(n2, x0 + tam + 18 + ctx.measureText(n1).width, y)
  ctx.textAlign = 'center'
  fonte(ctx, 26, 700); ctx.fillStyle = COR.suave
  ctx.fillText('@galonalupa · dados: AlpaFlow Scout', L / 2, y + 54)
}

/** Um cartão pronto: o nome do arquivo (sem .png) e a imagem. */
export type Cartao = { nome: string; canvas: HTMLCanvasElement }

// Durante coletar(), os cartões vão para a galeria da tela em vez de baixar
let coletados: Cartao[] | null = null

async function baixar(c: HTMLCanvasElement, nome: string) {
  if (coletados) { coletados.push({ nome, canvas: c }); return }
  await baixarCartao({ nome, canvas: c })
}

export async function baixarCartao({ nome, canvas }: Cartao) {
  const blob = await new Promise<Blob | null>((ok) => canvas.toBlob(ok, 'image/png'))
  if (!blob) return
  const a = document.createElement('a')
  a.href = URL.createObjectURL(blob)
  a.download = `${nome}.png`
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 5000)
}

/** Roda os geradores (cartaoDaResposta, cartoesDaPartida, cartaoDoJogador) e devolve os cartões em vez de baixar. */
export async function coletar(gerar: () => Promise<unknown>): Promise<Cartao[]> {
  coletados = []
  try { await gerar(); return coletados } finally { coletados = null }
}

const nomeDeArquivo = (t: string) => t.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[^a-zA-Z0-9]+/g, '-').replace(/^-|-$/g, '').toLowerCase().slice(0, 50)

async function prontoParaDesenhar() {
  try { await Promise.all([document.fonts.load(`800 64px Inter`), document.fonts.load(`600 40px Inter`)]) } catch { /* sem a fonte: usa a do sistema */ }
}

/** Cartão de uma resposta do chat: a pergunta no topo e a resposta na janela, no maior tamanho que couber. */
export async function cartaoDaResposta(pergunta: string, resposta: string) {
  await prontoParaDesenhar()
  const [c, ctx] = novaTela()
  moldura(ctx, 'Perguntei para a IA', pergunta, 50)
  textoNaCaixa(ctx, resposta, JANELA.x + 50, JANELA.y + 50, JANELA.w - 100, JANELA.h - 100, 46, 26)
  await baixar(c, `para-video-${nomeDeArquivo(pergunta)}`)
}

/**
 * Cartões do jogo, na ordem do roteiro: placar e gols, onde o jogo foi ganho (aspectos), os destaques pela nota e, quando há o
 * mapa (ligas, pós-jogo), onde cada time finalizou e onde o time do canal teve a bola.
 */
export async function cartoesDaPartida(a: AnalisePartida, mapa?: MapaDaPartida | null) {
  await prontoParaDesenhar()
  const p = a.partida
  const jogo = `${p.mandante} ${p.golsMandante ?? ''} x ${p.golsVisitante ?? ''} ${p.visitante}`
  const selo = [p.competicao, p.rodada?.replace('Regular Season - ', 'Rodada ')].filter(Boolean).join(' · ')
  const nome = nomeDeArquivo(`${p.mandante}-${p.visitante}`)
  const time = (clubeId: number) => (clubeId === p.mandanteId ? p.mandante : p.visitante)
  const [corM, corV] = coresDoJogo(p.mandante, p.visitante)
  const corDe = (clubeId: number) => (clubeId === p.mandanteId ? corM : corV)

  // 1. Placar e gols
  {
    const [c, ctx] = novaTela()
    moldura(ctx, selo, 'O jogo')
    ctx.textAlign = 'center'
    fonte(ctx, 44, 800)
    ctx.fillStyle = corM
    ctx.fillText(p.mandante, L / 2 - 250, JANELA.y + 70)
    ctx.fillStyle = corV
    ctx.fillText(p.visitante, L / 2 + 250, JANELA.y + 70)
    fonte(ctx, 150, 800)
    ctx.fillStyle = COR.texto
    ctx.fillText(`${p.golsMandante ?? '-'}  x  ${p.golsVisitante ?? '-'}`, L / 2, JANELA.y + 130)
    if (a.desfecho) { fonte(ctx, 32, 700); ctx.fillStyle = COR.destaque; ctx.fillText(a.desfecho, L / 2, JANELA.y + 300) }
    ctx.textAlign = 'left'
    const gols = [...a.eventos].filter((e) => e.tipo.startsWith('Gol')).sort((x, y) => x.minuto - y.minuto || (x.acrescimo ?? 0) - (y.acrescimo ?? 0))
    let y = JANELA.y + 370
    for (const g of gols.slice(0, 7)) {
      const minuto = g.acrescimo ? `${g.minuto}+${g.acrescimo}'` : `${g.minuto}'`
      fonte(ctx, 34, 800)
      ctx.fillStyle = corDe(g.clubeId)
      ctx.fillText(minuto, JANELA.x + 60, y)
      fonte(ctx, 34, 600)
      ctx.fillStyle = COR.texto
      const extra = g.tipo === 'Gol' ? '' : ` (${g.tipo.replace('Gol ', '').replace('de ', '')})`
      ctx.fillText(`${g.jogador ?? '?'}${extra} · ${time(g.clubeId)}`, JANELA.x + 210, y)
      y += 50
    }
    await baixar(c, `${nome}-1-placar`)
  }

  // 2. Onde o jogo foi ganho: percentil de cada time contra os próprios jogos da temporada
  {
    const [c, ctx] = novaTela()
    moldura(ctx, jogo, 'Onde o jogo foi decidido')
    // até 5 aspectos, os de vantagem clara primeiro (o "equilibrado" diz pouco no vídeo)
    const aspectos = a.aspectos.filter((x) => x.percentilMandante != null && x.percentilVisitante != null)
      .sort((x, y) => Number(x.vantagem === 'Equilibrado') - Number(y.vantagem === 'Equilibrado')).slice(0, 5)
    fonte(ctx, 24, 700)
    ctx.fillStyle = corM
    ctx.fillText(`■ ${p.mandante}`, JANELA.x + 50, JANELA.y + 36)
    ctx.fillStyle = corV
    ctx.fillText(`■ ${p.visitante}`, JANELA.x + 420, JANELA.y + 36)
    let y = JANELA.y + 90
    const largura = JANELA.w - 100
    for (const x of aspectos) {
      fonte(ctx, 30, 700)
      ctx.fillStyle = COR.texto
      ctx.fillText(x.aspecto, JANELA.x + 50, y)
      for (const [k, valor, cor] of [[0, x.percentilMandante!, corM], [1, x.percentilVisitante!, corV]] as const) {
        const by = y + 44 + k * 26
        caixa(ctx, JANELA.x + 50, by, largura - 90, 18, 9, COR.linha)
        caixa(ctx, JANELA.x + 50, by, Math.max(18, ((largura - 90) * valor) / 100), 18, 9, cor)
        fonte(ctx, 22, 800)
        ctx.fillStyle = cor
        ctx.fillText(`${Math.round(valor)}`, JANELA.x + 50 + largura - 70, by - 3)
      }
      y += 120
    }
    fonte(ctx, 22, 600)
    ctx.fillStyle = COR.suave
    ctx.fillText('Percentil: o jogo comparado com os próprios jogos do time na temporada (0 a 100)', JANELA.x + 50, JANELA.y + JANELA.h - 50)
    await baixar(c, `${nome}-2-onde-foi-decidido`)
  }

  // 3. Destaques pela nota da IA
  {
    const [c, ctx] = novaTela()
    moldura(ctx, jogo, 'Os destaques pela IA')
    const destaques = (a.desempenhos ?? []).filter((d) => d.nota != null).sort((x, y) => y.nota! - x.nota!).slice(0, 5)
    let y = JANELA.y + 50
    for (const d of destaques) {
      caixa(ctx, JANELA.x + 40, y, JANELA.w - 80, 106, 22, COR.faixa)
      caixa(ctx, JANELA.x + 40, y, 12, 106, 6, corDe(d.clubeId)) // faixa com a cor do clube
      fonte(ctx, 64, 800)
      ctx.fillStyle = corDe(d.clubeId)
      ctx.textAlign = 'center'
      ctx.fillText(`${Math.round(d.nota!)}`, JANELA.x + 130, y + 20)
      ctx.textAlign = 'left'
      fonte(ctx, 38, 800)
      ctx.fillStyle = COR.texto
      ctx.fillText(d.nome, JANELA.x + 230, y + 14)
      fonte(ctx, 26, 600)
      ctx.fillStyle = COR.suave
      const feitos = [d.gols ? `${d.gols} gol${d.gols > 1 ? 's' : ''}` : '', d.assistencias ? `${d.assistencias} assist.` : ''].filter(Boolean).join(' · ')
      ctx.fillText([time(d.clubeId), d.funcao, feitos].filter(Boolean).join(' · '), JANELA.x + 230, y + 64)
      y += 120
    }
    fonte(ctx, 22, 600)
    ctx.fillStyle = COR.suave
    ctx.fillText('Nota do jogo de 0 a 100, calculada pela IA do AlpaFlow Scout', JANELA.x + 50, JANELA.y + JANELA.h - 50)
    await baixar(c, `${nome}-3-destaques`)
  }

  await cartaoDasNotas(a, jogo, nome)

  if (mapa) {
    await cartaoDoMapa(a, mapa, jogo, nome)
    // 5º: o mapa do destaque do time do canal (a maior nota entre os que a fonte do mapa também tem)
    const foco = p.visitanteId === TIME_DO_CANAL ? p.visitanteId : p.mandanteId
    const destaque = (a.desempenhos ?? []).filter((d) => d.clubeId === foco && d.nota != null)
      .sort((x, y) => y.nota! - x.nota!).find((d) => ligarJogador(d.nome, d.clubeId, mapa))
    if (destaque) await cartaoDoJogador(a, mapa, destaque, '5-destaque')
  }
}

/** Cor da nota (0 a 100): azul é jogo muito bom, verde bom, amarelo regular, laranja abaixo. */
export function corDaNota(nota: number | null | undefined) {
  if (nota == null) return '#5a5a5a'
  return nota >= 70 ? '#2f9bff' : nota >= 55 ? '#1fbf6a' : nota >= 40 ? '#e0b10f' : '#f07a2a'
}

/**
 * As notas do time do canal (ou do mandante) no desenho tático: o campo deitado com os titulares, cada um com a nota numa
 * bolinha colorida e o nome embaixo, uma estrela no melhor do time e, no rodapé da janela, quem entrou com a nota.
 */
async function cartaoDasNotas(a: AnalisePartida, jogo: string, nome: string) {
  const p = a.partida
  const foco = p.visitanteId === TIME_DO_CANAL ? 'visitante' : 'mandante'
  const lado = a[foco]
  const clubeId = foco === 'visitante' ? p.visitanteId : p.mandanteId
  if (!lado.titulares.some((j) => j.x != null)) return
  const notas = new Map((a.desempenhos ?? []).map((d) => [d.atletaId, d]))
  const titulares = new Set(lado.titulares.map((j) => j.id))
  const entraram = (a.desempenhos ?? []).filter((d) => d.clubeId === clubeId && !titulares.has(d.atletaId))
  const doTime = (a.desempenhos ?? []).filter((d) => d.clubeId === clubeId && d.nota != null)
  const corTime = coresDoClube(lado.time).destaque
  const melhor = doTime.length ? doTime.reduce((m, d) => (d.nota! > m.nota! ? d : m)).atletaId : null

  const [c, ctx] = novaTela()
  moldura(ctx, jogo, `As notas do ${lado.time}${lado.esquema ? ` · ${lado.esquema}` : ''}`, 56)
  // campo deitado: o time ataca para a direita, a esquerda dele fica em cima
  const cx = JANELA.x + 30, cy = JANELA.y + 24, cw = JANELA.w - 60, ch = JANELA.h - 150
  caixa(ctx, cx, cy, cw, ch, 18, COR.campo)
  ctx.strokeStyle = 'rgba(255,255,255,.28)'
  ctx.lineWidth = 3
  ctx.strokeRect(cx + 10, cy + 10, cw - 20, ch - 20)
  ctx.beginPath(); ctx.moveTo(cx + cw / 2, cy + 10); ctx.lineTo(cx + cw / 2, cy + ch - 10); ctx.stroke()
  ctx.beginPath(); ctx.arc(cx + cw / 2, cy + ch / 2, ch * 0.14, 0, Math.PI * 2); ctx.stroke()
  for (const lx of [cx + 10, cx + cw - 10 - cw * 0.157]) ctx.strokeRect(lx, cy + ch * 0.2, cw * 0.157, ch * 0.6)

  const curto = (n: string) => { const s = n.includes('. ') ? n.slice(n.lastIndexOf('. ') + 2) : n; return s.length > 11 ? s.split(/\s+/).pop()! : s }
  for (const j of lado.titulares) {
    if (j.x == null || j.y == null) continue
    const px = cx + 40 + ((j.y <= 5 ? 2 : j.y) / 92) * (cw - 90)
    const py = cy + 22 + (j.x / 100) * (ch - 78)
    const d = j.id != null ? notas.get(j.id) : undefined
    ctx.beginPath(); ctx.arc(px, py, 28, 0, Math.PI * 2); ctx.fillStyle = corDaNota(d?.nota); ctx.fill()
    ctx.lineWidth = 5; ctx.strokeStyle = corTime; ctx.stroke() // anel com a cor do clube
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
    fonte(ctx, 26, 900); ctx.fillStyle = '#fff'
    ctx.fillText(d?.nota != null ? `${Math.round(d.nota)}` : '–', px, py + 1)
    if (d && d.atletaId === melhor) { fonte(ctx, 22, 900); ctx.fillText('⭐', px + 26, py - 22) }
    fonte(ctx, 22, 800)
    ctx.lineWidth = 6; ctx.strokeStyle = COR.fundo; ctx.strokeText(curto(j.nome), px, py + 44)
    ctx.fillStyle = '#fff'; ctx.fillText(curto(j.nome), px, py + 44)
  }
  // quem entrou
  ctx.textAlign = 'left'; ctx.textBaseline = 'middle'
  let x = JANELA.x + 40
  const y = cy + ch + 46
  fonte(ctx, 26, 800); ctx.fillStyle = COR.suave
  ctx.fillText('Entraram:', x, y); x += ctx.measureText('Entraram: ').width + 6
  for (const d of entraram.slice(0, 5)) {
    const t = curto(d.nome)
    fonte(ctx, 24, 800)
    const w = ctx.measureText(t).width + 76
    if (x + w > JANELA.x + JANELA.w - 30) break
    caixa(ctx, x, y - 24, w, 48, 24, COR.faixa)
    ctx.beginPath(); ctx.arc(x + 24, y, 17, 0, Math.PI * 2); ctx.fillStyle = corDaNota(d.nota); ctx.fill()
    fonte(ctx, 17, 900); ctx.fillStyle = '#fff'; ctx.textAlign = 'center'
    ctx.fillText(d.nota != null ? `${Math.round(d.nota)}` : '–', x + 24, y + 1)
    ctx.textAlign = 'left'; fonte(ctx, 24, 800); ctx.fillText(t, x + 50, y + 1)
    x += w + 10
  }
  fonte(ctx, 22, 600); ctx.fillStyle = COR.suave; ctx.textBaseline = 'top'
  ctx.fillText('Nota de 0 a 100 pela IA do Scout · ⭐ melhor do time · – menos de 30 min em campo', JANELA.x + 40, JANELA.y + JANELA.h - 40)
  await baixar(c, `${nome}-3b-notas`)
}

const SEM_PESO = new Set(['de', 'da', 'do', 'dos', 'das', 'jr', 'junior', 'filho', 'neto'])
const tokens = (nome: string) => nome.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase()
  .split(/[^a-z]+/).filter((t) => t.length >= 3 && !SEM_PESO.has(t))
function distancia(a: string, b: string) {
  const d = Array.from({ length: b.length + 1 }, (_, j) => j)
  for (let i = 1; i <= a.length; i++) {
    let anterior = d[0]
    d[0] = i
    for (let j = 1; j <= b.length; j++) {
      const guardado = d[j]
      d[j] = Math.min(d[j] + 1, d[j - 1] + 1, anterior + (a[i - 1] === b[j - 1] ? 0 : 1))
      anterior = guardado
    }
  }
  return d[b.length]
}
const parecidos = (a: string, b: string) => a === b || (Math.min(a.length, b.length) >= 4 && (distancia(a, b) <= 1 || a.startsWith(b) || b.startsWith(a)))

/**
 * O mapa de calor do nosso atleta na fonte do mapa, que escreve os nomes de outro jeito ("Vitor Hugo" x "Victor Hugo",
 * "K. Castaño" x "Kevin Castaño"). Só no mesmo time, e só quando todas as partes do nome mais curto batem com o outro.
 * Empate ou nada parecido: null (melhor não mostrar do que mostrar o mapa de outra pessoa).
 */
export function ligarJogador(nome: string, clubeId: number, mapa: MapaDaPartida): CalorDoJogador | null {
  const nossos = tokens(nome)
  if (nossos.length === 0) return null
  const candidatos = (mapa.jogadores ?? []).filter((j) => j.clubeId === clubeId).map((j) => {
    const deles = tokens(j.nome)
    const [curto, longo] = nossos.length <= deles.length ? [nossos, deles] : [deles, nossos]
    const batem = curto.filter((t) => longo.some((o) => parecidos(t, o))).length
    // parte idêntica vale mais que parecida: o Galo tem "Vitor Hugo" (zagueiro) e "Victor Hugo" (meia), dois jogadores
    const iguais = curto.filter((t) => longo.includes(t)).length
    return { j, ok: curto.length > 0 && batem === curto.length, pontos: batem + iguais }
  }).filter((c) => c.ok).sort((x, y) => y.pontos - x.pontos)
  if (candidatos.length === 0 || (candidatos.length > 1 && candidatos[1].pontos === candidatos[0].pontos)) return null
  return candidatos[0].j
}

/**
 * Cartão de um jogador: na janela, onde ele teve a bola (mancha de calor, o time dele atacando para a direita) e as finalizações
 * dele por cima. Devolve false quando a fonte do mapa não tem o jogador (aí não baixa nada).
 */
export async function cartaoDoJogador(a: AnalisePartida, mapa: MapaDaPartida, d: DesempenhoNoJogo, sufixo = 'jogador') {
  const calor = ligarJogador(d.nome, d.clubeId, mapa)
  if (!calor || calor.celulas.length === 0) return false
  await prontoParaDesenhar()
  const p = a.partida
  const [c, ctx] = novaTela()
  moldura(ctx, `${p.mandante} ${p.golsMandante ?? ''} x ${p.golsVisitante ?? ''} ${p.visitante}`, `Onde ${d.nome} jogou`)
  const feitos = [d.gols ? `${d.gols} gol${d.gols > 1 ? 's' : ''}` : '', d.assistencias ? `${d.assistencias} assist.` : ''].filter(Boolean)
  const cor = coresDoClube(d.clubeId === p.mandanteId ? p.mandante : p.visitante).destaque
  fonte(ctx, 30, 800)
  ctx.textBaseline = 'middle'
  ctx.fillStyle = cor
  ctx.fillText([d.nota != null ? `Nota ${Math.round(d.nota)} da IA` : '', d.funcao, ...feitos].filter(Boolean).join(' · '), JANELA.x + 40, JANELA.y + 45)
  const k = mancha(ctx, JANELA.x + 40, JANELA.y + 85, JANELA.w - 80, calor.celulas, d.clubeId !== p.mandanteId)
  // as finalizações dele (a fonte sempre manda atacando para a direita, como o campo acima)
  const chutes = mapa.finalizacoes.filter((f) => f.clubeId === d.clubeId && f.jogador === calor.nome)
  for (const f of chutes) {
    ctx.beginPath()
    ctx.arc(k.px(f.x), k.py(68 - f.y), 9 + Math.sqrt(f.xg) * 42, 0, Math.PI * 2) // y alto = esquerda de quem ataca = em cima
    ctx.fillStyle = comAlfa(cor, 0.75)
    ctx.fill()
    ctx.lineWidth = f.gol ? 5 : 2
    ctx.strokeStyle = f.gol ? '#ffd166' : '#ffffff'
    ctx.stroke()
  }
  fonte(ctx, 24, 700)
  ctx.textBaseline = 'top'
  ctx.fillStyle = COR.texto
  const finalizacoes = chutes.length ? ` · ${chutes.length} finalizaç${chutes.length > 1 ? 'ões' : 'ão'} (bolinhas)` : ''
  ctx.fillText(`${calor.acoes} ações com a bola${finalizacoes} · ataca para a direita →`, JANELA.x + 40, JANELA.y + 85 + k.h + 18)
  fonte(ctx, 20, 600)
  ctx.fillStyle = COR.suave
  ctx.fillText(`Quanto mais quente, mais vezes ele teve a bola ali · dados: ${mapa.fonte}`, JANELA.x + 40, JANELA.y + 85 + k.h + 56)
  await baixar(c, `${nomeDeArquivo(`${p.mandante}-${p.visitante}`)}-${sufixo}-${nomeDeArquivo(d.nome)}`)
  return true
}

/**
 * "No campo" do painel da partida: o mapa de finalizações (a janela do 4º cartão) e o de calor (a parte de baixo), recortados
 * do cartão para a análise na tela. calor é nulo quando a fonte não tem o mapa do time.
 */
export async function recortesDoMapa(a: AnalisePartida, mapa: MapaDaPartida): Promise<{ finalizacoes: string; calor: string | null }> {
  await prontoParaDesenhar()
  const p = a.partida
  const [cartao] = await coletar(() => cartaoDoMapa(a, mapa, `${p.mandante} x ${p.visitante}`, 'mapa'))
  const recorte = (y: number, h: number) => {
    const c = document.createElement('canvas')
    c.width = JANELA.w
    c.height = h
    c.getContext('2d')!.drawImage(cartao.canvas, JANELA.x, y, JANELA.w, h, 0, 0, JANELA.w, h)
    return c.toDataURL('image/png')
  }
  const foco = p.visitanteId === TIME_DO_CANAL ? p.visitanteId : p.mandanteId
  return {
    finalizacoes: recorte(JANELA.y, JANELA.h),
    calor: mapa.calor.some((t) => t.clubeId === foco && t.celulas.length > 0) ? recorte(JANELA.y + JANELA.h + 5, 700) : null,
  }
}

/** O Galo (id 1062 no provedor) é o time do canal: quando joga, é ele que aparece atacando para a direita e no mapa de calor. */
const TIME_DO_CANAL = 1062

/** Campo deitado (105 x 68 m) com as linhas principais; devolve a altura e a conversão de metros para a tela. */
function campo(ctx: Ctx, x: number, y: number, w: number, fundo = true) {
  const h = (w * 68) / 105
  if (fundo) caixa(ctx, x, y, w, h, 8, COR.campo)
  ctx.strokeStyle = 'rgba(255,255,255,.45)'
  ctx.lineWidth = 3
  ctx.strokeRect(x, y, w, h)
  ctx.beginPath(); ctx.moveTo(x + w / 2, y); ctx.lineTo(x + w / 2, y + h); ctx.stroke()
  ctx.beginPath(); ctx.arc(x + w / 2, y + h / 2, (9.15 / 105) * w, 0, Math.PI * 2); ctx.stroke()
  const ax = (16.5 / 105) * w, ay = (40.3 / 68) * h
  ctx.strokeRect(x, y + (h - ay) / 2, ax, ay)
  ctx.strokeRect(x + w - ax, y + (h - ay) / 2, ax, ay)
  return { h, px: (m: number) => x + (m / 105) * w, py: (m: number) => y + (m / 68) * h }
}

/**
 * Campo com a mancha de calor da grade 16x12 ([x, y, ações], mandante atacando para a direita); `espelha` vira o campo para o
 * visitante também atacar para a direita. A grade numa telinha, ampliada com suavização e desfoque, vira a "mancha".
 */
function mancha(ctx: Ctx, x0: number, y0: number, largura: number, celulas: number[][], espelha: boolean) {
  const k = campo(ctx, x0, y0, largura)
  const mini = document.createElement('canvas')
  mini.width = 16
  mini.height = 12
  const m = mini.getContext('2d')!
  // pico pelo percentil 90 (uma célula fora da curva não apaga o resto) e as de pouca ação quase transparentes:
  // assim aparece onde se concentrou, e não uma mancha uniforme
  const valores = celulas.map((cel) => cel[2]).sort((x, y) => x - y)
  const pico = valores[Math.floor(valores.length * 0.9)] || 1
  for (const [cx, cy, n] of celulas) {
    const t = Math.min(1, n / pico)
    m.fillStyle = `rgba(255, ${Math.round(225 - 175 * t)}, 60, ${Math.pow(t, 1.6).toFixed(2)})`
    // Na fonte, o y cresce para a esquerda de quem ataca (o lateral esquerdo fica no y alto): atacando para a direita, a
    // esquerda do time fica em cima, então o y alto vai para a linha de cima. Espelhado (visitante), o giro de 180° desfaz isso.
    m.fillRect(espelha ? 15 - cx : cx, espelha ? cy : 11 - cy, 1, 1)
  }
  ctx.save()
  ctx.beginPath()
  ctx.rect(x0, y0, largura, k.h)
  ctx.clip()
  ctx.imageSmoothingEnabled = true
  ctx.filter = 'blur(16px)'
  ctx.globalAlpha = 0.95
  ctx.drawImage(mini, x0, y0, largura, k.h)
  ctx.restore()
  campo(ctx, x0, y0, largura, false) // as linhas por cima da mancha
  return k
}

/**
 * 4º cartão: na janela, onde cada time finalizou (bolinha do tamanho da chance de gol, gol com contorno amarelo); embaixo, onde o
 * time do canal teve a bola (mapa de calor suavizado). A fonte entrega toda finalização atacando para a direita: a do rival é
 * espelhada para atacar para a esquerda. No mapa de calor o mandante ataca para a direita.
 */
async function cartaoDoMapa(a: AnalisePartida, mapa: MapaDaPartida, jogo: string, nome: string) {
  const p = a.partida
  const foco = p.visitanteId === TIME_DO_CANAL ? p.visitanteId : p.mandanteId
  const rivalId = foco === p.mandanteId ? p.visitanteId : p.mandanteId
  const nomeDe = (id: number) => (id === p.mandanteId ? p.mandante : p.visitante)
  const [corFoco, corRival] = coresDoJogo(nomeDe(foco), nomeDe(rivalId))
  const [c, ctx] = novaTela()
  moldura(ctx, jogo, 'Onde cada time finalizou')

  fonte(ctx, 26, 800)
  ctx.textBaseline = 'middle'
  ctx.fillStyle = corFoco
  ctx.fillText(`● ${nomeDe(foco)} ataca →`, JANELA.x + 40, JANELA.y + 45)
  ctx.fillStyle = corRival
  ctx.textAlign = 'right'
  ctx.fillText(`← ${nomeDe(rivalId)} ataca ●`, JANELA.x + JANELA.w - 40, JANELA.y + 45)
  ctx.textAlign = 'left'
  // campo um pouco menor que a janela: o resumo e a legenda cabem dentro dela (o recorte do "No campo" e o Short usam só a janela)
  const g = campo(ctx, JANELA.x + 60, JANELA.y + 75, JANELA.w - 120)
  // chances maiores primeiro, para a bolinha grande ficar por baixo e não esconder as outras
  for (const f of [...mapa.finalizacoes].sort((x, y) => y.xg - x.xg)) {
    const ehFoco = f.clubeId === foco
    ctx.beginPath()
    // cada time vem atacando para x = 105 e com o y alto à esquerda dele: o do canal ataca para a direita (esquerda em cima),
    // o rival gira 180° para atacar para a esquerda
    ctx.arc(g.px(ehFoco ? f.x : 105 - f.x), g.py(ehFoco ? 68 - f.y : f.y), 9 + Math.sqrt(f.xg) * 42, 0, Math.PI * 2)
    ctx.fillStyle = comAlfa(ehFoco ? corFoco : corRival, ehFoco ? 0.6 : 0.45)
    ctx.fill()
    if (f.gol) { ctx.lineWidth = 5; ctx.strokeStyle = '#ffd166'; ctx.stroke() }
  }
  const resumo = (fs: FinalizacaoNoMapa[]) =>
    `${fs.length} finalizações · ${fs.filter((f) => f.dentroDaArea).length} da área · ${fs.filter((f) => f.noAlvo).length} no alvo` +
      (fs.some((f) => f.bloqueada) ? ` · ${fs.filter((f) => f.bloqueada).length} travadas` : '')
  const yResumo = JANELA.y + 75 + g.h + 14
  fonte(ctx, 24, 700)
  ctx.textBaseline = 'top'
  ctx.fillStyle = corFoco
  ctx.fillText(resumo(mapa.finalizacoes.filter((f) => f.clubeId === foco)), JANELA.x + 40, yResumo)
  ctx.fillStyle = corRival
  ctx.textAlign = 'right'
  ctx.fillText(resumo(mapa.finalizacoes.filter((f) => f.clubeId === rivalId)), JANELA.x + JANELA.w - 40, yResumo)
  ctx.textAlign = 'left'
  fonte(ctx, 20, 600)
  ctx.fillStyle = COR.suave
  ctx.fillText(`Bolinha maior = chance mais clara · contorno amarelo = gol · dados: ${mapa.fonte}`, JANELA.x + 40, yResumo + 34)

  // Embaixo da janela: onde o time do canal teve a bola
  const calor = mapa.calor.find((t) => t.clubeId === foco)
  if (calor && calor.celulas.length > 0) {
    fonte(ctx, 44, 800)
    ctx.textAlign = 'center'
    ctx.fillStyle = COR.texto
    ctx.fillText(`Onde o ${nomeDe(foco)} teve a bola`, L / 2, JANELA.y + JANELA.h + 30)
    ctx.textAlign = 'left'
    const largura = 860, x0 = (L - largura) / 2, y0 = JANELA.y + JANELA.h + 95
    const k = mancha(ctx, x0, y0, largura, calor.celulas, foco !== p.mandanteId)
    fonte(ctx, 22, 600)
    ctx.fillStyle = COR.suave
    ctx.textAlign = 'center'
    ctx.fillText(`${calor.acoes} ações com a bola · ataca para a direita →`, L / 2, y0 + k.h + 16)
    ctx.textAlign = 'left'
  }
  await baixar(c, `${nome}-4-mapa`)
}

/**
 * Cartão do atleta (item 10 do backlog): cada número por 90 min (ou %), a barra do percentil no setor e a posição no ranking
 * ("3º de 41") contra os do mesmo setor na liga com 450+ min. Usa a janela e o espaço abaixo dela (cartão inteiro, sem rosto).
 */
export async function cartaoDoAtleta(c: CartaoDoAtleta) {
  await prontoParaDesenhar()
  const a = c.resumo
  const cor = coresDoClube(a.clube).destaque
  const [tela, ctx] = novaTela()
  moldura(ctx, `${a.clube} · ${c.competicao} ${a.temporada}`, a.nome, 64)
  // a janela cresce até perto da marca do rodapé
  const x0 = JANELA.x, y0 = JANELA.y, w = JANELA.w, h = A - 200 - JANELA.y
  caixa(ctx, x0, y0, w, h, 32, COR.painel)
  caixa(ctx, x0, y0, 14, h, 7, cor)

  // cabeçalho: função, minutos e a nota com a posição no setor
  ctx.textBaseline = 'top'
  fonte(ctx, 30, 800); ctx.fillStyle = COR.texto
  ctx.fillText([a.funcao, `${a.idade} anos`].filter(Boolean).join(' · '), x0 + 50, y0 + 34)
  fonte(ctx, 24, 600); ctx.fillStyle = COR.suave
  ctx.fillText(`${a.jogos} jogos · ${a.minutos} min · ${a.gols} gols · ${a.assistencias} assist.`, x0 + 50, y0 + 78)
  ctx.fillText(`Por 90 min · comparado com ${c.comparados} ${c.comparacao} com 450+ min`, x0 + 50, y0 + 114)
  if (c.outrasCompeticoes?.length) { fonte(ctx, 22, 700); ctx.fillStyle = cor; ctx.fillText(`Também: ${c.outrasCompeticoes.join(' · ')}`, x0 + 50, y0 + 150, w - 240) }
  if (c.nota != null) {
    ctx.beginPath(); ctx.arc(x0 + w - 100, y0 + 88, 62, 0, Math.PI * 2); ctx.fillStyle = corDaNota(c.nota); ctx.fill()
    ctx.lineWidth = 6; ctx.strokeStyle = cor; ctx.stroke()
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
    fonte(ctx, 60, 900); ctx.fillStyle = '#fff'; ctx.fillText(`${Math.round(c.nota)}`, x0 + w - 100, y0 + 84)
    if (c.posicaoNaNota) { fonte(ctx, 22, 800); ctx.fillStyle = COR.suave; ctx.fillText(`${c.posicaoNaNota}º de ${c.comparados}`, x0 + w - 100, y0 + 172) }
    ctx.textAlign = 'left'
  }

  const itens = c.blocos.reduce((n, b) => n + b.itens.length, 0)
  const disponivel = h - 230 - 60
  const passo = Math.min(56, (disponivel - c.blocos.length * 58) / itens)
  let y = y0 + 210
  const colValor = x0 + 470, barraX = x0 + 590, barraW = 230, colRank = x0 + w - 40
  for (const b of c.blocos) {
    fonte(ctx, 26, 900); ctx.fillStyle = cor; ctx.textBaseline = 'middle'
    ctx.fillText(b.nome.toUpperCase(), x0 + 50, y + 22)
    ctx.fillStyle = COR.linha; ctx.fillRect(x0 + 50 + ctx.measureText(b.nome.toUpperCase()).width + 18, y + 22, w - 140 - ctx.measureText(b.nome.toUpperCase()).width, 2)
    y += 58
    for (const i of b.itens) {
      const meio = y + passo / 2
      fonte(ctx, 27, 700); ctx.fillStyle = COR.texto; ctx.textAlign = 'left'
      ctx.fillText(i.nome, x0 + 50, meio)
      fonte(ctx, 28, 900); ctx.textAlign = 'right'
      ctx.fillText(i.valor == null ? '–' : i.porcentagem ? `${Math.round(i.valor)}%` : i.valor.toFixed(i.valor >= 10 ? 1 : 2).replace('.', ','), colValor + 80, meio)
      caixa(ctx, barraX, meio - 9, barraW, 18, 9, COR.linha)
      if (i.percentil != null) caixa(ctx, barraX, meio - 9, Math.max(18, (barraW * i.percentil) / 100), 18, 9, corDaNota(i.percentil))
      fonte(ctx, 24, 800); ctx.fillStyle = i.posicao != null && i.posicao <= 3 ? '#ffd166' : COR.suave
      ctx.fillText(i.posicao != null ? `${i.posicao}º de ${i.total}` : '', colRank, meio)
      ctx.textAlign = 'left'
      y += passo
    }
    y += 6
  }
  fonte(ctx, 20, 600); ctx.fillStyle = COR.suave; ctx.textBaseline = 'top'
  ctx.fillText(`Barra = percentil ${c.comparacao === 'jogadores de linha' ? 'entre os jogadores de linha' : 'no setor'}: azul elite · verde bom · amarelo regular · laranja abaixo`, x0 + 50, y0 + h - 44)
  await baixar(tela, `cartao-${nomeDeArquivo(a.nome)}`)
}

/**
 * Os atributos do raio-x: cada um junta números do cartão (percentil no setor) numa barra só, como "PAS 84". Só entra o atributo
 * que tem algum número com percentil; o goleiro fica com DEF (defesas) e PAS. Ordem fixa: do ataque para a defesa.
 */
const ATRIBUTOS: { sigla: string; nome: string; chaves: string[] }[] = [
  { sigla: 'FIN', nome: 'Finalização', chaves: ['gols90', 'finalizacoesNoAlvo90', 'aproveitamentoFinalizacoes', 'xg90', 'toquesNaArea90'] },
  { sigla: 'DRI', nome: 'Drible', chaves: ['dribles90', 'aproveitamentoDribles', 'conducoesProgressivas90'] },
  { sigla: 'CRI', nome: 'Criação', chaves: ['passesDecisivos90', 'assistencias90', 'xa90', 'chancesCriadas90'] },
  { sigla: 'PAS', nome: 'Passe', chaves: ['passes90', 'precisaoPasses', 'passesProgressivos90', 'passesTercoFinal90'] },
  { sigla: 'DEF', nome: 'Defesa', chaves: ['desarmes90', 'interceptacoes90', 'bloqueios90', 'recuperacoes90', 'cortes90', 'defesas90', 'golsSofridos90'] },
  { sigla: 'DUE', nome: 'Duelos', chaves: ['duelosGanhos90', 'aproveitamentoDuelos', 'aereosGanhos90', 'faltasSofridas90'] },
]
/** Goleiro: só o que mede goleiro (o passe decisivo e a assistência dele são raros e inflariam uma "criação"). */
const ATRIBUTOS_GOLEIRO: typeof ATRIBUTOS = [
  { sigla: 'DEF', nome: 'Defesas', chaves: ['defesas90', 'golsSofridos90'] },
  { sigla: 'PAS', nome: 'Passe', chaves: ['passes90', 'precisaoPasses'] },
]
/** Os números que entram nos pontos fortes e no ponto de atenção (disciplina fica de fora: falta e cartão não são "ponto forte"). */
function itensDoRaioX(c: CartaoDoAtleta) {
  const itens = c.blocos.flatMap((b) => b.itens)
  return c.resumo.setor === 'Goleiro'
    ? itens.filter((i) => ATRIBUTOS_GOLEIRO.some((a) => a.chaves.includes(i.chave)))
    : itens.filter((i) => i.chave !== 'faltasCometidas90' && i.chave !== 'cartoes90')
}

/** Média dos percentis de cada atributo (0 a 100). Público para a página de teste. */
export function atributosDoRaioX(c: CartaoDoAtleta, campo: 'percentil' | 'percentilSerieA' = 'percentil') {
  const itens = itensDoRaioX(c)
  return (c.resumo.setor === 'Goleiro' ? ATRIBUTOS_GOLEIRO : ATRIBUTOS).map((a) => {
    const ps = itens.filter((i) => a.chaves.includes(i.chave) && i[campo] != null).map((i) => i[campo]!)
    return { ...a, valor: ps.length ? Math.round(ps.reduce((s, p) => s + p, 0) / ps.length) : null }
  }).filter((a): a is typeof a & { valor: number } => a.valor != null)
}

const iniciais = (nome: string) => nome.split(/\s+/).filter((p) => p.length > 2 || /^[A-ZÀ-Ú]/.test(p)).slice(0, 2).map((p) => p[0].toUpperCase()).join('')

/**
 * Raio-x do atleta (estilo de "card de jogador", referência do item 26): o cabeçalho com as iniciais nas cores do clube e a nota,
 * as barras de atributo (dourado = o ponto mais forte), onde ele joga (posição na escalação, jogo a jogo), quem joga parecido
 * (% de semelhança) e os pontos fortes com o ranking no setor. Sem foto: o canal grava com escudos e cores (item 12).
 */
export async function cartaoRaioX(c: CartaoDoAtleta, posicoes: DetalheAtleta['posicoes'], parecidos: Parecidos | null) {
  await prontoParaDesenhar()
  const a = c.resumo
  const cor = coresDoClube(a.clube).destaque
  const [tela, ctx] = novaTela()
  moldura(ctx, `Raio-X · ${c.competicao} ${a.temporada}`, a.nome, 64)
  const x0 = JANELA.x, y0 = JANELA.y, w = JANELA.w, h = A - 200 - JANELA.y
  caixa(ctx, x0, y0, w, h, 32, COR.painel)

  // cabeçalho: iniciais no círculo do clube, função e clube, os números da temporada e a nota com a posição no setor
  ctx.beginPath(); ctx.arc(x0 + 110, y0 + 110, 70, 0, Math.PI * 2); ctx.fillStyle = comAlfa(cor, 0.25); ctx.fill()
  ctx.lineWidth = 6; ctx.strokeStyle = cor; ctx.stroke()
  ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
  fonte(ctx, 52, 900); ctx.fillStyle = COR.texto; ctx.fillText(iniciais(a.nome), x0 + 110, y0 + 112)
  ctx.textAlign = 'left'; ctx.textBaseline = 'top'
  const xt = x0 + 210, wt = w - 210 - 200
  fonte(ctx, 32, 800); ctx.fillStyle = COR.texto
  ctx.fillText([a.funcao ?? a.setor, `${a.idade} anos`].filter(Boolean).join(' · '), xt, y0 + 44, wt)
  fonte(ctx, 26, 800); ctx.fillStyle = cor
  ctx.fillText(a.clube, xt, y0 + 92, wt)
  fonte(ctx, 23, 600); ctx.fillStyle = COR.suave
  const n = (q: number, um: string, varios: string) => `${q} ${q === 1 ? um : varios}`
  ctx.fillText(`${n(a.jogos, 'jogo', 'jogos')} · ${a.minutos} min · ${n(a.gols, 'gol', 'gols')} · ${a.assistencias} assist.`, xt, y0 + 136, wt)
  if (c.nota != null) {
    const bx = x0 + w - 105, by = y0 + 100
    caixa(ctx, bx - 78, by - 78, 156, 156, 28, COR.destaque)
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
    fonte(ctx, 76, 900); ctx.fillStyle = COR.fundo; ctx.fillText(`${Math.round(c.nota)}`, bx, by - 10)
    fonte(ctx, 20, 900); ctx.fillText('NOTA', bx, by + 48)
    if (c.posicaoNaNota) { fonte(ctx, 21, 800); ctx.fillStyle = COR.suave; ctx.fillText(`${c.posicaoNaNota}º de ${c.comparados} ${c.comparacao}`, bx - 20, by + 104) }
    ctx.textAlign = 'left'
  }

  const titulo = (texto: string, x: number, y: number, largura: number, extra?: string) => {
    ctx.textAlign = 'left'; ctx.textBaseline = 'middle'
    fonte(ctx, 26, 900); ctx.fillStyle = COR.destaque
    ctx.fillText(texto, x, y)
    let fim = x + ctx.measureText(texto).width + 16
    if (extra) { fonte(ctx, 19, 600); ctx.fillStyle = COR.suave; ctx.fillText(extra, fim, y + 1); fim += ctx.measureText(extra).width + 16 }
    if (fim < x + largura) { ctx.fillStyle = COR.linha; ctx.fillRect(fim, y, x + largura - fim, 2) }
  }

  // atributos: barras em pé com o número em cima; o mais forte em dourado
  const atrib = atributosDoRaioX(c)
  titulo('ATRIBUTOS', x0 + 50, y0 + 250, w - 100, `nível entre os ${c.comparacao} da liga (0 a 100)`)
  if (atrib.length > 0) {
    const maior = Math.max(...atrib.map((t) => t.valor))
    const passo = (w - 100) / atrib.length, bw = Math.min(96, passo - 40)
    const topo = y0 + 330, alto = 220
    atrib.forEach((t, i) => {
      const cx = x0 + 50 + passo * i + passo / 2
      const forte = t.valor === maior
      const corBarra = forte ? COR.destaque : '#e6e6e6'
      caixa(ctx, cx - bw / 2, topo, bw, alto, 14, COR.faixa)
      const hb = Math.max(14, (alto * t.valor) / 100)
      caixa(ctx, cx - bw / 2, topo + alto - hb, bw, hb, 14, comAlfa(corBarra, forte ? 1 : 0.85))
      ctx.textAlign = 'center'; ctx.textBaseline = 'bottom'
      fonte(ctx, 44, 900); ctx.fillStyle = forte ? COR.destaque : COR.texto
      ctx.fillText(`${t.valor}`, cx, topo - 6)
      ctx.textBaseline = 'top'
      fonte(ctx, 28, 900); ctx.fillStyle = forte ? COR.destaque : COR.texto
      ctx.fillText(t.sigla, cx, topo + alto + 16)
      fonte(ctx, 18, 600); ctx.fillStyle = COR.suave
      ctx.fillText(t.nome, cx, topo + alto + 50)
    })
  }

  // onde joga: as posições em que começou os jogos (escalação), em brilho dourado; ataca para a direita
  const yc = y0 + 680
  const lista = (parecidos?.parecidos ?? []).slice(0, 4)
  const fw = 520, fx = lista.length ? x0 + 50 : x0 + (w - fw) / 2
  titulo('ONDE JOGA', x0 + 50, yc, lista.length ? fw : w - 100, 'posição na escalação')
  const k = campo(ctx, fx, yc + 40, fw)
  if (posicoes.length > 0) {
    const max = Math.max(...posicoes.map((p) => p.jogos))
    ctx.save()
    ctx.beginPath(); ctx.rect(fx, yc + 40, fw, k.h); ctx.clip()
    for (const p of [...posicoes].sort((u, v) => u.jogos - v.jogos)) {
      // campo em pé (x de 0 a 100 da esquerda para a direita do time, y de 0 a 100 até o ataque) deitado para atacar à direita
      const px = k.px((p.y / 100) * 105), py = k.py((p.x / 100) * 68)
      const t = p.jogos / max, r = 34 + 46 * Math.sqrt(t)
      const g = ctx.createRadialGradient(px, py, 0, px, py, r)
      g.addColorStop(0, comAlfa(COR.destaque, 0.35 + 0.6 * t))
      g.addColorStop(1, comAlfa(COR.destaque, 0))
      ctx.fillStyle = g
      ctx.beginPath(); ctx.arc(px, py, r, 0, Math.PI * 2); ctx.fill()
    }
    ctx.restore()
    campo(ctx, fx, yc + 40, fw, false)
  }
  fonte(ctx, 18, 600); ctx.fillStyle = COR.suave; ctx.textAlign = 'right'; ctx.textBaseline = 'top'
  ctx.fillText('ataca →', fx + fw, yc + 46 + k.h)

  // quem joga parecido
  const xp = x0 + 610, wp = w - 610 - 50
  if (lista.length) titulo('PARECIDOS', xp, yc, wp)
  lista.forEach((p, i) => {
    const y = yc + 44 + i * 84
    caixa(ctx, xp, y, wp, 74, 14, COR.faixa)
    caixa(ctx, xp, y, 8, 74, 4, coresDoClube(p.atleta.clube).destaque)
    ctx.textAlign = 'left'; ctx.textBaseline = 'top'
    // nome longo diminui a letra em vez de espremer
    let tam = 24
    do { fonte(ctx, tam, 800) } while (ctx.measureText(p.atleta.nome).width > wp - 130 && --tam > 17)
    ctx.fillStyle = COR.texto
    ctx.fillText(p.atleta.nome, xp + 22, y + 10 + (24 - tam) / 2, wp - 130)
    fonte(ctx, 18, 600); ctx.fillStyle = COR.suave
    ctx.fillText(`${p.atleta.clube} · ${p.atleta.idade} anos`, xp + 22, y + 44, wp - 130)
    ctx.textAlign = 'right'; ctx.textBaseline = 'middle'
    fonte(ctx, 32, 900); ctx.fillStyle = COR.destaque
    ctx.fillText(`${Math.round(p.semelhanca)}%`, xp + wp - 16, y + 38)
  })

  // pontos fortes: os 3 números de maior percentil (com o ranking no setor) e o de menor, como ponto de atenção
  const yf = yc + 90 + k.h
  titulo('PONTOS FORTES', x0 + 50, yf, w - 100)
  const itens = itensDoRaioX(c).filter((i) => i.percentil != null && i.valor != null)
  // ponto forte é o que está na metade de cima do setor (sempre ao menos um, o melhor dele)
  const fortes = [...itens].sort((u, v) => v.percentil! - u.percentil!).filter((i, n) => n === 0 || i.percentil! >= 50).slice(0, 3)
  // o ponto de atenção só sai do que importa para a posição: os dois primeiros blocos do setor e o avançado (passe decisivo baixo
  // não é problema de zagueiro)
  const principais = new Set(c.blocos.filter((b, n) => n < 2 || b.nome.startsWith('Avançado')).flatMap((b) => b.itens.map((i) => i.chave)))
  const fraco = [...itens].sort((u, v) => u.percentil! - v.percentil!).find((i) => !fortes.includes(i) && i.percentil! < 40 && principais.has(i.chave))
  const fmt = (i: ItemDoCartao) => i.porcentagem ? `${Math.round(i.valor!)}%` : `${i.valor!.toFixed(i.valor! >= 10 ? 1 : 2).replace('.', ',')} por 90`
  const linha = (i: ItemDoCartao, y: number, atencao: boolean) => {
    ctx.textBaseline = 'middle'; ctx.textAlign = 'left'
    fonte(ctx, 27, 800); ctx.fillStyle = atencao ? '#ffb347' : COR.texto
    ctx.fillText(`${atencao ? '⚠ ' : ''}${i.nome}`, x0 + 50, y)
    fonte(ctx, 24, 600); ctx.fillStyle = COR.suave
    ctx.fillText(fmt(i), x0 + 520, y)
    ctx.textAlign = 'right'; fonte(ctx, 26, 900)
    ctx.fillStyle = atencao ? '#ffb347' : i.posicao != null && i.posicao <= 3 ? COR.destaque : COR.texto
    ctx.fillText(i.posicao != null ? `${i.posicao}º de ${i.total}` : '', x0 + w - 50, y)
  }
  fortes.forEach((i, n) => linha(i, yf + 48 + n * 46, false))
  if (fraco) linha(fraco, yf + 48 + fortes.length * 46, true)

  ctx.textAlign = 'left'; ctx.textBaseline = 'top'
  textoNaCaixa(ctx, `Por 90 min, contra ${c.comparados} ${c.comparacao} da liga com 450+ min. Dourado = o ponto mais forte · ⚠ = ponto de atenção.`,
    x0 + 50, y0 + h - 60, w - 100, 50, 19, 15, COR.suave, 600)
  await baixar(tela, `raio-x-${nomeDeArquivo(a.nome)}`)
}

/**
 * Cartão "Radar" (item 26): os 6 atributos do raio-x num radar grande, na liga dele e, se for de fora, o 2º polígono na régua da
 * Série A (tracejado). Sai junto com o Raio-X.
 */
export async function cartaoRadar(c: CartaoDoAtleta) {
  const liga = atributosDoRaioX(c)
  if (liga.length < 3) return
  await prontoParaDesenhar()
  const a = c.resumo
  const regua = c.regua ? atributosDoRaioX(c, 'percentilSerieA') : []
  const temRegua = regua.length === liga.length
  const [tela, ctx] = novaTela()
  moldura(ctx, `Radar · ${c.competicao} ${a.temporada}`, a.nome, 64)
  const x0 = JANELA.x, y0 = JANELA.y, w = JANELA.w, h = A - 200 - JANELA.y
  caixa(ctx, x0, y0, w, h, 32, COR.painel)
  ctx.textAlign = 'center'; ctx.textBaseline = 'top'
  fonte(ctx, 30, 800); ctx.fillStyle = coresDoClube(a.clube).destaque
  ctx.fillText([a.clube, a.funcao ?? a.setor, `${a.idade} anos`].filter(Boolean).join(' · '), L / 2, y0 + 44, w - 80)
  if (c.nota != null) { fonte(ctx, 26, 700); ctx.fillStyle = COR.suave; ctx.fillText(`nota ${Math.round(c.nota)} · ${a.minutos} min`, L / 2, y0 + 92) }

  const cx = L / 2, cy = y0 + 560, R = 330
  const ponto = (i: number, v: number) => {
    const ang = -Math.PI / 2 + (2 * Math.PI * i) / liga.length
    return [cx + (R * v / 100) * Math.cos(ang), cy + (R * v / 100) * Math.sin(ang)] as const
  }
  const poligono = (vals: number[]) => { ctx.beginPath(); vals.forEach((v, i) => { const [x, y] = ponto(i, Math.max(3, v)); if (i) ctx.lineTo(x, y); else ctx.moveTo(x, y) }); ctx.closePath() }
  for (const r of [25, 50, 75, 100]) {
    poligono(liga.map(() => r)); ctx.lineWidth = r === 50 ? 3 : 2; ctx.strokeStyle = r === 50 ? '#5a5a5a' : COR.linha
    ctx.setLineDash(r === 50 ? [10, 8] : []); ctx.stroke()
  }
  ctx.setLineDash([])
  liga.forEach((_, i) => { const [x, y] = ponto(i, 100); ctx.beginPath(); ctx.moveTo(cx, cy); ctx.lineTo(x, y); ctx.strokeStyle = COR.linha; ctx.lineWidth = 2; ctx.stroke() })
  poligono(liga.map((t) => t.valor)); ctx.fillStyle = comAlfa(COR.destaque, 0.28); ctx.fill(); ctx.lineWidth = 5; ctx.strokeStyle = COR.destaque; ctx.stroke()
  if (temRegua) { poligono(regua.map((t) => t.valor)); ctx.fillStyle = comAlfa('#5aa9ff', 0.14); ctx.fill(); ctx.setLineDash([14, 8]); ctx.strokeStyle = '#5aa9ff'; ctx.lineWidth = 4; ctx.stroke(); ctx.setLineDash([]) }
  const maior = Math.max(...liga.map((t) => t.valor))
  liga.forEach((t, i) => {
    const [x, y] = ponto(i, 122)
    ctx.textAlign = Math.abs(x - cx) < 10 ? 'center' : x > cx ? 'left' : 'right'; ctx.textBaseline = 'middle'
    const forte = t.valor === maior
    fonte(ctx, 34, 900); ctx.fillStyle = forte ? COR.destaque : COR.texto
    ctx.fillText(`${t.sigla} ${t.valor}`, x, y - 18)
    fonte(ctx, 20, 600); ctx.fillStyle = temRegua ? '#5aa9ff' : COR.suave
    ctx.fillText(temRegua ? `${t.nome} · ${regua[i].valor} na Série A` : t.nome, x, y + 18)
  })
  ctx.textAlign = 'left'; ctx.textBaseline = 'top'
  const legenda = temRegua
    ? `Dourado: nível entre os ${c.comparacao} da ${c.competicao} (0 a 100). Azul tracejado: o mesmo levado para a régua da Série A (liga ${c.regua!.deslocamento < 0 ? 'mais fraca' : 'mais forte'}). Linha tracejada = 50, o atleta mediano.`
    : `Nível entre os ${c.comparados} ${c.comparacao} da liga com 450+ min (0 a 100). Linha tracejada = 50, o atleta mediano. Dourado = o mais forte.`
  textoNaCaixa(ctx, legenda, x0 + 50, y0 + h - 110, w - 100, 90, 21, 16, COR.suave, 600)
  await baixar(tela, `radar-${nomeDeArquivo(a.nome)}`)
}

/**
 * Cartão "lado a lado" (item 23.4): o candidato (esquerda) x outro atleta (direita), com a nota na régua da Série A no topo e,
 * em cada linha, o número de cada um por 90 min (dourado = quem vence) e a barra do percentil no setor da liga dele.
 */
export async function cartaoLadoALado(c: LadoALado) {
  await prontoParaDesenhar()
  const [tela, ctx] = novaTela()
  moldura(ctx, 'Lado a lado · por 90 min', `${c.a.nome} x ${c.b.nome}`, 60)
  const x0 = JANELA.x, y0 = JANELA.y, w = JANELA.w, h = A - 200 - JANELA.y
  caixa(ctx, x0, y0, w, h, 32, COR.painel)
  const meio = L / 2
  const cores = [coresDoClube(c.a.clube).destaque, coresDoClube(c.b.clube).destaque]

  // cabeçalho de cada lado: nome, clube e liga, idade e minutos, a nota (na régua da Série A) e a situação, se saiu do clube
  const lados = [
    { r: c.a, nota: c.notaA, estimada: c.estimadaA, x: x0 + 40, alinha: 'left' as CanvasTextAlign, bola: x0 + w / 2 - 110 },
    { r: c.b, nota: c.notaB, estimada: c.estimadaB, x: x0 + w - 40, alinha: 'right' as CanvasTextAlign, bola: x0 + w / 2 + 110 },
  ]
  lados.forEach((s, i) => {
    caixa(ctx, i === 0 ? x0 : x0 + w - 14, y0 + 30, 14, 200, 7, cores[i])
    ctx.textAlign = s.alinha; ctx.textBaseline = 'top'
    const largura = w / 2 - 230
    fonte(ctx, 38, 900); ctx.fillStyle = COR.texto
    const nomes = linhas(ctx, s.r.nome, largura).slice(0, 2)
    nomes.forEach((n, k) => ctx.fillText(n, s.x, y0 + 34 + k * 44))
    let y = y0 + 34 + nomes.length * 44 + 6
    fonte(ctx, 22, 700); ctx.fillStyle = cores[i]
    for (const t of linhas(ctx, `${s.r.clube} · ${s.r.competicao}`, largura).slice(0, 2)) { ctx.fillText(t, s.x, y); y += 28 }
    fonte(ctx, 22, 600); ctx.fillStyle = COR.suave
    ctx.fillText(`${s.r.idade} anos · ${s.r.minutos} min · ${s.r.gols} gols`, s.x, y + 4)
    if (s.r.valorMercado != null) {
      fonte(ctx, 22, 800); ctx.fillStyle = COR.destaque
      const v = s.r.valorMercado
      const contrato = s.r.contratoAte ? ` · contrato até ${s.r.contratoAte.slice(0, 4)}` : ''
      ctx.fillText(`${v >= 1_000_000 ? `€ ${(v / 1_000_000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} mi` : `€ ${Math.round(v / 1000)} mil`}${contrato}`, s.x, y + 32)
      y += 28
    }
    if (s.r.situacao) { fonte(ctx, 19, 700); ctx.fillStyle = '#ffb347'; ctx.fillText(`⚠ ${s.r.situacao}`.slice(0, 48), s.x, y + 36) }
    if (s.nota != null) {
      ctx.beginPath(); ctx.arc(s.bola, y0 + 110, 62, 0, Math.PI * 2); ctx.fillStyle = corDaNota(s.nota); ctx.fill()
      ctx.lineWidth = 6; ctx.strokeStyle = cores[i]; ctx.stroke()
      ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
      fonte(ctx, 56, 900); ctx.fillStyle = '#fff'; ctx.fillText(`${s.estimada ? '≈' : ''}${Math.round(s.nota)}`, s.bola, y0 + 106)
      fonte(ctx, 19, 800); ctx.fillStyle = COR.suave; ctx.fillText('na Série A', s.bola, y0 + 192)
    }
  })

  // as linhas: rótulo no meio, número de cada lado e a barra do percentil crescendo para fora a partir do centro
  const topo = y0 + 300, rodape = 70
  const passo = Math.min(130, (h - (topo - y0) - rodape) / c.linhas.length)
  const barraMax = 300
  c.linhas.forEach((l, k) => {
    const y = topo + k * passo
    ctx.fillStyle = COR.linha; ctx.fillRect(x0 + 40, y - 12, w - 80, 2)
    fonte(ctx, 26, 800); ctx.fillStyle = COR.suave; ctx.textAlign = 'center'; ctx.textBaseline = 'top'
    ctx.fillText(l.nome, meio, y + 4)
    const fmt = (v: number | null) => v == null ? '–' : l.porcentagem ? `${Math.round(v)}%` : v.toFixed(v >= 10 ? 1 : 2).replace('.', ',')
    const yb = y + passo * 0.62
    ;([['a', l.valorA, l.percentilA, -1], ['b', l.valorB, l.percentilB, 1]] as const).forEach(([lado, valor, pct, dir]) => {
      const inicio = meio + dir * 20
      caixa(ctx, dir < 0 ? inicio - barraMax : inicio, yb - 10, barraMax, 20, 10, COR.linha)
      if (pct != null) { const bw = Math.max(20, (barraMax * pct) / 100); caixa(ctx, dir < 0 ? inicio - bw : inicio, yb - 10, bw, 20, 10, corDaNota(pct)) }
      fonte(ctx, 46, 900); ctx.textBaseline = 'middle'
      ctx.fillStyle = l.vence === lado ? COR.destaque : COR.texto
      ctx.textAlign = dir < 0 ? 'left' : 'right'
      ctx.fillText(fmt(valor), dir < 0 ? x0 + 40 : x0 + w - 40, yb)
    })
  })
  ctx.textAlign = 'left'; ctx.textBaseline = 'top'
  textoNaCaixa(ctx, `${c.explicacao} Dourado = quem leva a melhor.`,
    x0 + 40, y0 + h - rodape + 4, w - 80, rodape - 12, 19, 15, COR.suave, 600)
  await baixar(tela, `lado-a-lado-${nomeDeArquivo(c.a.nome)}-x-${nomeDeArquivo(c.b.nome)}`)
}

/**
 * Cartão do palpite (item 4): as três chances em barras grandes com as cores dos clubes e o placar mais provável. Depois do jogo,
 * o mesmo cartão com o resultado e o selo "acertou" ou "errou" (o vídeo de pós-jogo do palpite).
 */
export async function cartaoDoPalpite(x: Palpite) {
  await prontoParaDesenhar()
  const p = x.partida
  const [corM, corV] = coresDoJogo(p.mandante, p.visitante)
  const [tela, ctx] = novaTela()
  const depois = x.acertou != null
  moldura(ctx, [p.competicao, p.rodada?.replace('Regular Season - ', 'Rodada ')].filter(Boolean).join(' · '),
    depois ? `O modelo ${x.acertou ? 'acertou' : 'errou'}?` : `${p.mandante} x ${p.visitante}: quem ganha?`)
  const faixas = [
    { nome: p.mandante, valor: x.chanceMandante, cor: corM, chave: 'mandante' },
    { nome: 'Empate', valor: x.chanceEmpate, cor: '#8a8a8a', chave: 'empate' },
    { nome: p.visitante, valor: x.chanceVisitante, cor: corV, chave: 'visitante' },
  ]
  const x0 = JANELA.x + 50, w = JANELA.w - 100
  let y = JANELA.y + 60
  ctx.textBaseline = 'middle'
  for (const f of faixas) {
    const favorito = x.favorito === f.chave
    fonte(ctx, 40, favorito ? 900 : 700); ctx.fillStyle = COR.texto; ctx.textAlign = 'left'
    ctx.fillText(f.nome + (x.resultado === f.chave ? '  ⚽' : ''), x0, y)
    fonte(ctx, 64, 900); ctx.textAlign = 'right'; ctx.fillStyle = favorito ? f.cor : COR.suave
    ctx.fillText(`${Math.round(f.valor)}%`, x0 + w, y)
    caixa(ctx, x0, y + 42, w, 34, 17, COR.linha)
    caixa(ctx, x0, y + 42, Math.max(34, (w * f.valor) / 100), 34, 17, f.cor)
    y += 150
  }
  ctx.textAlign = 'center'
  fonte(ctx, 34, 700); ctx.fillStyle = COR.suave
  ctx.fillText(`Placar mais provável: ${x.placarProvavel} (${Math.round(x.chancePlacar)}%)${x.campoNeutro ? ' · campo neutro' : ''}`, L / 2, y + 10)
  if (depois && p.golsMandante != null) {
    fonte(ctx, 40, 900); ctx.fillStyle = x.acertou ? '#1db954' : '#f0563a'
    ctx.fillText(`${x.acertou ? '✅ Acertou' : '❌ Errou'}: ${p.mandante} ${p.golsMandante} x ${p.golsVisitante} ${p.visitante}`, L / 2, y + 80)
  }
  fonte(ctx, 22, 600); ctx.fillStyle = COR.suave; ctx.textAlign = 'left'
  ctx.fillText(`Modelo AlpaFlow: força tipo Elo pelos resultados da temporada, ${x.campoNeutro ? 'sem mando' : 'com mando de campo'}`, JANELA.x + 50, JANELA.y + JANELA.h - 40)
  await baixar(tela, `palpite-${nomeDeArquivo(`${p.mandante}-${p.visitante}`)}`)
}

/**
 * "Placar do modelo" (backlog item 15): quantos palpites do Galo o modelo acertou (resultado) e cravou (placar), com os últimos
 * jogos e, se vier, o próximo palpite. É o gancho do fim do pós-jogo: "se inscreve pra ver se ele acerta o próximo".
 */
export async function cartaoPlacarDoModelo(h: HistoricoDePalpites, proximo?: Palpite | null) {
  await prontoParaDesenhar()
  const [tela, ctx] = novaTela()
  const nome = (n: string, id: number) => (id === TIME_DO_CANAL ? 'Galo' : n)
  moldura(ctx, 'Placar do modelo', h.jogos ? `O modelo está em ${h.acertos} de ${h.jogos}` : 'O placar do modelo começa agora', 64)
  const x0 = JANELA.x + 50, w = JANELA.w - 100
  ctx.textBaseline = 'alphabetic'; ctx.textAlign = 'center'

  // o placar grande
  fonte(ctx, 150, 900); ctx.fillStyle = COR.destaque
  ctx.fillText(`${h.acertos}/${h.jogos}`, L / 2, JANELA.y + 170)
  fonte(ctx, 32, 700); ctx.fillStyle = COR.suave
  const pct = h.aproveitamento != null ? ` (${Math.round(h.aproveitamento)}%)` : ''
  ctx.fillText(`resultados certos${pct} · 🎯 ${h.acertosDePlacar} ${h.acertosDePlacar === 1 ? 'placar cravado' : 'placares cravados'}`, L / 2, JANELA.y + 225)

  // os últimos jogos
  let y = JANELA.y + 285
  for (const p of h.palpites.slice(0, 5)) {
    const j = p.partida
    caixa(ctx, x0, y, w, 62, 16, COR.faixa)
    ctx.textBaseline = 'middle'
    fonte(ctx, 24, 700); ctx.fillStyle = COR.suave; ctx.textAlign = 'left'
    ctx.fillText(new Date(j.data).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' }), x0 + 22, y + 31)
    fonte(ctx, 30, 800); ctx.fillStyle = COR.texto
    ctx.fillText(`${nome(j.mandante, j.mandanteId)} ${j.golsMandante} x ${j.golsVisitante} ${nome(j.visitante, j.visitanteId)}`, x0 + 120, y + 31)
    ctx.textAlign = 'right'
    ctx.fillText(`${p.acertouPlacar ? '🎯 ' : ''}${p.acertou ? '✅' : '❌'}`, x0 + w - 22, y + 31)
    y += 74
  }
  if (!h.palpites.length) {
    fonte(ctx, 30, 700); ctx.fillStyle = COR.suave; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
    ctx.fillText('Ainda não há jogo encerrado com palpite guardado.', L / 2, y + 40)
  }

  // o próximo palpite
  if (proximo && proximo.acertou == null) {
    const j = proximo.partida
    const fav = proximo.favorito === 'mandante' ? nome(j.mandante, j.mandanteId) : proximo.favorito === 'visitante' ? nome(j.visitante, j.visitanteId) : 'Empate'
    const chance = proximo.favorito === 'mandante' ? proximo.chanceMandante : proximo.favorito === 'visitante' ? proximo.chanceVisitante : proximo.chanceEmpate
    const yp = JANELA.y + JANELA.h - 70
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
    fonte(ctx, 30, 800); ctx.fillStyle = COR.texto
    ctx.fillText(`Próximo: ${nome(j.mandante, j.mandanteId)} x ${nome(j.visitante, j.visitanteId)}`, L / 2, yp - 22)
    fonte(ctx, 28, 700); ctx.fillStyle = COR.destaque
    ctx.fillText(`o modelo diz ${fav} (${Math.round(chance)}%) · placar ${proximo.placarProvavel}`, L / 2, yp + 22)
  }
  ctx.textAlign = 'left'
  await baixar(tela, `placar-do-modelo-${h.acertos}-de-${h.jogos}`)
}

// ---------- Estilo do time na liga (backlog item 18): o ranking de cada métrica de time da PitchAPI ----------

/** A métrica mais na ponta do ranking (1º ou último), para o título: "o 2º time que mais perde a bola no próprio campo". */
function maisNaPonta(e: EstiloNaLiga) {
  return [...e.metricas].sort((x, y) => Math.min(x.posicao, x.total - x.posicao + 1) - Math.min(y.posicao, y.total - y.posicao + 1))[0]
}

const naPonta = (m: { posicao: number; total: number }) => m.posicao <= 3 || m.posicao > m.total - 3

/**
 * Cartão "como joga, na liga" (item 18): cada métrica de time com a posição no ranking da liga ("2º de 20"), o número por jogo e a
 * média da liga. Com um time só, o título é a métrica mais na ponta; com dois (pré-jogo), as posições de cada um lado a lado.
 * Dourado = entre os 3 de cima ou de baixo, que é onde está a frase de vídeo.
 */
export async function cartaoEstiloNaLiga(a: EstiloNaLiga, b?: EstiloNaLiga | null) {
  await prontoParaDesenhar()
  const nome = (e: EstiloNaLiga) => (e.clubeId === TIME_DO_CANAL ? 'Galo' : e.time)
  const [tela, ctx] = novaTela()
  const fmt = (v: number) => v.toLocaleString('pt-BR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })
  const x0 = JANELA.x, y0 = JANELA.y, w = JANELA.w, h = A - 200 - JANELA.y
  const rodape = 60

  if (!b) {
    const topo = maisNaPonta(a)
    moldura(ctx, `Como joga · ${a.competicao} ${a.temporada}`, `${nome(a)}: ${topo.frase}`, 56)
    caixa(ctx, x0, y0, w, h, 32, COR.painel)
    caixa(ctx, x0, y0, 14, h, 7, coresDoClube(a.time).destaque)
    const passo = (h - 40 - rodape) / a.metricas.length
    a.metricas.forEach((m, k) => {
      const y = y0 + 30 + k * passo, meio = y + passo / 2
      const ponta = naPonta(m)
      if (k) { ctx.fillStyle = COR.linha; ctx.fillRect(x0 + 40, y, w - 80, 2) }
      ctx.textBaseline = 'middle'; ctx.textAlign = 'right'
      fonte(ctx, 54, 900); ctx.fillStyle = ponta ? COR.destaque : COR.texto
      ctx.fillText(`${m.posicao}º`, x0 + 170, meio - 6)
      fonte(ctx, 18, 700); ctx.fillStyle = COR.suave
      ctx.fillText(`de ${m.total}`, x0 + 170, meio + 30)
      ctx.textAlign = 'left'
      fonte(ctx, 28, 800); ctx.fillStyle = COR.texto
      ctx.fillText(m.nome.replace(/ \(.*\)$/, ''), x0 + 200, meio - (ponta ? 20 : 0), 560)
      if (ponta) { fonte(ctx, 22, 700); ctx.fillStyle = COR.destaque; ctx.fillText(m.frase, x0 + 200, meio + 20, 560) }
      ctx.textAlign = 'right'
      fonte(ctx, 40, 900); ctx.fillStyle = COR.texto
      ctx.fillText(fmt(m.valor), x0 + w - 40, meio - 12)
      fonte(ctx, 19, 700); ctx.fillStyle = COR.suave
      ctx.fillText(`média ${fmt(m.mediaDaLiga)}`, x0 + w - 40, meio + 24)
    })
    ctx.textAlign = 'left'; ctx.textBaseline = 'top'
    fonte(ctx, 19, 600); ctx.fillStyle = COR.suave
    ctx.fillText(`Por jogo, em ${a.jogos} jogos · 1º = quem mais faz · dourado = 3 de cima ou de baixo · fonte: ${a.fonte}`, x0 + 40, y0 + h - rodape + 14, w - 80)
    await baixar(tela, `estilo-${nomeDeArquivo(nome(a))}-${a.temporada}`)
    return
  }

  // dois times: rótulo no meio e a posição de cada um nos lados, com a cor do clube
  const cores = [coresDoClube(a.time).destaque, coresDoClube(b.time).destaque]
  moldura(ctx, `Como joga cada um · ${a.competicao} ${a.temporada}`, `${nome(a)} x ${nome(b)}`, 64)
  caixa(ctx, x0, y0, w, h, 32, COR.painel)
  const lados = [a, b]
  lados.forEach((e, i) => {
    ctx.textBaseline = 'top'; ctx.textAlign = i ? 'right' : 'left'
    caixa(ctx, i ? x0 + w - 14 : x0, y0 + 26, 14, 70, 7, cores[i])
    fonte(ctx, 40, 900); ctx.fillStyle = COR.texto
    ctx.fillText(nome(e), i ? x0 + w - 40 : x0 + 40, y0 + 30, w / 2 - 60)
    fonte(ctx, 20, 700); ctx.fillStyle = COR.suave
    ctx.fillText(`${e.jogos} jogos`, i ? x0 + w - 40 : x0 + 40, y0 + 80)
  })
  const chaves = a.metricas.map((m) => m.chave).filter((c) => b.metricas.some((m) => m.chave === c))
  const topo = y0 + 130
  const passo = (h - (topo - y0) - rodape) / chaves.length
  chaves.forEach((c, k) => {
    const ma = a.metricas.find((m) => m.chave === c)!, mb = b.metricas.find((m) => m.chave === c)!
    const y = topo + k * passo, meio = y + passo / 2
    ctx.fillStyle = COR.linha; ctx.fillRect(x0 + 40, y, w - 80, 2)
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
    fonte(ctx, 24, 800); ctx.fillStyle = COR.suave
    const rot = linhas(ctx, ma.nome.replace(/ \(.*\)$/, ''), 440).slice(0, 2)
    rot.forEach((l, i) => ctx.fillText(l, L / 2, meio + (i - (rot.length - 1) / 2) * 30))
    ;([[ma, 0], [mb, 1]] as const).forEach(([m, i]) => {
      ctx.textAlign = i ? 'right' : 'left'
      const xx = i ? x0 + w - 40 : x0 + 40
      fonte(ctx, 52, 900); ctx.fillStyle = naPonta(m) ? COR.destaque : COR.texto
      ctx.fillText(`${m.posicao}º`, xx, meio - 10)
      fonte(ctx, 18, 700); ctx.fillStyle = COR.suave
      ctx.fillText(`${fmt(m.valor)} por jogo`, xx, meio + 28)
    })
  })
  ctx.textAlign = 'left'; ctx.textBaseline = 'top'
  fonte(ctx, 19, 600); ctx.fillStyle = COR.suave
  ctx.fillText(`Posição entre os ${a.metricas[0]?.total ?? 20} times · 1º = quem mais faz · dourado = 3 de cima ou de baixo · fonte: ${a.fonte}`, x0 + 40, y0 + h - rodape + 14, w - 80)
  await baixar(tela, `estilo-${nomeDeArquivo(nome(a))}-x-${nomeDeArquivo(nome(b))}`)
}

// ---------- Time x time nos números do ano (backlog item 20) ----------

/**
 * Cartão "time x time": os dois times da mesma liga lado a lado (posição, pontos, campanha, gols, xG e o melhor jogador pela nota),
 * com o número de quem leva a melhor em dourado, e embaixo os clássicos do ano com o placar. Vai junto com o cartão
 * "como joga cada um" (estilo na liga) quando os dois times têm métricas.
 */
export async function cartaoTimeXTime(x: TimeXTime) {
  await prontoParaDesenhar()
  const { a, b } = x
  const nome = (t: { id: number; nome: string }) => (t.id === TIME_DO_CANAL ? 'Galo' : t.nome)
  const nomeDoClube = (id: number, n: string) => (id === TIME_DO_CANAL ? 'Galo' : n)
  const [tela, ctx] = novaTela()
  moldura(ctx, `Nos números · ${a.time.competicao} ${a.time.temporada}`, `${nome(a.time)} x ${nome(b.time)}`, 64)
  const x0 = JANELA.x, y0 = JANELA.y, w = JANELA.w, h = A - 200 - JANELA.y
  caixa(ctx, x0, y0, w, h, 32, COR.painel)
  const cores = [coresDoClube(a.time.nome).destaque, coresDoClube(b.time.nome).destaque]

  // cabeçalho: nome e "jogos" de cada lado, com a faixa da cor do clube
  ;[a, b].forEach((s, i) => {
    ctx.textBaseline = 'top'; ctx.textAlign = i ? 'right' : 'left'
    caixa(ctx, i ? x0 + w - 14 : x0, y0 + 26, 14, 70, 7, cores[i])
    fonte(ctx, 44, 900); ctx.fillStyle = COR.texto
    ctx.fillText(nome(s.time), i ? x0 + w - 40 : x0 + 40, y0 + 28, w / 2 - 60)
    fonte(ctx, 20, 700); ctx.fillStyle = COR.suave
    ctx.fillText(`${s.time.jogos} jogos na liga`, i ? x0 + w - 40 : x0 + 40, y0 + 82)
  })

  const dec = (v: number) => v.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
  // cada linha: rótulo, texto de cada lado e o número que decide quem vence (menor = melhor quando `menor`)
  type Linha = { rotulo: string; ta: string; tb: string; va: number | null; vb: number | null; menor?: boolean; sub?: [string, string] }
  const ls: Linha[] = [
    ...(a.time.posicao && b.time.posicao ? [{ rotulo: 'Posição', ta: `${a.time.posicao}º`, tb: `${b.time.posicao}º`, va: a.time.posicao, vb: b.time.posicao, menor: true }] : []),
    { rotulo: 'Pontos', ta: `${a.time.pontos}`, tb: `${b.time.pontos}`, va: a.time.pontos, vb: b.time.pontos },
    { rotulo: 'Campanha', ta: `${a.time.vitorias}V ${a.time.empates}E ${a.time.derrotas}D`, tb: `${b.time.vitorias}V ${b.time.empates}E ${b.time.derrotas}D`, va: a.time.vitorias, vb: b.time.vitorias },
    { rotulo: 'Gols marcados', ta: `${a.time.golsPro}`, tb: `${b.time.golsPro}`, va: a.time.golsPro, vb: b.time.golsPro },
    { rotulo: 'Gols sofridos', ta: `${a.time.golsContra}`, tb: `${b.time.golsContra}`, va: a.time.golsContra, vb: b.time.golsContra, menor: true },
    ...(a.xgPorJogo != null && b.xgPorJogo != null ? [
      { rotulo: 'xG por jogo', ta: dec(a.xgPorJogo), tb: dec(b.xgPorJogo), va: a.xgPorJogo, vb: b.xgPorJogo },
      { rotulo: 'xG sofrido por jogo', ta: dec(a.xgSofridoPorJogo!), tb: dec(b.xgSofridoPorJogo!), va: a.xgSofridoPorJogo, vb: b.xgSofridoPorJogo, menor: true },
    ] : []),
    ...(a.melhor?.nota != null && b.melhor?.nota != null ? [{
      rotulo: 'Melhor pela nota da IA', ta: `${Math.round(a.melhor.nota)}`, tb: `${Math.round(b.melhor.nota)}`, va: a.melhor.nota, vb: b.melhor.nota,
      sub: [a.melhor.nome, b.melhor.nome] as [string, string],
    }] : []),
  ]

  const jogos = x.confrontos.slice(-4)
  const rodape = 60
  const blocoJogos = jogos.length ? 76 + jogos.length * 60 : 0
  const topo = y0 + 130
  const passo = Math.min(130, (h - (topo - y0) - rodape - blocoJogos) / ls.length)
  ls.forEach((l, k) => {
    const y = topo + k * passo, meio = y + passo / 2
    ctx.fillStyle = COR.linha; ctx.fillRect(x0 + 40, y, w - 80, 2)
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
    fonte(ctx, 26, 800); ctx.fillStyle = COR.suave
    ctx.fillText(l.rotulo, L / 2, meio, 360)
    const vence = l.va == null || l.vb == null || l.va === l.vb ? null : (l.menor ? l.va < l.vb : l.va > l.vb) ? 0 : 1
    ;[l.ta, l.tb].forEach((t, i) => {
      ctx.textAlign = i ? 'right' : 'left'
      const xx = i ? x0 + w - 40 : x0 + 40
      fonte(ctx, t.length > 6 ? 40 : 54, 900); ctx.fillStyle = vence === i ? COR.destaque : COR.texto
      ctx.fillText(t, xx, meio - (l.sub ? 16 : 0), 250)
      if (l.sub) { fonte(ctx, 22, 700); ctx.fillStyle = COR.suave; ctx.fillText(l.sub[i], xx, meio + 30, 250) }
    })
  })

  // os clássicos do ano, do mais antigo ao mais recente (no máximo os 4 últimos), com o saldo de todos no título
  if (jogos.length) {
    let y = topo + ls.length * passo
    ctx.fillStyle = COR.linha; ctx.fillRect(x0 + 40, y, w - 80, 2)
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle'
    const venceu = (id: number) => x.confrontos.filter((p) => p.golsMandante != null && p.golsVisitante != null && p.golsMandante !== p.golsVisitante
      && (p.golsMandante > p.golsVisitante ? p.mandanteId : p.visitanteId) === id).length
    const va = venceu(a.time.id), vb = venceu(b.time.id), em = x.confrontos.length - va - vb
    const saldo = `${nome(a.time)} ${va} · ${em} ${em === 1 ? 'empate' : 'empates'} · ${nome(b.time)} ${vb}`
    fonte(ctx, 26, 800); ctx.fillStyle = COR.destaque
    ctx.fillText(`${x.confrontos.length === 1 ? 'O clássico' : 'Os clássicos'} de ${a.time.temporada}: ${saldo}`, L / 2, y + 42, w - 80)
    y += 76
    for (const p of jogos) {
      const d = new Date(p.data)
      const data = `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}`
      caixa(ctx, x0 + 40, y, w - 80, 50, 25, COR.faixa)
      fonte(ctx, 22, 700); ctx.fillStyle = COR.suave; ctx.textAlign = 'left'
      ctx.fillText(`${data} · ${p.competicao}`, x0 + 64, y + 25, 320)
      fonte(ctx, 28, 900); ctx.fillStyle = COR.texto; ctx.textAlign = 'right'
      ctx.fillText(`${nomeDoClube(p.mandanteId, p.mandante)} ${p.golsMandante ?? '-'} x ${p.golsVisitante ?? '-'} ${nomeDoClube(p.visitanteId, p.visitante)}`, x0 + w - 64, y + 25, w - 440)
      y += 60
    }
  }

  ctx.textAlign = 'left'; ctx.textBaseline = 'top'
  fonte(ctx, 19, 600); ctx.fillStyle = COR.suave
  const xg = a.jogosComXg ? ` · xG: PitchAPI` : ''
  ctx.fillText(`Dourado = quem leva a melhor · nota de 0 a 100, só de quem segue no clube${xg}`, x0 + 40, y0 + h - rodape + 14, w - 80)
  await baixar(tela, `${nomeDeArquivo(nome(a.time))}-x-${nomeDeArquivo(nome(b.time))}-${a.time.temporada}`)
}

// ---------- Trajetória em gols (backlog item 25): o que o atleta fez em cada clube e temporada ----------

/**
 * Cartão "trajetória em gols": uma linha por clube e temporada (a mais recente em cima), com a barra dos gols (dourada) e das
 * assistências (cinza) na mesma escala, e os jogos. Seleção fica de fora. Mostra se o atleta repete o desempenho de clube em
 * clube ou se teve um ano fora da curva. Liga + copas somadas, como o provedor informa.
 */
export async function cartaoTrajetoria(nome: string, clubes: NonNullable<DetalheAtleta['trajetoria']>['clubes']) {
  await prontoParaDesenhar()
  const linhasT = clubes.filter((c) => !c.selecao).flatMap((c) => (c.numeros ?? []).map((n) => ({ clube: c.clube, ...n })))
    .sort((a, b) => b.temporada - a.temporada || b.minutos - a.minutos).slice(0, 9)
  if (!linhasT.length) return
  const [tela, ctx] = novaTela()
  const total = linhasT.reduce((s, x) => ({ gols: s.gols + x.gols, jogos: s.jogos + x.jogos, assistencias: s.assistencias + x.assistencias }), { gols: 0, jogos: 0, assistencias: 0 })
  moldura(ctx, 'Trajetória em gols', `${nome}: o que fez em cada clube`, 56)
  const x0 = JANELA.x, y0 = JANELA.y, w = JANELA.w, h = A - 200 - JANELA.y
  caixa(ctx, x0, y0, w, h, 32, COR.painel)
  const rodape = 110
  const passo = Math.min(118, (h - 40 - rodape) / linhasT.length)
  const maximo = Math.max(1, ...linhasT.map((x) => Math.max(x.gols, x.assistencias)))
  const barraX = x0 + 40, barraW = w - 80
  linhasT.forEach((x, k) => {
    const y = y0 + 34 + k * passo
    if (k) { ctx.fillStyle = COR.linha; ctx.fillRect(x0 + 40, y - 10, w - 80, 2) }
    ctx.textBaseline = 'top'; ctx.textAlign = 'left'
    fonte(ctx, 30, 900); ctx.fillStyle = COR.destaque
    ctx.fillText(`${x.temporada}`, x0 + 40, y)
    fonte(ctx, 30, 800); ctx.fillStyle = COR.texto
    ctx.fillText(x.clube, x0 + 140, y, w - 520)
    ctx.textAlign = 'right'
    fonte(ctx, 26, 800); ctx.fillStyle = COR.texto
    ctx.fillText(`${x.gols} ${x.gols === 1 ? 'gol' : 'gols'} · ${x.assistencias} assist.`, x0 + w - 40, y + 2)
    fonte(ctx, 20, 700); ctx.fillStyle = COR.suave
    ctx.fillText(`${x.jogos} jogos${x.minutos > 0 ? ` · ${((x.gols * 90) / x.minutos).toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} gol/90` : ''}`, x0 + w - 40, y + 36)
    // as duas barras na mesma escala: gols (dourado) e assistências (cinza), embaixo do nome
    const by = y + 46
    caixa(ctx, barraX, by, barraW * 0.6, 14, 7, COR.linha)
    if (x.gols) caixa(ctx, barraX, by, Math.max(14, (barraW * 0.6 * x.gols) / maximo), 14, 7, COR.destaque)
    caixa(ctx, barraX, by + 20, barraW * 0.6, 10, 5, COR.linha)
    if (x.assistencias) caixa(ctx, barraX, by + 20, Math.max(10, (barraW * 0.6 * x.assistencias) / maximo), 10, 5, COR.suave)
  })
  ctx.textAlign = 'center'; ctx.textBaseline = 'top'
  fonte(ctx, 34, 900); ctx.fillStyle = COR.texto
  ctx.fillText(`${total.gols} gols e ${total.assistencias} assistências em ${total.jogos} jogos`, L / 2, y0 + h - rodape + 10)
  fonte(ctx, 20, 600); ctx.fillStyle = COR.suave
  ctx.fillText('Liga e copas somadas, por temporada · seleção fora · dourado = gols, cinza = assistências', L / 2, y0 + h - rodape + 60)
  ctx.textAlign = 'left'
  await baixar(tela, `trajetoria-${nomeDeArquivo(nome)}`)
}

// ---------- Intervalo e fim de jogo (backlog item 16): 1600x900 para o X e 1080x1920 para os Shorts ----------

/** O que o modelo disse antes do jogo e, no fim, se cravou, acertou ou errou (o mesmo texto nos dois formatos). */
function vereditoDoModelo(p: PlacarAoVivo, palpite: Palpite | null, nome: (n: string, id: number) => string): [string, string] | null {
  if (!palpite) return null
  const fav = palpite.favorito === 'mandante' ? `${nome(p.mandante.time, p.mandante.clubeId)} (${Math.round(palpite.chanceMandante)}%)`
    : palpite.favorito === 'visitante' ? `${nome(p.visitante.time, p.visitante.clubeId)} (${Math.round(palpite.chanceVisitante)}%)`
    : `empate (${Math.round(palpite.chanceEmpate)}%)`
  if (!p.encerrado) return ['O modelo deu ', `${fav} · placar ${palpite.placarProvavel}`]
  const gm = p.mandante.gols ?? 0, gv = p.visitante.gols ?? 0
  const res = gm > gv ? 'mandante' : gm < gv ? 'visitante' : 'empate'
  if (`${gm} x ${gv}` === palpite.placarProvavel) return ['O modelo cravou o placar: ', `${palpite.placarProvavel} era o mais provável 🎯`]
  return res === palpite.favorito ? ['O modelo acertou: ', `deu ${fav} ✅`] : ['O modelo errou: ', `deu ${fav} e ${palpite.placarProvavel}`]
}

/**
 * O texto do post do X que acompanha o cartão (pós-jogo relâmpago): placar, 2 ou 3 números e o veredito do modelo, curto
 * para caber nos 280 caracteres, pronto para copiar e colar. No intervalo, sem veredito.
 */
export function textoDoPlacar(p: PlacarAoVivo, palpite: Palpite | null): string {
  const nome = (n: string, id: number) => (id === TIME_DO_CANAL ? 'Galo' : n)
  const [nm, nv] = [nome(p.mandante.time, p.mandante.clubeId), nome(p.visitante.time, p.visitante.clubeId)]
  const placar = `${nm} ${p.mandante.gols ?? 0} x ${p.visitante.gols ?? 0} ${nv}`
  const xg = (v: number | null) => (v == null ? null : v.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }))
  const pct = (v: number | null) => (v == null ? null : `${v}%`)
  const par = (rot: string, a: number | string | null, b: number | string | null) => (a == null || b == null ? null : `${rot} ${a} x ${b}`)
  const numeros = [
    par('finalizações', p.mandante.finalizacoes, p.visitante.finalizacoes),
    par('no alvo', p.mandante.noAlvo, p.visitante.noAlvo),
    par('xG', xg(p.mandante.xg), xg(p.visitante.xg)) ?? par('posse', pct(p.mandante.posse), pct(p.visitante.posse)),
  ].filter(Boolean).join(' · ')
  const linhas = [p.encerrado ? `Fim de jogo: ${placar}. 🐓` : p.intervalo ? `Intervalo: ${placar}.` : `${p.minuto ?? ''}': ${placar}.`]
  if (numeros) linhas.push(`📊 ${numeros.charAt(0).toUpperCase()}${numeros.slice(1)}`)
  const v = vereditoDoModelo(p, palpite, nome)
  if (v && p.encerrado) linhas.push(v[0] + v[1])
  linhas.push(p.encerrado ? 'Os números completos saem amanhã cedo. Segue @galonalupa 🔍' : 'Segue @galonalupa 🔍')
  return linhas.join('\n\n')
}

const selosDoJogo = (p: PlacarAoVivo): [string, string] =>
  p.encerrado ? ['Fim de jogo', COR.destaque] : p.intervalo ? ['Intervalo', '#ff4d3d'] : [`Ao vivo${p.minuto ? ` · ${p.minuto}'` : ''}`, '#ff4d3d']

/** As barras dos números: mandante à esquerda, visitante à direita, o rótulo no meio. Linha sem número dos dois some. */
function barrasDoJogo(ctx: Ctx, p: PlacarAoVivo, x: number, y: number, w: number, alto: number, passo: number, corM: string, corV: string) {
  const linhas: [string, number | null, number | null, boolean][] = [
    ['Posse de bola', p.mandante.posse, p.visitante.posse, true],
    ['Finalizações', p.mandante.finalizacoes, p.visitante.finalizacoes, false],
    ['No alvo', p.mandante.noAlvo, p.visitante.noAlvo, false],
    ['Escanteios', p.mandante.escanteios, p.visitante.escanteios, false],
  ]
  const num = 120
  for (const [rotulo, a, b, pct] of linhas) {
    if (a == null && b == null) continue
    const va = a ?? 0, vb = b ?? 0, total = va + vb || 1
    ctx.textBaseline = 'middle'
    fonte(ctx, Math.round(alto * 0.95), 900)
    ctx.textAlign = 'center'; ctx.fillStyle = corM === COR.destaque ? COR.destaque : COR.texto
    ctx.fillText(`${va}${pct ? '%' : ''}`, x + num / 2, y + alto / 2)
    ctx.fillStyle = corV === COR.destaque ? COR.destaque : COR.texto
    ctx.fillText(`${vb}${pct ? '%' : ''}`, x + w - num / 2, y + alto / 2)
    const bx = x + num + 10, bw = w - 2 * (num + 10)
    caixa(ctx, bx, y, bw, alto, alto / 3, COR.linha)
    ctx.save(); ctx.beginPath(); ctx.roundRect(bx, y, bw, alto, alto / 3); ctx.clip()
    ctx.fillStyle = corM; ctx.fillRect(bx, y, (bw * va) / total, alto)
    ctx.fillStyle = corV; ctx.fillRect(bx + (bw * va) / total, y, bw - (bw * va) / total, alto)
    ctx.restore()
    fonte(ctx, Math.round(alto * 0.5), 900); ctx.fillStyle = '#ffffff'
    ctx.shadowColor = 'rgba(0,0,0,.7)'; ctx.shadowBlur = 6
    ctx.fillText(rotulo.toUpperCase(), bx + bw / 2, y + alto / 2)
    ctx.shadowBlur = 0
    y += passo
  }
  return y
}

/**
 * Cartões do jogo na hora: intervalo (ou ao vivo) e fim de jogo, com o placar, os números dos dois times e o que o modelo
 * tinha dito. Dois formatos: 1600x900 para o X e 1080x1920 para os Shorts.
 */
export async function cartoesDoPlacar(p: PlacarAoVivo, palpite: Palpite | null) {
  await prontoParaDesenhar()
  const nome = (n: string, id: number) => (id === TIME_DO_CANAL ? 'Galo' : n)
  const [nm, nv] = [nome(p.mandante.time, p.mandante.clubeId), nome(p.visitante.time, p.visitante.clubeId)]
  // o Galo em dourado e o outro em cinza; sem o Galo, as cores dos dois clubes
  const galoM = p.mandante.clubeId === TIME_DO_CANAL, galoV = p.visitante.clubeId === TIME_DO_CANAL
  const [cm, cv] = galoM || galoV ? [galoM ? COR.destaque : '#6b6b6b', galoV ? COR.destaque : '#6b6b6b'] : coresDoJogo(p.mandante.time, p.visitante.time)
  const [selo, corSelo] = selosDoJogo(p)
  const veredito = vereditoDoModelo(p, palpite, nome)
  const sufixo = p.encerrado ? 'fim' : p.intervalo ? 'intervalo' : 'ao-vivo'
  const arquivo = nomeDeArquivo(`${nm}-${nv}-${sufixo}`)
  const placar = `${p.mandante.gols ?? 0} x ${p.visitante.gols ?? 0}`

  // ---- X: 1600x900 ----
  const W = 1600, H = 900
  const tx = document.createElement('canvas'); tx.width = W; tx.height = H
  const g = tx.getContext('2d')!
  const fundo = g.createRadialGradient(W / 2, 300, 100, W / 2, 300, 1100); fundo.addColorStop(0, '#1c1c1c'); fundo.addColorStop(1, COR.fundo)
  g.fillStyle = fundo; g.fillRect(0, 0, W, H)
  g.fillStyle = 'rgba(255,255,255,.035)'; for (let x = 0; x < W; x += 140) g.fillRect(x, 0, 70, H)
  lupa(g, 80, 56, 68)
  fonte(g, 36, 900); g.textAlign = 'left'; g.textBaseline = 'middle'
  g.fillStyle = COR.texto; g.fillText('Galo na ', 162, 92)
  g.fillStyle = COR.destaque; g.fillText('Lupa', 162 + g.measureText('Galo na ').width, 92)
  fonte(g, 30, 900); const ws = g.measureText(selo.toUpperCase()).width + 60
  caixa(g, W - 80 - ws, 62, ws, 60, 30, corSelo)
  g.fillStyle = corSelo === COR.destaque ? COR.fundo : '#ffffff'; g.textAlign = 'center'; g.fillText(selo.toUpperCase(), W - 80 - ws / 2, 93)
  fonte(g, 170, 900); g.fillStyle = COR.texto; g.textAlign = 'center'
  g.fillText(placar, W / 2, 255)
  const meio = g.measureText(placar).width / 2 + 50
  fonte(g, 64, 900); g.textAlign = 'right'; g.fillStyle = galoM ? COR.destaque : COR.texto; g.fillText(nm, W / 2 - meio, 262)
  g.textAlign = 'left'; g.fillStyle = galoV ? COR.destaque : COR.texto; g.fillText(nv, W / 2 + meio, 262)
  barrasDoJogo(g, p, 80, 380, W - 160, 44, 70, cm, cv)
  if (veredito) {
    caixa(g, 80, H - 160, W - 160, 96, 20, COR.painel); caixa(g, 80, H - 160, 10, 96, 5, COR.destaque)
    fonte(g, 34, 800); g.textAlign = 'left'; g.textBaseline = 'middle'
    g.fillStyle = COR.texto; g.fillText(veredito[0], 122, H - 112)
    g.fillStyle = COR.destaque; g.fillText(veredito[1], 122 + g.measureText(veredito[0]).width, H - 112)
  }
  g.fillStyle = COR.destaque; g.fillRect(0, H - 12, W, 12)
  await baixar(tx, `x-${arquivo}`)

  // ---- Shorts: 1080x1920, na moldura de sempre ----
  const [tv, ctx] = novaTela()
  moldura(ctx, selo, `${nm} ${placar} ${nv}`, 72)
  ctx.textAlign = 'center'
  const fim = barrasDoJogo(ctx, p, JANELA.x + 40, JANELA.y + 60, JANELA.w - 80, 52, 120, cm, cv)
  ctx.textAlign = 'left'
  if (veredito)
    textoNaCaixa(ctx, veredito[0] + veredito[1], JANELA.x + 50, Math.min(fim + 10, JANELA.y + JANELA.h - 150), JANELA.w - 100, 130, 40, 28, COR.destaque, 800)
  ctx.textAlign = 'left'
  await baixar(tv, `short-${arquivo}`)
}
