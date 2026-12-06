import { useState } from 'react'
import { api, type CartaoDoAtleta, type ItemDoCartao, type NotaNoJogo, type NotasDoAtleta } from './api'
import { atributosDoRaioX } from './ParaVideo'

// Item 26 (Scout visual), tela 1: radar dos atributos e barras de percentil por grupo, na liga dele e na régua da Série A.

type Eixo = { sigla: string; nome: string; liga: number; regua: number | null }

/** Os eixos do radar: os atributos do raio-x (média dos percentis), na liga dele e, se for de fora, na régua da Série A. */
export function eixosDoRadar(c: CartaoDoAtleta): Eixo[] {
  const regua = c.regua ? atributosDoRaioX(c, 'percentilSerieA') : []
  return atributosDoRaioX(c).map((a) => ({ sigla: a.sigla, nome: a.nome, liga: a.valor, regua: regua.find((r) => r.sigla === a.sigla)?.valor ?? null }))
}

const decimal = (v: number) => v.toLocaleString('pt-BR', { maximumFractionDigits: 2 })

/** Radar em SVG: anéis de 25 em 25 (o de 50 = atleta mediano), o polígono da liga e, por cima, o da régua da Série A. */
export function RadarDePercentis({ eixos }: { eixos: Eixo[] }) {
  if (eixos.length < 3) return null
  const L = 300, M = 70, cx = L / 2, cy = L / 2, R = 112 // M: margem dos lados para os rótulos
  const ponto = (i: number, v: number) => {
    const ang = -Math.PI / 2 + (2 * Math.PI * i) / eixos.length
    return [cx + (R * v / 100) * Math.cos(ang), cy + (R * v / 100) * Math.sin(ang)] as const
  }
  const poligono = (vals: number[]) => vals.map((v, i) => ponto(i, Math.max(3, v)).join(',')).join(' ')
  const temRegua = eixos.every((e) => e.regua != null)
  return (
    <svg viewBox={`${-M} 0 ${L + 2 * M} ${L}`} className="radar" role="img"
      aria-label={eixos.map((e) => `${e.nome} ${e.liga}${e.regua != null ? ` (${e.regua} na régua da Série A)` : ''}`).join(', ')}>
      {[25, 50, 75, 100].map((r) => (
        <polygon key={r} points={poligono(eixos.map(() => r))} className={r === 50 ? 'anel mediana' : 'anel'} />
      ))}
      {eixos.map((_, i) => { const [x, y] = ponto(i, 100); return <line key={i} x1={cx} y1={cy} x2={x} y2={y} className="raio" /> })}
      <polygon points={poligono(eixos.map((e) => e.liga))} className="area liga" />
      {temRegua && <polygon points={poligono(eixos.map((e) => e.regua!))} className="area regua" />}
      {eixos.map((e, i) => {
        const [x, y] = ponto(i, 112)
        const ancora = Math.abs(x - cx) < 8 ? 'middle' : x > cx ? 'start' : 'end'
        return (
          <text key={e.sigla} x={x + (ancora === 'start' ? 6 : ancora === 'end' ? -6 : 0)} y={y + (Math.abs(y - cy) < 8 ? 4 : y < cy ? -6 : 14)} textAnchor={ancora} className="rotulo">
            <tspan>{e.nome} </tspan>
            <tspan className="valor-liga">{e.liga}</tspan>
            {temRegua && <tspan className="valor-regua"> · {e.regua}</tspan>}
          </text>
        )
      })}
    </svg>
  )
}

/** Uma linha das barras: o número por 90 min (ou %), a barra do percentil na liga, a marca da régua e a posição no setor. */
function LinhaDePercentil({ item, regua }: { item: ItemDoCartao; regua: boolean }) {
  if (item.percentil == null) return null
  const valor = item.valor == null ? '—' : item.porcentagem ? `${item.valor}%` : decimal(item.valor)
  return (
    <div className="medidor percentil-item"
      title={`${item.nome}: ${valor}${item.porcentagem ? '' : ' por 90 min'} · ${item.posicao}º de ${item.total} no setor${regua && item.percentilSerieA != null ? ` · ${item.percentilSerieA} na régua da Série A` : ''}`}>
      <span>{item.nome} <small>{valor}</small></span>
      <b>{item.percentil}{regua && item.percentilSerieA != null && <small className="valor-regua"> · {item.percentilSerieA}</small>}</b>
      <div className="trilho">
        <i style={{ width: `${Math.max(2, item.percentil)}%` }} />
        <em className="mediana" aria-hidden />
        {regua && item.percentilSerieA != null && <em className="marca-regua" style={{ left: `${item.percentilSerieA}%` }} aria-hidden />}
      </div>
    </div>
  )
}

/** Painel do perfil: radar + barras por grupo (os blocos do cartão), com a legenda de quem é a régua. */
export function PerfilDePercentis({ cartao }: { cartao: CartaoDoAtleta }) {
  const eixos = eixosDoRadar(cartao)
  const regua = cartao.regua != null
  const forca = cartao.regua
    ? `${cartao.regua.estimativa ? '≈ ' : ''}${cartao.regua.deslocamento < 0 ? 'mais fraca' : 'mais forte'} que a Série A`
    : null
  return (
    <div className="perfil-percentis">
      <div className="perfil-radar">
        <RadarDePercentis eixos={eixos} />
        <div className="legenda-radar">
          <span><i className="chave liga" /> na liga dele ({cartao.competicao}, entre {cartao.comparados} {cartao.comparacao})</span>
          {regua && <span><i className="chave regua" /> na régua da Série A (liga {forca}, pelos confrontos de Libertadores e Sul-Americana)</span>}
        </div>
      </div>
      <div className="grupos-percentil">
        {cartao.blocos.filter((b) => b.itens.some((i) => i.percentil != null)).map((b) => (
          <div key={b.nome} className="grupo-percentil">
            <h4>{b.nome}</h4>
            {b.itens.map((i) => <LinhaDePercentil key={i.chave} item={i} regua={regua} />)}
          </div>
        ))}
      </div>
    </div>
  )
}

/** Nota jogo a jogo (item 26, tela 1): uma barra por jogo, a linha de 50 (atleta mediano) e a média. Carrega só no clique. */
export function NotaJogoAJogo({ atletaId, temporada }: { atletaId: number; temporada: number }) {
  const [notas, setNotas] = useState<NotasDoAtleta | null>(null)
  const [carregando, setCarregando] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  const [foco, setFoco] = useState<NotaNoJogo | null>(null)
  const carregar = async () => {
    setCarregando(true); setErro(null)
    try { setNotas(await api.notasPorJogo(atletaId, temporada)) } catch { setErro('Não deu para carregar as notas agora.') } finally { setCarregando(false) }
  }
  if (!notas) return (
    <div className="notas-jogo">
      <button className="botao-prancheta" onClick={carregar} disabled={carregando}>{carregando ? 'Analisando os jogos…' : '📈 Ver a nota jogo a jogo'}</button>
      {erro && <p className="obs">{erro}</p>}
    </div>
  )
  if (notas.jogos.length === 0) return <p className="obs">Sem jogos com números para dar nota em {notas.competicao} {notas.temporada}.</p>
  const L = 640, A = 160, n = notas.jogos.length, larg = L / n, y = (v: number) => A - (A * v) / 100
  const descrever = (j: NotaNoJogo) => `${new Date(j.data + 'T12:00').toLocaleDateString('pt-BR')} · ${j.emCasa ? 'em casa' : 'fora'} contra ${j.adversario} (${j.placar}) · ${j.minutos} min${j.gols ? ` · ${j.gols} gol${j.gols > 1 ? 's' : ''}` : ''}${j.assistencias ? ` · ${j.assistencias} assist.` : ''} · ${j.nota != null ? `nota ${j.nota}` : 'sem nota (jogou pouco)'}`
  return (
    <div className="notas-jogo">
      <div className="lt-legenda">
        <span>{notas.competicao} {notas.temporada}: últimos {n} jogos</span>
        {notas.media != null && <span>média <b>{notas.media}</b></span>}
      </div>
      <svg viewBox={`0 0 ${L} ${A}`} className="grafico-notas" role="img" aria-label={notas.jogos.map(descrever).join('; ')} onMouseLeave={() => setFoco(null)}>
        <line x1={0} x2={L} y1={y(50)} y2={y(50)} className="mediana" />
        {notas.media != null && <line x1={0} x2={L} y1={y(notas.media)} y2={y(notas.media)} className="media" />}
        {notas.jogos.map((j, i) => (
          <rect key={j.partidaId} x={i * larg + larg * 0.15} width={larg * 0.7}
            y={j.nota != null ? y(j.nota) : A - 3} height={j.nota != null ? Math.max(2, (A * j.nota) / 100) : 3}
            className={`barra-nota ${j.nota == null ? 'sem' : j.nota >= 60 ? 'boa' : j.nota < 40 ? 'fraca' : ''}${j.gols + j.assistencias > 0 ? ' participou' : ''}`}
            tabIndex={0} onMouseEnter={() => setFoco(j)} onFocus={() => setFoco(j)} />
        ))}
      </svg>
      <div className="lt-dica" aria-live="polite">{foco ? descrever(foco) : 'Passe o mouse num jogo. Linha tracejada = 50 (atleta mediano); linha cheia = a média dele.'}</div>
    </div>
  )
}
