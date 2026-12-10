import { useEffect, useState } from 'react'
import { createPortal } from 'react-dom'
import { api, type CartaoDoAtleta, type DetalheAtleta, type Parecidos, type ResumoAtleta } from './api'
import { CampoDePosicoes } from './Campo'
import { Retrato, euros } from './Componentes'
import { PerfilDePercentis } from './Radar'

/**
 * Relatório do atleta (backlog item 26, tela 5): uma folha A4 pronta para "Salvar em PDF" pela impressão do navegador, para
 * mandar a empresário, diretor ou jornalista. Sai sempre no tema claro. A folha vai direto no <body> (portal) e a impressão
 * esconde todo o resto da página.
 */

const num = (v: number, casas = 2) => v.toLocaleString('pt-BR', { maximumFractionDigits: casas })
const mesAno = (d?: string | null) => (d ? `${d.slice(5, 7)}/${d.slice(0, 4)}` : null)

type Props = { atleta: ResumoAtleta; gravacao: boolean; onFechar: () => void }

export function RelatorioAtleta({ atleta, gravacao, onFechar }: Props) {
  const [detalhe, setDetalhe] = useState<DetalheAtleta | null>(null)
  const [cartao, setCartao] = useState<CartaoDoAtleta | null>(null)
  const [parecidos, setParecidos] = useState<Parecidos | null>(null)
  const [resumoIa, setResumoIa] = useState<string | null>(null)
  const [anotacao, setAnotacao] = useState<string | null>(null)
  const [comAnotacao, setComAnotacao] = useState(false)
  const [erro, setErro] = useState<string | null>(null)

  useEffect(() => {
    api.atleta(atleta.id, atleta.temporada).then(setDetalhe).catch((e) => setErro(e.message))
    api.cartaoDoAtleta(atleta.id, atleta.temporada).then(setCartao).catch(() => setCartao(null))
    api.parecidos(atleta.id, atleta.temporada).then(setParecidos).catch(() => setParecidos(null))
    api.resumoIa(atleta.id, atleta.temporada).then((r) => setResumoIa(r.texto)).catch(() => setResumoIa(''))
    api.listaCurta().then((l) => setAnotacao(l.alvos.find((x) => x.atletaId === atleta.id)?.anotacao ?? null)).catch(() => setAnotacao(null))
  }, [atleta])

  useEffect(() => {
    document.body.classList.add('com-relatorio')
    const fechar = (e: KeyboardEvent) => { if (e.key === 'Escape') { e.stopPropagation(); onFechar() } }
    window.addEventListener('keydown', fechar, true)
    return () => { document.body.classList.remove('com-relatorio'); window.removeEventListener('keydown', fechar, true) }
  }, [onFechar])

  const a = detalhe?.resumo ?? atleta
  const pronto = detalhe != null && resumoIa !== null

  function imprimir() {
    // o título vira o nome sugerido do arquivo PDF
    const antes = document.title
    document.title = `Relatório ${a.nome} ${a.temporada} - AlpaFlow Scout`
    const voltar = () => { document.title = antes; window.removeEventListener('afterprint', voltar) }
    window.addEventListener('afterprint', voltar)
    window.print()
  }

  const hoje = new Date().toLocaleDateString('pt-BR')
  const participacoes = a.minutos > 0 ? ((a.gols + a.assistencias) * 90) / a.minutos : null
  // num relatório que vai para fora, o grupo não leva o nome do fornecedor do dado
  const cartaoLimpo = cartao ? { ...cartao, blocos: cartao.blocos.map((b) => ({ ...b, nome: b.nome.replace(/\s*\(PitchAPI\)/i, '') })) } : null
  // ponto de atenção só do que a posição cobra: atacante não é cobrado por desarme, zagueiro e goleiro não por finalização
  const foraDaPosicao = a.setor === 'Ataque' ? ['Defesa'] : a.setor === 'Defesa' || a.setor === 'Goleiro' ? ['Ataque', 'Finalização'] : []
  const fortes = cartao ? cartao.blocos.flatMap((b) => b.itens).filter((i) => i.percentil != null && i.percentil >= 75).sort((x, y) => y.percentil! - x.percentil!).slice(0, 5) : []
  const atencao = cartao ? cartao.blocos.filter((b) => !foraDaPosicao.includes(b.nome)).flatMap((b) => b.itens).filter((i) => i.percentil != null && i.percentil <= 25).sort((x, y) => x.percentil! - y.percentil!).slice(0, 3) : []
  const valorItem = (v: number | null, pct: boolean) => (v == null ? '—' : pct ? `${num(v, 0)}%` : num(v))

  return createPortal(
    <div className="relatorio-camada" onClick={onFechar}>
      <div className="relatorio-barra" onClick={(e) => e.stopPropagation()}>
        <b>📄 Relatório de {a.nome}</b>
        {anotacao && <label><input type="checkbox" checked={comAnotacao} onChange={(e) => setComAnotacao(e.target.checked)} /> Incluir minha anotação da lista curta</label>}
        <span className="relatorio-dica">{pronto ? 'Em "Destino", escolha "Salvar como PDF".' : 'Montando o relatório…'}</span>
        <button className="btn prim" onClick={imprimir} disabled={!pronto}>🖨️ Salvar em PDF</button>
        <button className="btn" onClick={onFechar}>Fechar</button>
      </div>

      <article className="relatorio" onClick={(e) => e.stopPropagation()}>
        <header className="rel-cabecalho">
          <span className="rel-marca">AlpaFlow <b>Scout</b></span>
          <span>Relatório do atleta · emitido em {hoje}</span>
        </header>

        <section className="rel-identidade">
          <Retrato foto={a.foto} nome={a.nome} grande oculto={gravacao} />
          <div className="rel-id">
            <h1>{a.nome}</h1>
            <div>{a.idade} anos{a.alturaCm ? ` · ${a.alturaCm} cm` : ''}{a.nacionalidade ? ` · ${a.nacionalidade}` : ''}</div>
            <div>{a.clube} · {a.competicao} {a.temporada}</div>
            {a.funcao && <div className="rel-funcao">{a.funcao}{a.esquemaMaisComum ? ` · esquema mais usado ${a.esquemaMaisComum}` : ''}</div>}
          </div>
          <div className="rel-notas">
            {a.nota != null && <div className="rel-nota"><b>{Math.round(a.nota)}</b><span>{a.notaSerieA != null ? 'nota na liga' : 'nota geral'}</span></div>}
            {a.notaSerieA != null && <div className="rel-nota serie-a"><b>{a.notaSerieAEstimada ? '≈' : ''}{Math.round(a.notaSerieA)}</b><span>na régua da Série A</span></div>}
          </div>
        </section>

        <section className="rel-mercado">
          <span><small>Valor de mercado</small><b>{a.valorMercado ? euros(a.valorMercado) : '—'}</b></span>
          <span><small>Contrato até</small><b>{mesAno(a.contratoAte) ?? '—'}</b></span>
          <span><small>Situação</small><b>{a.situacao ?? 'no clube'}</b></span>
          {cartao?.posicaoNaNota != null && <span><small>Ranking da nota</small><b>{cartao.posicaoNaNota}º de {cartao.comparados}</b></span>}
        </section>

        <section>
          <h2>Temporada {a.temporada} na liga</h2>
          <div className="rel-numeros">
            <span><b>{a.jogos}</b>jogos ({a.titular} titular)</span>
            <span><b>{a.minutos.toLocaleString('pt-BR')}</b>minutos</span>
            <span><b>{a.gols}</b>gols</span>
            <span><b>{a.assistencias}</b>assistências</span>
            <span><b>{participacoes != null ? num(participacoes) : '—'}</b>part. em gol / 90 min</span>
            <span><b>{a.participacaoMinutos}%</b>dos minutos do clube</span>
            {detalhe && <span><b>{detalhe.cartoes.amarelos}/{detalhe.cartoes.vermelhos}</b>amarelos / vermelhos</span>}
          </div>
          {detalhe?.copas && detalhe.copas.length > 0 && (
            <p className="rel-copas">Copas: {detalhe.copas.map((c) => `${c.competicao} ${c.temporada}: ${c.jogos} jogos, ${c.gols} gols, ${c.assistencias} assist.${c.nota != null ? `, nota ${Math.round(c.nota)}` : ''}`).join(' · ')}</p>
          )}
        </section>

        <section>
          <h2>Resumo do analista</h2>
          {resumoIa === null ? <p className="rel-cinza">Escrevendo o resumo…</p> : resumoIa === '' ? <p className="rel-cinza">Resumo indisponível agora.</p> : <p>{resumoIa}</p>}
        </section>

        {(fortes.length > 0 || atencao.length > 0) && (
          <section className="rel-duas">
            <div>
              <h2>Pontos fortes</h2>
              <ul>{fortes.map((i) => <li key={i.chave}><b>{i.nome}</b>: {valorItem(i.valor, i.porcentagem)} · percentil {Math.round(i.percentil!)}{i.posicao ? ` (${i.posicao}º de ${i.total})` : ''}</li>)}</ul>
            </div>
            <div>
              <h2>Pontos de atenção</h2>
              {atencao.length === 0 ? <p className="rel-cinza">Nenhum indicador no quarto de baixo do setor.</p>
                : <ul>{atencao.map((i) => <li key={i.chave}><b>{i.nome}</b>: {valorItem(i.valor, i.porcentagem)} · percentil {Math.round(i.percentil!)}</li>)}</ul>}
            </div>
          </section>
        )}

        {cartao && (
          <section className="rel-perfil">
            <h2>Perfil de atributos</h2>
            <PerfilDePercentis cartao={cartaoLimpo!} />
          </section>
        )}

        {detalhe && (detalhe.posicoes.length > 0 || Object.keys(detalhe.funcoes).length > 0) && (
          <section className="rel-posicoes">
            <h2>Onde joga</h2>
            <div className="rel-duas">
              <div className="rel-campo"><CampoDePosicoes posicoes={detalhe.posicoes} /></div>
              <div>
                <p><b>Funções como titular:</b> {Object.entries(detalhe.funcoes).sort((x, y) => y[1] - x[1]).map(([f, n]) => `${f} (${n})`).join(', ') || '—'}</p>
                <p><b>Esquemas:</b> {Object.entries(detalhe.esquemas).sort((x, y) => y[1] - x[1]).map(([f, n]) => `${f} (${n})`).join(', ') || '—'}</p>
                <p><b>Regularidade:</b> titular em {detalhe.presenca.comoTitular} de {detalhe.presenca.jogosDoClube} jogos do clube; maior sequência de {detalhe.presenca.maiorSequencia}.</p>
                {detalhe.estilo && <p><b>Estilo:</b> {detalhe.estilo.rotulo}. {detalhe.estilo.explicacao}</p>}
              </div>
            </div>
          </section>
        )}

        {detalhe?.trajetoria && detalhe.trajetoria.clubes.length > 0 && (
          <section>
            <h2>Trajetória</h2>
            <table className="rel-tabela">
              <thead><tr><th>Clube</th><th>Temporadas</th><th>Jogos</th><th>Gols</th><th>Assist.</th></tr></thead>
              <tbody>
                {detalhe.trajetoria.clubes.map((c) => {
                  const n = c.numeros ?? []
                  const s = n.reduce((t, x) => ({ j: t.j + x.jogos, g: t.g + x.gols, a: t.a + x.assistencias }), { j: 0, g: 0, a: 0 })
                  const t = [...c.temporadas].sort((x, y) => x - y)
                  return (
                    <tr key={c.clube}>
                      <td>{c.clube}{c.selecao ? ' (seleção)' : ''}</td>
                      <td>{t.length > 1 ? `${t[0]}–${t[t.length - 1]}` : t[0] ?? '—'}</td>
                      <td>{n.length ? s.j : '—'}</td><td>{n.length ? s.g : '—'}</td><td>{n.length ? s.a : '—'}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </section>
        )}

        {parecidos && parecidos.parecidos.length > 0 && (
          <section>
            <h2>Perfis parecidos</h2>
            <table className="rel-tabela">
              <thead><tr><th>Atleta</th><th>Clube</th><th>Liga</th><th>Idade</th><th>Nota</th><th>Parecido</th></tr></thead>
              <tbody>
                {parecidos.parecidos.map((p) => (
                  <tr key={p.atleta.id}>
                    <td>{p.atleta.nome}</td><td>{p.atleta.clube}</td><td>{p.atleta.competicao} {p.atleta.temporada}</td><td>{p.atleta.idade}</td>
                    <td>{p.atleta.nota != null ? Math.round(p.atleta.notaSerieA ?? p.atleta.nota) : '—'}</td><td>{Math.round(p.semelhanca)}%</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        )}

        {comAnotacao && anotacao && (
          <section className="rel-anotacao">
            <h2>Anotação do scout</h2>
            <p>{anotacao}</p>
          </section>
        )}

        {erro && <p className="erro">{erro}</p>}

        <footer className="rel-rodape">
          Nota de 0 a 100 e percentis calculados pela AlpaFlow Scout: cada indicador por 90 minutos é comparado com os atletas do mesmo
          setor na mesma liga (450+ minutos). Atleta de liga de fora tem também a nota na régua da Série A, pelo nível da liga medido nos
          confrontos de copa. Valor de mercado é estimativa pública. Resumo do analista gerado por IA a partir das métricas.
        </footer>
      </article>
    </div>,
    document.body,
  )
}
