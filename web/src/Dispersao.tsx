import { useMemo, useState } from 'react'
import type { ResumoAtleta } from './api'

/**
 * Garimpagem (backlog item 26, tela 3): dispersão com eixos livres sobre o resultado do mapa de mercado. Cada ponto é um atleta;
 * clicar abre o painel dele. O quadrante "melhor nos dois eixos" (com valor × nota: "barato e bom") fica em destaque.
 */

type Eixo = { chave: string; nome: string; curto: string; valor: (a: ResumoAtleta, p: Record<string, number | null>) => number | null; menosEMelhor?: boolean; log?: boolean; formato?: (v: number) => string }

const HOJE = new Date()
const mesesAte = (data?: string | null) => {
  if (!data) return null
  const d = new Date(data)
  return Math.max(0, (d.getFullYear() - HOJE.getFullYear()) * 12 + d.getMonth() - HOJE.getMonth())
}
const num = (v: number, casas = 2) => v.toLocaleString('pt-BR', { maximumFractionDigits: casas })

const BASE: Eixo[] = [
  { chave: 'nota', nome: 'Nota (régua da Série A)', curto: 'Nota', valor: (a) => a.notaSerieA ?? a.nota ?? null, formato: (v) => num(v, 0) },
  { chave: 'valor', nome: 'Valor de mercado (€ mi)', curto: 'Valor', valor: (a) => (a.valorMercado ? a.valorMercado / 1e6 : null), menosEMelhor: true, log: true, formato: (v) => `€ ${num(v, v < 1 ? 2 : 1)} mi` },
  { chave: 'idade', nome: 'Idade', curto: 'Idade', valor: (a) => a.idade, menosEMelhor: true, formato: (v) => `${num(v, 0)} anos` },
  { chave: 'minutos', nome: 'Minutos na temporada', curto: 'Minutos', valor: (a) => a.minutos, formato: (v) => num(v, 0) },
  { chave: 'contrato', nome: 'Meses até o fim do contrato', curto: 'Contrato', valor: (a) => mesesAte(a.contratoAte), menosEMelhor: true, formato: (v) => `${num(v, 0)} meses` },
]

/** Os indicadores por 90 (a chave é a do Catalogo no backend). */
const INDICADORES: [string, string, boolean?][] = [
  ['gols90', 'Gols por 90'], ['assistencias90', 'Assistências por 90'], ['finalizacoesNoAlvo90', 'Finalizações no alvo por 90'],
  ['aproveitamentoFinalizacoes', '% de finalizações no alvo'], ['passesDecisivos90', 'Passes decisivos por 90'], ['dribles90', 'Dribles certos por 90'],
  ['aproveitamentoDribles', '% de dribles certos'], ['passes90', 'Passes por 90'], ['precisaoPasses', 'Precisão de passe (%)'],
  ['desarmes90', 'Desarmes por 90 (ajustado à posse)'], ['interceptacoes90', 'Interceptações por 90 (ajustado à posse)'],
  ['bloqueios90', 'Bloqueios por 90'], ['duelosGanhos90', 'Duelos ganhos por 90'], ['aproveitamentoDuelos', '% de duelos ganhos'],
  ['faltasSofridas90', 'Faltas sofridas por 90'], ['faltasCometidas90', 'Faltas cometidas por 90', true], ['cartoes90', 'Cartões por 90', true],
  ['defesas90', 'Defesas por 90 (goleiro)'], ['golsSofridos90', 'Gols sofridos por 90 (goleiro)', true],
]
const EIXOS: Eixo[] = [
  ...BASE,
  ...INDICADORES.map(([chave, nome, inverso]): Eixo => ({ chave, nome, curto: nome.replace(/ \(.*\)/, ''), valor: (_a, p) => p[chave] ?? null, menosEMelhor: inverso })),
]

const mediana = (xs: number[]) => {
  const s = [...xs].sort((a, b) => a - b)
  const m = Math.floor(s.length / 2)
  return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2
}

/** Escala de um eixo (linear ou log) e as marcas. */
function escala(valores: number[], log: boolean, de: number, ate: number) {
  const usarLog = log && valores.every((v) => v > 0) && Math.max(...valores) / Math.min(...valores) > 8
  const f = usarLog ? Math.log10 : (v: number) => v
  let min = f(Math.min(...valores)), max = f(Math.max(...valores))
  if (min === max) { min -= 1; max += 1 }
  const folga = (max - min) * 0.05
  min -= folga; max += folga
  const pos = (v: number) => de + ((f(v) - min) / (max - min)) * (ate - de)
  let marcas: number[]
  if (usarLog) {
    marcas = [0.1, 0.25, 0.5, 1, 2, 5, 10, 20, 50, 100].filter((m) => f(m) >= min && f(m) <= max)
  } else {
    const passo = [0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000].find((p) => (max - min) / p <= 6) ?? 1000
    marcas = []
    for (let m = Math.ceil(min / passo) * passo; m <= max; m += passo) marcas.push(Math.round(m * 1000) / 1000 || 0)
  }
  return { pos, marcas }
}

type Props = { atletas: ResumoAtleta[]; pontos: Record<string, number | null>[]; gravacao: boolean; onAbrirAtleta: (a: ResumoAtleta) => void }

export function Dispersao({ atletas, pontos, gravacao, onAbrirAtleta }: Props) {
  const [chaveX, setChaveX] = useState('valor')
  const [chaveY, setChaveY] = useState('nota')
  const [sobre, setSobre] = useState<number | null>(null)
  const ex = EIXOS.find((e) => e.chave === chaveX)!
  const ey = EIXOS.find((e) => e.chave === chaveY)!

  const L = 720, A = 460, m = { e: 56, d: 16, c: 16, b: 44 }
  const dados = useMemo(() => {
    const lista = atletas.map((a, i) => ({ a, x: ex.valor(a, pontos[i] ?? {}), y: ey.valor(a, pontos[i] ?? {}) }))
      .filter((p): p is { a: ResumoAtleta; x: number; y: number } => p.x != null && p.y != null && isFinite(p.x) && isFinite(p.y))
    if (lista.length === 0) return null
    const sx = escala(lista.map((p) => p.x), !!ex.log, m.e, L - m.d)
    const sy = escala(lista.map((p) => p.y), !!ey.log, A - m.b, m.c)
    const mx = mediana(lista.map((p) => p.x)), my = mediana(lista.map((p) => p.y))
    const bomX = (v: number) => (ex.menosEMelhor ? v <= mx : v >= mx)
    const bomY = (v: number) => (ey.menosEMelhor ? v <= my : v >= my)
    // eixo de número inteiro (idade, meses): espalha um pouco no desenho, sem mudar o número, para os pontos não virarem coluna
    const espalha = (v: number, id: number, inteiro: boolean, s: { pos: (v: number) => number }) =>
      inteiro ? s.pos(v + (((id * 2654435761) % 1000) / 1000 - 0.5) * 0.6) : s.pos(v)
    const inteiroX = lista.every((p) => Number.isInteger(p.x)) && new Set(lista.map((p) => p.x)).size < 40
    const inteiroY = lista.every((p) => Number.isInteger(p.y)) && new Set(lista.map((p) => p.y)).size < 40
    const pontosTela = lista.map((p) => ({ ...p, px: espalha(p.x, p.a.id, inteiroX, sx), py: espalha(p.y, p.a.id * 7, inteiroY, sy), destaque: bomX(p.x) && bomY(p.y) }))
    // nomes só dos mais extremos do quadrante (mais longe das medianas), sem um nome encostar no outro
    const cx = sx.pos(mx), cy = sy.pos(my)
    const nomeados = new Set<number>()
    const caixas: { x: number; y: number; l: number }[] = []
    for (const p of pontosTela.filter((p) => p.destaque).sort((a, b) =>
      (Math.abs(b.px - cx) / L + Math.abs(b.py - cy) / A) - (Math.abs(a.px - cx) / L + Math.abs(a.py - cy) / A))) {
      if (nomeados.size >= 8) break
      const l = p.a.nome.length * 6.5 + 8
      if (caixas.some((c) => Math.abs(c.y - p.py) < 13 && p.px < c.x + c.l && c.x < p.px + l)) continue
      caixas.push({ x: p.px, y: p.py, l }); nomeados.add(p.a.id)
    }
    return { pontosTela, sx, sy, mx, my, nomeados, semValor: atletas.length - lista.length }
  }, [atletas, pontos, ex, ey, m.b, m.c, m.d, m.e])

  const rotuloQuadrante = (chaveX === 'valor' && chaveY === 'nota') || (chaveX === 'nota' && chaveY === 'valor') ? 'barato e bom' : 'melhor nos dois'
  const fx = ex.formato ?? ((v: number) => num(v)), fy = ey.formato ?? ((v: number) => num(v))

  return (
    <section className="dispersao">
      <div className="disp-eixos">
        <label>Eixo horizontal
          <select value={chaveX} onChange={(e) => setChaveX(e.target.value)}>{EIXOS.map((e) => <option key={e.chave} value={e.chave}>{e.nome}</option>)}</select>
        </label>
        <label>Eixo vertical
          <select value={chaveY} onChange={(e) => setChaveY(e.target.value)}>{EIXOS.map((e) => <option key={e.chave} value={e.chave}>{e.nome}</option>)}</select>
        </label>
      </div>
      {!dados ? <p className="obs">Ninguém tem número nos dois eixos escolhidos.</p> : (() => {
        const { pontosTela, sx, sy, mx, my, nomeados } = dados
        const qx0 = ex.menosEMelhor ? m.e : sx.pos(mx), qx1 = ex.menosEMelhor ? sx.pos(mx) : L - m.d
        const qy0 = ey.menosEMelhor ? sy.pos(my) : m.c, qy1 = ey.menosEMelhor ? A - m.b : sy.pos(my)
        const ativo = pontosTela.find((p) => p.a.id === sobre)
        return (
          <div className="disp-grafico">
            <svg viewBox={`0 0 ${L} ${A}`} role="img" aria-label={`Dispersão: ${ex.nome} por ${ey.nome}`}>
              <rect className="disp-quadrante" x={Math.min(qx0, qx1)} y={Math.min(qy0, qy1)} width={Math.abs(qx1 - qx0)} height={Math.abs(qy1 - qy0)} />
              <text className="disp-quad-rotulo" x={ex.menosEMelhor ? m.e + 6 : L - m.d - 6} y={ey.menosEMelhor ? A - m.b - 8 : m.c + 16} textAnchor={ex.menosEMelhor ? 'start' : 'end'}>{rotuloQuadrante}</text>
              {sx.marcas.map((t) => <g key={'x' + t}><line className="disp-grade" x1={sx.pos(t)} x2={sx.pos(t)} y1={m.c} y2={A - m.b} /><text className="disp-marca" x={sx.pos(t)} y={A - m.b + 16} textAnchor="middle">{num(t)}</text></g>)}
              {sy.marcas.map((t) => <g key={'y' + t}><line className="disp-grade" y1={sy.pos(t)} y2={sy.pos(t)} x1={m.e} x2={L - m.d} /><text className="disp-marca" x={m.e - 6} y={sy.pos(t) + 4} textAnchor="end">{num(t)}</text></g>)}
              <line className="disp-mediana" x1={sx.pos(mx)} x2={sx.pos(mx)} y1={m.c} y2={A - m.b} />
              <line className="disp-mediana" y1={sy.pos(my)} y2={sy.pos(my)} x1={m.e} x2={L - m.d} />
              <text className="disp-eixo" x={(m.e + L - m.d) / 2} y={A - 6} textAnchor="middle">{ex.nome}{ex.menosEMelhor ? ' · menos é melhor' : ''}</text>
              <text className="disp-eixo" transform={`translate(14 ${(m.c + A - m.b) / 2}) rotate(-90)`} textAnchor="middle">{ey.nome}{ey.menosEMelhor ? ' · menos é melhor' : ''}</text>
              {pontosTela.map((p) => (
                <g key={`${p.a.id}-${p.a.temporada}`} className={`disp-ponto${p.destaque ? ' destaque' : ''}${p.a.notaSerieA != null || p.a.semReguaSerieA ? ' de-fora' : ''}${p.a.semReguaSerieA ? ' sem-regua' : ''}${sobre === p.a.id ? ' sobre' : ''}`}
                  onClick={() => onAbrirAtleta(p.a)} onMouseEnter={() => setSobre(p.a.id)} onMouseLeave={() => setSobre(null)}>
                  <circle cx={p.px} cy={p.py} r={p.destaque ? 6 : 4.5} />
                  {(nomeados.has(p.a.id) || (gravacao && sobre === p.a.id)) && <text x={p.px + 8} y={p.py + 4}>{p.a.nome}</text>}
                </g>
              ))}
            </svg>
            {ativo && (
              <div className="disp-dica">
                <b>{ativo.a.nome}</b> · {ativo.a.idade} anos · {ativo.a.clube}<br />
                {ativo.a.competicao} {ativo.a.temporada} · {ativo.a.minutos} min<br />
                {ex.curto}: <b>{fx(ativo.x)}</b> · {ey.curto}: <b>{fy(ativo.y)}</b>
              </div>
            )}
            <p className="legenda">
              {pontosTela.length} atletas · linhas tracejadas = mediana do grupo · em destaque o quadrante "{rotuloQuadrante}" ({pontosTela.filter((p) => p.destaque).length}).
              <span className="disp-leg serie-a">●</span> liga brasileira <span className="disp-leg fora">●</span> liga de fora, nota convertida <span className="disp-leg fora">○</span> liga sem régua da Série A (nota da própria liga).
              {dados.semValor > 0 && ` ${dados.semValor} sem número num dos eixos ficaram de fora.`} Clique num ponto para abrir o atleta.
            </p>
          </div>
        )
      })()}
    </section>
  )
}
