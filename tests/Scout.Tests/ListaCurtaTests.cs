using Scout.Application.Consultas;

namespace Scout.Tests;

public class ListaCurtaTests
{
    static readonly DateTime Agora = new(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc);
    static readonly DateOnly Hoje = new(2026, 12, 9);

    static JogoDoAlvo Jogo(DateTime data, bool? titular = true) => new(1, data, "Galo", "Cruzeiro", 2, 1, titular);

    [Fact]
    public void Avisa_jogo_recente_e_proximo_so_dentro_de_7_dias()
    {
        var a = ObterListaCurtaHandler.Alertas(Jogo(Agora.AddDays(-2)), Jogo(Agora.AddDays(3), null), null, null, Agora, Hoje);
        Assert.Equal(["jogou", "vai-jogar"], a.Select(x => x.Tipo));
        Assert.Contains("(titular)", a[0].Texto);
        Assert.Contains("Galo 2x1 Cruzeiro", a[0].Texto);

        var longe = ObterListaCurtaHandler.Alertas(Jogo(Agora.AddDays(-20)), Jogo(Agora.AddDays(15), null), null, null, Agora, Hoje);
        Assert.Empty(longe);
    }

    [Fact]
    public void Avisa_ultimo_ano_de_contrato_e_contrato_vencido()
    {
        Assert.Equal("contrato", Assert.Single(ObterListaCurtaHandler.Alertas(null, null, new DateOnly(2027, 6, 30), null, Agora, Hoje)).Tipo);
        Assert.Contains("terminou", Assert.Single(ObterListaCurtaHandler.Alertas(null, null, new DateOnly(2026, 6, 30), null, Agora, Hoje)).Texto);
        Assert.Empty(ObterListaCurtaHandler.Alertas(null, null, new DateOnly(2028, 12, 31), null, Agora, Hoje));
    }

    [Fact]
    public void Saiu_do_clube_vem_primeiro()
    {
        var a = ObterListaCurtaHandler.Alertas(Jogo(Agora.AddDays(-1), false), null, null, "saiu: joga pelo Fluminense desde 09/2026", Agora, Hoje);
        Assert.Equal("saiu", a[0].Tipo);
        Assert.StartsWith("Saiu", a[0].Texto);
        Assert.Contains("(entrou)", a[1].Texto);
    }
}
