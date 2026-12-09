using Scout.Application.Consultas;

namespace Scout.Tests;

public class ComparacaoTests
{
    [Fact]
    public void Vence_quem_tem_o_maior_numero_e_empate_nao_conta()
    {
        Assert.Equal(1, CompararAtletasHandler.Vencedor([0.3, 0.5, 0.1], inverso: false));
        Assert.Null(CompararAtletasHandler.Vencedor([0.5, 0.5, 0.1], inverso: false));
        Assert.Null(CompararAtletasHandler.Vencedor([0.5, null], inverso: false));
    }

    [Fact]
    public void Menos_e_melhor_quando_o_indicador_e_inverso()
    {
        Assert.Equal(2, CompararAtletasHandler.Vencedor([1.2, 0.9, 0.4], inverso: true));
    }
}
