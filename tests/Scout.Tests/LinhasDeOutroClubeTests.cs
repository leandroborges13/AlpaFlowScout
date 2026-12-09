using System.Text.Json;
using Scout.Infrastructure.Provedor;

namespace Scout.Tests;

public class LinhasDeOutroClubeTests
{
    [Fact]
    public void Sai_quem_e_titular_num_clube_sem_estar_em_nenhuma_escalacao_dele()
    {
        // Tiquinho (390): escalado no Botafogo (120), mas o provedor também o pôs no Santos (128) com os mesmos números
        var relacionados = new HashSet<(int, int)> { (120, 390), (128, 10) };
        var jogos = new Dictionary<int, int> { [120] = 38, [128] = 38 };
        var linhas = new[] { (390, 120, 33), (390, 128, 32), (10, 128, 20), (11, 128, 0) };
        var sair = Importador.LinhasDeOutroClube(linhas, relacionados, jogos, new Dictionary<int, int>(jogos));
        Assert.Equal([(390, 128)], sair);
    }

    [Fact]
    public void Clube_com_jogo_sem_escalacao_nao_perde_ninguem()
    {
        var sair = Importador.LinhasDeOutroClube([(390, 128, 32)], [], new() { [128] = 38 }, new() { [128] = 37 });
        Assert.Empty(sair);
    }

    [Fact]
    public void Escalacao_conta_titulares_e_reservas()
    {
        var times = JsonDocument.Parse("""
            [{"team":{"id":1062},"startXI":[{"player":{"id":1}}],"substitutes":[{"player":{"id":2}}]},
             {"team":{"id":120},"startXI":[],"substitutes":[{"player":{"id":3}}]}]
            """).RootElement.EnumerateArray().ToList();
        var r = Importador.Relacionados(times).ToList();
        Assert.Single(r);
        Assert.Equal(1062, r[0].Clube);
        Assert.Equal([1, 2], r[0].Atletas);
    }
}
