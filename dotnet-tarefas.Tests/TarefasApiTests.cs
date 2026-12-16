using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace dotnet_tarefas.Tests;

// Testes de integração HTTP: cada teste sobe uma fábrica nova (memória zerada).
public class TarefasApiTests
{
    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> Ler(HttpResponseMessage resposta)
    {
        var texto = await resposta.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(texto))
            return (resposta.StatusCode, default);
        // Clone: o JsonElement sobrevive ao fim do documento.
        return (resposta.StatusCode, JsonDocument.Parse(texto).RootElement.Clone());
    }

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> Post(HttpClient client, object payload) =>
        await Ler(await client.PostAsJsonAsync("/tarefas", payload));

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> Get(HttpClient client, string url) =>
        await Ler(await client.GetAsync(url));

    private static string? Texto(JsonElement elemento, string propriedade) =>
        elemento.TryGetProperty(propriedade, out var valor) && valor.ValueKind != JsonValueKind.Null
            ? valor.ToString()
            : null;

    private static List<string> Titulos(JsonElement corpo) =>
        corpo.GetProperty("tarefas").EnumerateArray().Select(t => t.GetProperty("titulo").GetString()!).ToList();

    [Fact]
    public async Task Post_SemPrioridadeNemVencimento_UsaMediaENulo()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var (status, corpo) = await Post(client, new { titulo = "Estudar física" });

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal("Media", Texto(corpo, "prioridade"));
        Assert.Null(Texto(corpo, "dataLimite"));
        Assert.Null(Texto(corpo, "vencimento"));
        Assert.False(corpo.GetProperty("concluida").GetBoolean());
        Assert.Equal(DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"), Texto(corpo, "criadaEm"));
    }

    [Theory]
    [InlineData("alta", "Alta")]
    [InlineData("ALTA", "Alta")]
    [InlineData("média", "Media")]
    [InlineData(" media ", "Media")]
    [InlineData("Baixa", "Baixa")]
    public async Task Post_PrioridadeInformada_Normaliza(string prioridadeInformada, string esperada)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var (status, corpo) = await Post(client, new { titulo = "Tarefa", prioridade = prioridadeInformada });

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(esperada, Texto(corpo, "prioridade"));
    }

    [Fact]
    public async Task Post_PrioridadeInvalida_Retorna400()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var (status, corpo) = await Post(client, new { titulo = "Tarefa", prioridade = "urgente" });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("Prioridade inválida", Texto(corpo, "erro"));
    }

    [Theory]
    [InlineData("15/12/2026")]
    [InlineData("2026-13-01")]
    [InlineData("2026-02-30")]
    [InlineData("ontem")]
    public async Task Post_DataLimiteInvalida_Retorna400(string dataLimite)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var (status, corpo) = await Post(client, new { titulo = "Tarefa", dataLimite });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("yyyy-MM-dd", Texto(corpo, "erro"));
    }

    [Fact]
    public async Task Post_VencimentoAlias_CriaComVencimento()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var (status, corpo) = await Post(client, new { titulo = "Tarefa", vencimento = "2026-12-31" });

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal("2026-12-31", Texto(corpo, "dataLimite"));
        Assert.Equal("2026-12-31", Texto(corpo, "vencimento"));
    }

    [Fact]
    public async Task Post_VencimentoAliasInvalido_Retorna400()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var (status, corpo) = await Post(client, new { titulo = "Tarefa", vencimento = "31-12-2026" });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("yyyy-MM-dd", Texto(corpo, "erro"));
    }

    [Fact]
    public async Task Put_AtualizaPrioridadeEVencimentoEValidaAsNovosValores()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var (_, criada) = await Post(client, new { titulo = "Original" });
        var id = criada.GetProperty("id").GetInt32();

        var putValido = await client.PutAsJsonAsync($"/tarefas/{id}",
            new { titulo = "Atualizada", prioridade = "baixa", vencimento = "2027-02-01" });
        var (_, atualizada) = await Ler(putValido);
        Assert.Equal(HttpStatusCode.OK, putValido.StatusCode);
        Assert.Equal("Baixa", Texto(atualizada, "prioridade"));
        Assert.Equal("2027-02-01", Texto(atualizada, "vencimento"));

        var putPrioridadeInvalida = await client.PutAsJsonAsync($"/tarefas/{id}",
            new { titulo = "Atualizada", prioridade = "urgente" });
        Assert.Equal(HttpStatusCode.BadRequest, putPrioridadeInvalida.StatusCode);

        var putDataInvalida = await client.PutAsJsonAsync($"/tarefas/{id}",
            new { titulo = "Atualizada", dataLimite = "01/02/2027" });
        Assert.Equal(HttpStatusCode.BadRequest, putDataInvalida.StatusCode);
    }

    [Fact]
    public async Task Get_FiltrosVencidasBuscaPrioridadeEConcluidaCombinam()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        await Post(client, new { titulo = "Relatorio vencido", descricao = "prova", prioridade = "alta", dataLimite = "2020-01-01" });
        await Post(client, new { titulo = "Relatorio futuro", prioridade = "alta", dataLimite = "2999-01-01" });
        var (_, concluidaVencida) = await Post(client, new { titulo = "Antiga concluida", prioridade = "baixa", dataLimite = "2020-01-01" });
        var idConcluida = concluidaVencida.GetProperty("id").GetInt32();
        var patch = await client.PatchAsync($"/tarefas/{idConcluida}/concluir", null);
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        await Post(client, new { titulo = "Sem prazo", descricao = "relatorio de laboratorio" });

        Assert.Equal(["Relatorio vencido"], Titulos((await Get(client, "/tarefas?vencidas=true")).Corpo));
        Assert.Equal(["Relatorio futuro", "Relatorio vencido", "Sem prazo"],
            Titulos((await Get(client, "/tarefas?busca=RELATORIO")).Corpo).OrderBy(t => t).ToList());
        Assert.Equal(["Relatorio vencido"],
            Titulos((await Get(client, "/tarefas?vencidas=true&prioridade=alta&busca=relat")).Corpo));
        Assert.Equal(["Antiga concluida"], Titulos((await Get(client, "/tarefas?concluida=true")).Corpo));
        Assert.Equal(["Relatorio futuro", "Relatorio vencido"],
            Titulos((await Get(client, "/tarefas?prioridade=ALTA")).Corpo).OrderBy(t => t).ToList());

        var (statusPrioridadeInvalida, corpoPrioridadeInvalida) = await Get(client, "/tarefas?prioridade=inexistente");
        Assert.Equal(HttpStatusCode.BadRequest, statusPrioridadeInvalida);
        Assert.Contains("Prioridade inválida", Texto(corpoPrioridadeInvalida, "erro"));
    }

    [Fact]
    public async Task RelatorioSemanal_SemData_UsaHojeESemanaAtual()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        // Vencida (prazo passado) e outra concluída hoje: ambas criadas hoje.
        await Post(client, new { titulo = "Vencida", prioridade = "alta", dataLimite = "2020-01-01" });
        var (_, paraConcluir) = await Post(client, new { titulo = "Concluida hoje" });
        await client.PatchAsync($"/tarefas/{paraConcluir.GetProperty("id").GetInt32()}/concluir", null);

        var (status, corpo) = await Get(client, "/relatorios/semanal");

        Assert.Equal(HttpStatusCode.OK, status);
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var inicio = DateOnly.ParseExact(Texto(corpo, "inicio")!, "yyyy-MM-dd");
        var fim = DateOnly.ParseExact(Texto(corpo, "fim")!, "yyyy-MM-dd");
        Assert.Equal(hoje.ToString("yyyy-MM-dd"), Texto(corpo, "data"));
        Assert.Equal(DayOfWeek.Monday, inicio.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, fim.DayOfWeek);
        Assert.True(inicio <= hoje && hoje <= fim);
        Assert.Equal(2, corpo.GetProperty("criadas").GetInt32());
        Assert.Equal(1, corpo.GetProperty("concluidas").GetInt32());
        Assert.Equal(1, corpo.GetProperty("vencidas").GetInt32());
        Assert.Equal(1, corpo.GetProperty("porPrioridade").GetProperty("alta").GetInt32());
        Assert.Equal(1, corpo.GetProperty("porPrioridade").GetProperty("media").GetInt32());
        Assert.Equal(1, corpo.GetProperty("porPrioridadeVencidas").GetProperty("alta").GetInt32());
    }

    [Theory]
    [InlineData("2027-01-01", "2026-12-28", "2027-01-03")]
    [InlineData("2026-11-01", "2026-10-26", "2026-11-01")]
    [InlineData("2026-12-20", "2026-12-14", "2026-12-20")]
    public async Task RelatorioSemanal_ComData_DevolveSemanaDaData(string data, string inicio, string fim)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var (status, corpo) = await Get(client, $"/relatorios/semanal?data={data}");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(data, Texto(corpo, "data"));
        Assert.Equal(inicio, Texto(corpo, "inicio"));
        Assert.Equal(fim, Texto(corpo, "fim"));
        Assert.Equal(0, corpo.GetProperty("criadas").GetInt32());
    }

    [Theory]
    [InlineData("2026-13-01")]
    [InlineData("15-12-2026")]
    [InlineData("ontem")]
    public async Task RelatorioSemanal_DataInvalida_Retorna400(string data)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var (status, corpo) = await Get(client, $"/relatorios/semanal?data={data}");

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("yyyy-MM-dd", Texto(corpo, "erro"));
    }
}
