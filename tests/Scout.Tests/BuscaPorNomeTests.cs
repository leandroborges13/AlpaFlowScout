using Scout.Application.Consultas;

namespace Scout.Tests;

public class BuscaPorNomeTests
{
    [Fact]
    public void Primeiro_nome_completo_acha_o_cadastro_pela_inicial()
    {
        // "Kauã Pascini" empatava com todo Kauã do banco; a inicial do cadastro e o sobrenome desempatam
        var pascini = BuscaPorNome.PontuarAtleta("Kauã Pascini", "K. Pascini", null);
        var outroKaua = BuscaPorNome.PontuarAtleta("Kauã Pascini", "Kauã", "Kauã Pereira da Rocha");
        Assert.True(pascini > outroKaua);
        Assert.True(BuscaPorNome.PontuarAtleta("Tomás Cuello", "T. Cuello", "Tomás Cuello") > BuscaPorNome.PontuarAtleta("Tomás Cuello", "Tomás Pérez", null));
    }

    [Fact]
    public void Nome_sem_relacao_nao_pontua()
    {
        Assert.Equal(0, BuscaPorNome.PontuarAtleta("Hulk", "K. Pascini", null));
    }

    [Theory]
    [InlineData("João Marcelo", new[] { "João Marcelo" })]          // o Markelo, uma letra diferente e do mesmo clube, fica de fora
    [InlineData("Jahnoah Markelo", new[] { "J. Markelo" })]
    [InlineData("Luciano Gandou", new[] { "Luciano Gondou" })]      // erro de digitação continua achando
    [InlineData("Marcelo", new[] { "João Marcelo", "J. Markelo" })] // só um nome: segue tolerante, com a ficha de cada um
    public void Quem_tem_o_nome_inteiro_tira_o_parecido_da_lista(string busca, string[] esperados)
    {
        (string Nome, string? Completo)[] base_ = [("J. Markelo", "Jahnoah Guevara Markelo"), ("João Marcelo", "João Marcelo Soares de Freitas"), ("Luciano Gondou", "Luciano Gondou"), ("Luciano", "Luciano da Rocha Neves")];
        Assert.Equal(esperados.Order(), BuscaPorNome.MelhoresAtletas(base_, busca, a => a.Nome, a => a.Completo).Select(x => x.Item.Nome).Order());
    }
}
