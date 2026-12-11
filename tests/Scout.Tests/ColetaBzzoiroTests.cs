using Scout.Infrastructure.Provedor;

namespace Scout.Tests;

public class ColetaBzzoiroTests
{
    [Theory]
    [InlineData("Atletico-MG", "Atlético Mineiro", "Atlético-MG", true)]
    [InlineData("Gremio", "Grêmio", "Grêmio", true)]
    [InlineData("Atletico-MG", "Atlético Goianiense", "Atlético-GO", false)]
    [InlineData("Atletico Paranaense", "Atlético Mineiro", "Atlético-MG", false)]
    public void Liga_o_clube_pelo_nome_ou_pelo_nome_curto(string nosso, string nome, string curto, bool esperado) =>
        Assert.Equal(esperado, ColetaBzzoiro.MesmoClube(nosso, nome, curto));

    [Fact]
    public void Primeiro_de_janeiro_nao_vale_para_a_regra_dos_18()
    {
        Assert.False(ColetaBzzoiro.Confiavel(new DateOnly(2007, 1, 1)));
        Assert.True(ColetaBzzoiro.Confiavel(new DateOnly(2008, 4, 5)));
    }

    [Theory]
    [InlineData("Al-Hilal Saudi FC", "Al-Hilal", true)]
    [InlineData("Al-Faisaly FC", "Al Faisaly", true)]
    [InlineData("Al-Ahli Jeddah", "Al-Ahli", true)]
    [InlineData("NEOM", "Neom SC", true)]
    [InlineData("Al-Hilal Saudi FC", "Al-Nassr", false)]
    [InlineData("Al-Ittihad FC", "Al-Ettifaq", false)]
    public void Clube_no_jogo_pelas_palavras_sem_as_genericas(string nosso, string bzzoiro, bool esperado) =>
        Assert.Equal(esperado, ColetaBzzoiro.MesmoClubeNoJogo(nosso, bzzoiro));
}
