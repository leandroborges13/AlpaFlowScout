import { useEffect, useState } from 'react'
import { api, type CartaoDoAtleta, type Comparacao, type LinhaComparacao } from './api'
import { Retrato } from './Componentes'
import { eixosDoRadar } from './Radar'

// Item 26 (Scout visual), tela 2: comparação de 2 a 4 atletas, a evolução do "⚖️ Lado a lado". Referência: a comparação do
// Simonetti Stats (placar "vence X de Y", radar sobreposto e linhas de bolinhas no percentil com a mediana).

const decimal = (v: number) => v.toLocaleString('pt-BR', { maximumFractionDigits: 2 })
const mostrar = (l: LinhaComparacao, v: number | null) => (v == null ? '—' : l.porcentagem ? `${v}%` : decimal(v))

/** Radar com um polígono translúcido por atleta, na cor dele (eixos do primeiro). */
function RadarSobreposto({ cartoes }: { cartoes: (CartaoDoAtleta | null)[] }) {
  const series = cartoes.map((c) => (c ? eixosDoRadar(c) : []))
  const eixos = series[0]
  if (!eixos || eixos.length < 3) return null
  const L = 300, M = 60, cx = L / 2, cy = L / 2, R = 112
  const ponto = (i: number, v: number) => {
    const ang = -Math.PI / 2 + (2 * Math.PI * i) / eixos.length
    return [cx + (R * v / 100) * Math.cos(ang), cy + (R * v / 100) * Math.sin(ang)] as const
  }
  const poligono = (vals: number[]) => vals.map((v, i) => ponto(i, Math.max(3, v)).join(',')).join(' ')
  return (
    <svg viewBox={`${-M} 0 ${L + 2 * M} ${L}`} className="radar radar-comparacao" role="img"
      aria-label={series.map((s, k) => `Atleta ${k + 1}: ${s.map((e) => `${e.nome} ${e.liga}`).join(', ')}`).join('; ')}>
      {[25, 50, 75, 100].map((r) => <polygon key={r} points={poligono(eixos.map(() => r))} className={r === 50 ? 'anel mediana' : 'anel'} />)}
      {eixos.map((_, i) => { const [x, y] = ponto(i, 100); return <line key={i} x1={cx} y1={cy} x2={x} y2={y} className="raio" /> })}
      {series.map((s, k) => {
        const vals = eixos.map((e) => s.find((x) => x.sigla === e.sigla)?.liga ?? 0)
        return s.length ? <polygon key={k} points={poligono(vals)} className={`area cmp-${k}`} /> : null
      })}
      {eixos.map((e, i) => {
        const [x, y] = ponto(i, 112)
        const ancora = Math.abs(x - cx) < 8 ? 'middle' : x > cx ? 'start' : 'end'
        return (
          <text key={e.sigla} x={x + (ancora === 'start' ? 6 : ancora === 'end' ? -6 : 0)} y={y + (Math.abs(y - cy) < 8 ? 4 : y < cy ? -6 : 14)} textAnchor={ancora} className="rotulo">
            {e.nome}
          </text>
        )
      })}
    </svg>
  )
}

/** Uma linha de bolinhas: o trilho de 0 a 100, o traço na mediana (50) e uma bolinha por atleta no percentil dele. */
function LinhaDeBolinhas({ linha, nomes }: { linha: LinhaComparacao; nomes: string[] }) {
  if (linha.percentis.every((p) => p == null) && linha.valores.every((v) => v == null)) return null
  return (
    <div className="linha-bolinhas"
      title={nomes.map((n, k) => `${n}: ${mostrar(linha, linha.valores[k])}${linha.percentis[k] != null ? ` (percentil ${linha.percentis[k]})` : ''}`).join(' · ')}>
      <div className="lb-nome">{linha.nome}{linha.inverso && <small> (menos é melhor)</small>}</div>
      <div className="lb-valores">
        {linha.valores.map((v, k) => (
          <span key={k} className={`cmp-txt-${k}${linha.vencedor === k ? ' vence' : ''}`}>{mostrar(linha, v)}</span>
        ))}
      </div>
      <div className="lb-trilho" aria-hidden>
        <em className="mediana" />
        {linha.percentis.map((p, k) => p == null ? null : (
          <i key={k} className={`bolinha cmp-${k}${linha.vencedor === k ? ' vence' : ''}`} style={{ left: `${p}%`, zIndex: linha.vencedor === k ? 3 : 2 }} />
        ))}
      </div>
    </div>
  )
}

type Props = { ids: number[]; gravacao: boolean; onFechar: () => void }

export function ComparacaoAtletas({ ids, gravacao, onFechar }: Props) {
  const [dados, setDados] = useState<Comparacao | null>(null)
  const [cartoes, setCartoes] = useState<(CartaoDoAtleta | null)[]>([])
  const [erro, setErro] = useState<string | null>(null)

  useEffect(() => {
    setDados(null); setErro(null); setCartoes([])
    api.comparar(ids)
      .then(async (c) => {
        setDados(c)
        setCartoes(await Promise.all(c.atletas.map((a) => api.cartaoDoAtleta(a.atleta.id, a.atleta.temporada).catch(() => null))))
      })
      .catch(() => setErro('Não deu para comparar esses atletas (algum deles não tem minutos suficientes para nota).'))
  }, [ids.join(',')])

  useEffect(() => {
    const fechar = (e: KeyboardEvent) => { if (e.key === 'Escape') { e.stopPropagation(); onFechar() } }
    window.addEventListener('keydown', fechar, true)
    return () => window.removeEventListener('keydown', fechar, true)
  }, [onFechar])

  const nomes = dados?.atletas.map((a) => a.atleta.nome) ?? []
  const empates = dados ? dados.linhas.length - dados.linhasDecididas : 0
  const grupos = dados ? [...new Set(dados.linhas.map((l) => l.grupo))] : []

  return (
    <div className="fundo comparacao-fundo" onClick={onFechar}>
      <div className="painel comparacao" role="dialog" aria-modal aria-label="Comparação de atletas" onClick={(e) => e.stopPropagation()}>
        <div className="funcao-topo">
          <h2>Comparação</h2>
          <button className="botao-prancheta" onClick={onFechar} aria-label="Fechar">✕</button>
        </div>
        {erro && <p className="erro">{erro}</p>}
        {!dados && !erro && <p className="pensando">Comparando…</p>}
        {dados && (
          <>
            <div className={`cmp-cabecalho n${dados.atletas.length}`}>
              {dados.atletas.map((a, k) => (
                <div key={a.atleta.id} className={`cmp-atleta cmp-borda-${k}`}>
                  <Retrato foto={a.atleta.foto} nome={a.atleta.nome} oculto={gravacao} />
                  <div className="cmp-id">
                    <b>{a.atleta.nome}</b>
                    <small>{a.atleta.idade} anos · {a.atleta.clube}</small>
                    <small>{a.atleta.competicao} {a.atleta.temporada} · {a.atleta.minutos.toLocaleString('pt-BR')} min</small>
                    {a.atleta.situacao && <small className="aviso">⚠ {a.atleta.situacao}</small>}
                  </div>
                  <div className="cmp-nota">
                    <b>{a.nota != null ? `${a.estimada ? '≈' : ''}${a.nota}` : '—'}</b>
                    <span>na régua da Série A</span>
                  </div>
                  <div className={`cmp-vence cmp-txt-${k}`}>VENCE <b>{a.vence}</b> de {dados.linhas.length}</div>
                  {a.outroSetor && <div className="cmp-parecido cmp-outro-setor">⚠️ é {a.outroSetor}: outra posição</div>}
                  {a.semelhancaComOPrimeiro != null && <div className="cmp-parecido">parecido com {dados.atletas[0].atleta.nome}: <b>{a.semelhancaComOPrimeiro}%</b></div>}
                </div>
              ))}
            </div>

            <div className="cmp-placar" role="img" aria-label={`${dados.atletas.map((a) => `${a.atleta.nome} ${a.vence}`).join(', ')}, empates ${empates}`}>
              {dados.atletas.map((a, k) => a.vence > 0 && (
                <i key={k} className={`cmp-${k}`} style={{ flex: a.vence }}>{a.vence}</i>
              ))}
              {empates > 0 && <i className="empate" style={{ flex: empates }} title="empate ou sem número">{empates}</i>}
            </div>

            <div className="cmp-meio">
              <RadarSobreposto cartoes={cartoes} />
              <div className="legenda-radar">
                {dados.atletas.map((a, k) => <span key={k}><i className={`chave cmp-${k}`} /> {a.atleta.nome}</span>)}
                <span className="card-sub">Atributos do raio-x (média dos percentis no setor da liga de cada um). O anel tracejado é 50, o atleta mediano.</span>
              </div>
            </div>

            <p className="legenda">{dados.explicacao} Bolinha = percentil (0 a 100); o traço no meio é a mediana; o número em negrito é de quem vai melhor.</p>
            {grupos.map((g) => (
              <section key={g} className="cmp-grupo">
                <h4>{g}</h4>
                {dados.linhas.filter((l) => l.grupo === g).map((l) => <LinhaDeBolinhas key={l.chave} linha={l} nomes={nomes} />)}
              </section>
            ))}
          </>
        )}
      </div>
    </div>
  )
}
