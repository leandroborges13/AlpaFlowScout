namespace Scout.Domain;

/// <summary>
/// Um alvo na lista curta de um usuário (backlog item 26, tela 4): o atleta, a posição do time sombra em que ele entra, a ordem
/// (1 = 1ª opção, 2 = 2ª, 3 = 3ª; 0 = só observado) e a anotação livre do usuário. Um por usuário e atleta.
/// </summary>
public class AlvoDaLista
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public int AtletaId { get; set; }
    public string Posicao { get; set; } = "";
    public int Ordem { get; set; }
    public string? Anotacao { get; set; }
    public DateTime CriadoEm { get; set; }
    public DateTime AtualizadoEm { get; set; }

    /// <summary>As posições do time sombra, na ordem do campo (4-3-3, de trás para frente).</summary>
    public static readonly string[] Posicoes =
        ["Goleiro", "Lateral direito", "Zagueiro", "Lateral esquerdo", "Volante", "Meia", "Ponta direita", "Centroavante", "Ponta esquerda"];
}
