import { useEffect, useState } from 'react'
import { api, type AlvoNaLista, type ListaCurta, type ResumoAtleta } from './api'
import { Retrato, euros } from './Componentes'

/**
 * Lista curta e time sombra (backlog item 26, tela 4). Cada usuário guarda os alvos por posição, com a ordem (1ª, 2ª ou 3ª opção
 * do time sombra, ou só observar) e uma anotação. Os avisos vêm do servidor: jogou ou joga nesta semana, último ano de
 * contrato e saída do clube.
 */

/** Onde cada posição fica no campo (x, y em %, o time ataca para cima). 4-3-3. */
const NO_CAMPO: Record<string, [number, number]> = {
  'Goleiro': [50, 90], 'Lateral direito': [85, 68], 'Zagueiro': [50, 72], 'Lateral esquerdo': [15, 68],
  'Volante': [50, 50], 'Meia': [50, 32], 'Ponta direita': [84, 16], 'Centroavante': [50, 10], 'Ponta esquerda': [16, 16],
}

export const ORDENS = [
  { valor: 1, nome: '1ª opção' }, { valor: 2, nome: '2ª opção' }, { valor: 3, nome: '3ª opção' }, { valor: 0, nome: 'Só observar' },
]

const ICONE: Record<string, string> = { 'jogou': '⚽', 'vai-jogar': '📅', 'contrato': '📝', 'saiu': '⚠️' }

/** A posição do time sombra que mais combina com a função do atleta (para já vir escolhida). */
export function posicaoSugerida(funcao?: string | null, setor?: string | null): string {
  const f = (funcao ?? '').toLowerCase()
  if (f.includes('goleiro') || setor === 'Goleiro') return 'Goleiro'
  if (f.includes('lateral') || f.includes('ala')) return f.includes('esquerd') ? 'Lateral esquerdo' : 'Lateral direito'
  if (f.includes('zagueiro')) return 'Zagueiro'
  if (f.includes('volante')) return 'Volante'
  if (f.includes('ponta') || f.includes('extremo')) return f.includes('esquerd') ? 'Ponta esquerda' : 'Ponta direita'
  if (f.includes('centroavante') || f.includes('atacante')) return 'Centroavante'
  if (f.includes('meia') || f.includes('meio')) return 'Meia'
  return setor === 'Defesa' ? 'Zagueiro' : setor === 'Meio' ? 'Meia' : setor === 'Ataque' ? 'Centroavante' : 'Meia'
}

const nota = (a: AlvoNaLista) => a.notaSerieA ?? a.atleta?.nota ?? null
const mesAno = (d?: string | null) => (d ? `${d.slice(5, 7)}/${d.slice(0, 4)}` : null)

type Props = { versao?: number; gravacao: boolean; onFechar: () => void; onAbrirAtleta: (a: ResumoAtleta) => void }

export function PainelListaCurta({ versao, gravacao, onFechar, onAbrirAtleta }: Props) {
  const [lista, setLista] = useState<ListaCurta | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  const [vista, setVista] = useState<'campo' | 'lista'>('campo')

  const carregar = () => api.listaCurta().then(setLista).catch((e) => setErro((e as Error).message))
  useEffect(() => { carregar() }, [versao])

  async function salvar(a: AlvoNaLista, muda: Partial<Pick<AlvoNaLista, 'posicao' | 'ordem' | 'anotacao'>>) {
    try {
      await api.salvarAlvo(a.atletaId, { posicao: muda.posicao ?? a.posicao, ordem: muda.ordem ?? a.ordem, anotacao: muda.anotacao !== undefined ? muda.anotacao : a.anotacao })
      await carregar()
    } catch (e) { setErro((e as Error).message) }
  }
  async function remover(a: AlvoNaLista) {
    if (!confirm(`Tirar ${a.nome} da lista curta?`)) return
    try { await api.removerAlvo(a.atletaId); await carregar() } catch (e) { setErro((e as Error).message) }
  }
  const abrir = (a: AlvoNaLista) => a.atleta && onAbrirAtleta(a.atleta)

  const avisos = lista?.alvos.flatMap((a) => a.alertas.map((al) => ({ a, al }))) ?? []
  const porPosicao = (p: string) => lista?.alvos.filter((a) => a.posicao === p) ?? []

  return (
    <div className="fundo" onClick={onFechar}>
      <div className="painel largo lista-curta" role="dialog" aria-modal aria-label="Lista curta" onClick={(e) => e.stopPropagation()}>
        <h2>⭐ Lista curta</h2>
        <p className="legenda">Seus alvos por posição. Para pôr alguém aqui, abra o atleta e toque em "⭐ Lista curta". O time sombra mostra a 1ª, a 2ª e a 3ª opção de cada posição.</p>
        {erro && <p className="erro">{erro}</p>}
        {!lista ? <p className="card-sub">Carregando…</p> : lista.alvos.length === 0 ? (
          <p className="obs">Nenhum alvo ainda. Abra um atleta (pelo chat ou pelo 🔎 Mercado) e toque em "⭐ Lista curta".</p>
        ) : (
          <>
            {avisos.length > 0 && (
              <section className="lc-avisos">
                <h3>🔔 Avisos</h3>
                <ul>
                  {avisos.map(({ a, al }, i) => (
                    <li key={i} className={`lc-aviso ${al.tipo}`}>
                      <span aria-hidden>{ICONE[al.tipo]}</span> <button className="link" onClick={() => abrir(a)} disabled={!a.atleta}>{a.nome}</button>: {al.texto}
                    </li>
                  ))}
                </ul>
              </section>
            )}
            <div className="vista-mercado" role="group" aria-label="Como ver">
              <button type="button" className={`btn${vista === 'campo' ? ' ativo' : ''}`} onClick={() => setVista('campo')}>🟩 Time sombra</button>
              <button type="button" className={`btn${vista === 'lista' ? ' ativo' : ''}`} onClick={() => setVista('lista')}>📋 Lista ({lista.alvos.length})</button>
            </div>
            {vista === 'campo' ? (
              <div className="lc-campo" aria-label="Time sombra">
                {lista.posicoes.map((p) => {
                  const [x, y] = NO_CAMPO[p] ?? [50, 50]
                  const opcoes = porPosicao(p).filter((a) => a.ordem > 0).sort((a, b) => a.ordem - b.ordem)
                  return (
                    <div key={p} className={`lc-vaga${opcoes.length === 0 ? ' vazia' : ''}`} style={{ left: `${x}%`, top: `${y}%` }}>
                      <div className="lc-vaga-nome">{p}</div>
                      {[1, 2, 3].map((o) => {
                        const a = opcoes.find((x) => x.ordem === o)
                        return (
                          <div key={o} className={`lc-opcao o${o}`}>
                            {a ? (
                              <button className="link" onClick={() => abrir(a)} disabled={!a.atleta} title={a.atleta ? `${a.atleta.clube} · ${a.atleta.competicao}` : undefined}>
                                {o === 1 && <Retrato foto={a.foto} nome={a.nome} oculto={gravacao} />}
                                <span>{a.nome}</span>
                                {nota(a) != null && <b>{nota(a)}</b>}
                                {a.alertas.length > 0 && <span className="lc-sino" title={a.alertas.map((x) => x.texto).join('\n')}>🔔</span>}
                              </button>
                            ) : <span className="lc-vazio">{o}ª —</span>}
                          </div>
                        )
                      })}
                    </div>
                  )
                })}
              </div>
            ) : (
              <div className="lc-lista">
                {lista.posicoes.filter((p) => porPosicao(p).length > 0).map((p) => (
                  <section key={p}>
                    <h3>{p}</h3>
                    {porPosicao(p).map((a) => <CartaoAlvo key={a.atletaId} alvo={a} posicoes={lista.posicoes} gravacao={gravacao}
                      onAbrir={() => abrir(a)} onSalvar={(m) => salvar(a, m)} onRemover={() => remover(a)} />)}
                  </section>
                ))}
              </div>
            )}
          </>
        )}
        <div className="acoes"><button className="btn" onClick={onFechar}>Fechar</button></div>
      </div>
    </div>
  )
}

function CartaoAlvo({ alvo: a, posicoes, gravacao, onAbrir, onSalvar, onRemover }: {
  alvo: AlvoNaLista; posicoes: string[]; gravacao: boolean; onAbrir: () => void
  onSalvar: (m: Partial<Pick<AlvoNaLista, 'posicao' | 'ordem' | 'anotacao'>>) => void; onRemover: () => void
}) {
  const [texto, setTexto] = useState(a.anotacao ?? '')
  useEffect(() => setTexto(a.anotacao ?? ''), [a.anotacao])
  const r = a.atleta
  return (
    <div className="lc-alvo">
      <button className="lc-alvo-topo" onClick={onAbrir} disabled={!r}>
        <Retrato foto={a.foto} nome={a.nome} oculto={gravacao} />
        <div>
          <div className="lc-alvo-nome">{a.nome}{nota(a) != null && <b className="lc-nota">{nota(a)}</b>}</div>
          <div className="card-sub">
            {r ? `${r.idade} anos · ${r.clube} · ${r.competicao} ${r.temporada} · ${r.minutos} min` : 'Ainda sem minutos para a nota'}
            {a.valorMercado ? ` · ${euros(a.valorMercado)}` : ''}{a.contratoAte ? ` · contrato até ${mesAno(a.contratoAte)}` : ''}
          </div>
        </div>
      </button>
      {a.alertas.length > 0 && (
        <ul className="lc-alertas">{a.alertas.map((al, i) => <li key={i} className={`lc-aviso ${al.tipo}`}><span aria-hidden>{ICONE[al.tipo]}</span> {al.texto}</li>)}</ul>
      )}
      <div className="lc-controles">
        <select value={a.posicao} onChange={(e) => onSalvar({ posicao: e.target.value })} aria-label="Posição">
          {posicoes.map((p) => <option key={p}>{p}</option>)}
        </select>
        <select value={a.ordem} onChange={(e) => onSalvar({ ordem: Number(e.target.value) })} aria-label="Ordem">
          {ORDENS.map((o) => <option key={o.valor} value={o.valor}>{o.nome}</option>)}
        </select>
        <button className="btn" onClick={onRemover} title="Tirar da lista curta">🗑️</button>
      </div>
      <textarea className="lc-anotacao" value={texto} maxLength={2000} placeholder="Sua anotação (o que viu no vídeo, quem indicou, preço…)"
        onChange={(e) => setTexto(e.target.value)} onBlur={() => texto !== (a.anotacao ?? '') && onSalvar({ anotacao: texto })} />
    </div>
  )
}

/** O formulário do painel do atleta: põe na lista curta, muda a posição e a ordem, ou tira. */
export function BotaoListaCurta({ atleta }: { atleta: ResumoAtleta }) {
  const [aberto, setAberto] = useState(false)
  const [atual, setAtual] = useState<AlvoNaLista | null | undefined>(undefined)
  const [posicao, setPosicao] = useState(posicaoSugerida(atleta.funcao, atleta.setor))
  const [ordem, setOrdem] = useState(1)
  const [anotacao, setAnotacao] = useState('')
  const [posicoes, setPosicoes] = useState<string[]>([])
  const [ocupada, setOcupada] = useState<string | null>(null)
  const [msg, setMsg] = useState<string | null>(null)
  const [lista, setLista] = useState<ListaCurta | null>(null)

  useEffect(() => {
    api.listaCurta().then((l) => {
      setLista(l); setPosicoes(l.posicoes)
      const a = l.alvos.find((x) => x.atletaId === atleta.id) ?? null
      setAtual(a)
      if (a) { setPosicao(a.posicao); setOrdem(a.ordem); setAnotacao(a.anotacao ?? '') }
    }).catch(() => setAtual(null))
  }, [atleta.id])

  // quem já está na mesma posição e ordem (vai dividir a vaga)
  useEffect(() => {
    const outro = lista?.alvos.find((x) => x.atletaId !== atleta.id && x.posicao === posicao && x.ordem === ordem && ordem > 0)
    setOcupada(outro ? outro.nome : null)
  }, [lista, posicao, ordem, atleta.id])

  async function salvar() {
    try {
      await api.salvarAlvo(atleta.id, { posicao, ordem, anotacao })
      setMsg(atual ? 'Atualizado na lista curta.' : 'Na lista curta.'); setAberto(false)
      setAtual({ ...(atual ?? ({} as AlvoNaLista)), atletaId: atleta.id, posicao, ordem, anotacao })
    } catch (e) { setMsg((e as Error).message) }
  }
  async function tirar() {
    try { await api.removerAlvo(atleta.id); setAtual(null); setAberto(false); setMsg('Fora da lista curta.') } catch (e) { setMsg((e as Error).message) }
  }

  return (
    <>
      <button className={`botao-prancheta${atual ? ' ativo' : ''}`} onClick={() => { setAberto(!aberto); setMsg(null) }} disabled={atual === undefined}
        title={atual ? `Na lista curta: ${atual.posicao}, ${ORDENS.find((o) => o.valor === atual.ordem)?.nome}` : 'Guardar como alvo, por posição, com anotação'}>
        {atual ? '⭐ Na lista curta' : '☆ Lista curta'}
      </button>
      {msg && !aberto && <span className="card-sub"> {msg}</span>}
      {aberto && (
        <div className="lc-form">
          <label>Posição
            <select value={posicao} onChange={(e) => setPosicao(e.target.value)}>{posicoes.map((p) => <option key={p}>{p}</option>)}</select>
          </label>
          <label>No time sombra
            <select value={ordem} onChange={(e) => setOrdem(Number(e.target.value))}>{ORDENS.map((o) => <option key={o.valor} value={o.valor}>{o.nome}</option>)}</select>
          </label>
          <label className="lc-form-texto">Anotação
            <textarea value={anotacao} maxLength={2000} onChange={(e) => setAnotacao(e.target.value)} placeholder="O que viu, quem indicou, preço…" />
          </label>
          {ocupada && <p className="card-sub">{ocupada} já é a {ordem}ª opção de {posicao}: os dois ficam na lista, e o time sombra mostra um deles.</p>}
          <div className="acoes">
            <button className="btn prim" onClick={salvar}>{atual ? 'Salvar' : 'Pôr na lista'}</button>
            {atual && <button className="btn" onClick={tirar}>Tirar da lista</button>}
            <button className="btn" onClick={() => setAberto(false)}>Cancelar</button>
          </div>
        </div>
      )}
    </>
  )
}
