namespace dotnet_tarefas.Tests;

// Testes puros da calculadora do relatório semanal (sem HTTP): datas e contagens.
public class RelatorioSemanalTests
{
    private static DateOnly Data(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");

    private static Tarefa Nova(
        int id,
        string prioridade,
        string? dataLimite,
        string criadaEm,
        string? concluidaEm = null,
        bool concluida = false) =>
        new(id, $"Tarefa {id}", string.Empty, concluida, prioridade, dataLimite, [],
            Data(criadaEm), concluidaEm is null ? null : Data(concluidaEm));

    // Segunda–domingo da data de referência, incluindo viradas de mês/ano.
    [Theory]
    [InlineData("2026-12-14", "2026-12-14", "2026-12-20")] // segunda
    [InlineData("2026-12-15", "2026-12-14", "2026-12-20")] // terça
    [InlineData("2026-12-20", "2026-12-14", "2026-12-20")] // domingo
    [InlineData("2026-12-31", "2026-12-28", "2027-01-03")] // quinta, semana vira o ano
    [InlineData("2027-01-01", "2026-12-28", "2027-01-03")] // sexta, outra semana vira o ano
    [InlineData("2027-01-03", "2026-12-28", "2027-01-03")] // domingo já em 2027
    [InlineData("2026-11-01", "2026-10-26", "2026-11-01")] // domingo, semana começa em outubro
    [InlineData("2026-12-01", "2026-11-30", "2026-12-06")] // dia 1º, semana começa em novembro
    public void SemanaDe_DevolveSegundaEDomingoDaSemana(string referencia, string inicio, string fim)
    {
        var (inicioCalculado, fimCalculado) = CalculadoraRelatorioSemanal.SemanaDe(Data(referencia));

        Assert.Equal(DayOfWeek.Monday, inicioCalculado.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, fimCalculado.DayOfWeek);
        Assert.Equal(Data(inicio), inicioCalculado);
        Assert.Equal(Data(fim), fimCalculado);
    }

    // Semana de 2026-12-15: segunda 2026-12-14 a domingo 2026-12-20.
    [Fact]
    public void Gerar_ContaCriadasConcluidasEVencidasNaSemana()
    {
        var tarefas = new[]
        {
            // Criada no início da semana; vence no domingo -> criada e vencida (vencimento <= fim).
            Nova(1, "Alta", "2026-12-20", "2026-12-14"),
            // Criada no domingo; venceu antes da semana -> criada e vencida.
            Nova(2, "Baixa", "2026-12-13", "2026-12-20"),
            // Criada antes da semana; concluída nela -> só concluída.
            Nova(3, "Media", null, "2026-12-13", "2026-12-15", concluida: true),
            // Criada depois da semana, mas já vencida (vencimento antes do fim) -> só vencida.
            Nova(4, "Alta", "2026-12-10", "2026-12-21"),
            // Criada e concluída na semana; vencida mas concluída -> não conta como vencida.
            Nova(5, "Media", "2026-12-01", "2026-12-15", "2026-12-16", concluida: true),
            // Criada na semana; vence depois do domingo -> só criada.
            Nova(6, "Baixa", "2026-12-21", "2026-12-15"),
            // Concluída antes da semana e criada depois -> não conta em nada.
            Nova(7, "Alta", "2027-01-10", "2026-12-21", "2026-12-13", concluida: true),
        };

        var relatorio = CalculadoraRelatorioSemanal.Gerar(tarefas, Data("2026-12-15"));

        Assert.Equal(Data("2026-12-15"), relatorio.Data);
        Assert.Equal(Data("2026-12-14"), relatorio.Inicio);
        Assert.Equal(Data("2026-12-20"), relatorio.Fim);
        Assert.Equal(4, relatorio.Criadas);
        Assert.Equal(2, relatorio.Concluidas);
        Assert.Equal(3, relatorio.Vencidas);
        // PorPrioridade = criadas na semana (ids 1, 2, 5, 6).
        Assert.Equal(new ContagemPorPrioridade(Alta: 1, Media: 1, Baixa: 2), relatorio.PorPrioridade);
        // PorPrioridadeVencidas = vencidas do relatório (ids 1, 2, 4).
        Assert.Equal(new ContagemPorPrioridade(Alta: 2, Media: 0, Baixa: 1), relatorio.PorPrioridadeVencidas);
    }

    [Fact]
    public void Gerar_SemTarefas_DevolveZeros()
    {
        var relatorio = CalculadoraRelatorioSemanal.Gerar([], Data("2027-01-01"));

        Assert.Equal(Data("2026-12-28"), relatorio.Inicio);
        Assert.Equal(Data("2027-01-03"), relatorio.Fim);
        Assert.Equal(0, relatorio.Criadas);
        Assert.Equal(0, relatorio.Concluidas);
        Assert.Equal(0, relatorio.Vencidas);
        Assert.Equal(new ContagemPorPrioridade(0, 0, 0), relatorio.PorPrioridade);
        Assert.Equal(new ContagemPorPrioridade(0, 0, 0), relatorio.PorPrioridadeVencidas);
    }

    [Fact]
    public void Gerar_DataLimiteInvalidaArmazenada_NaoContaComoVencidaNemQuebra()
    {
        var tarefas = new[] { Nova(1, "Alta", "2026-13-99", "2026-12-15") };

        var relatorio = CalculadoraRelatorioSemanal.Gerar(tarefas, Data("2026-12-15"));

        Assert.Equal(1, relatorio.Criadas);
        Assert.Equal(0, relatorio.Vencidas);
    }
}
