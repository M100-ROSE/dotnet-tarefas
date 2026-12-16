// Relatório semanal (segunda a domingo) — cálculo puro, sem HTTP nem relógio.
// As datas de referência entram por parâmetro para o cálculo ser testável em qualquer dia.

public record ContagemPorPrioridade(int Alta, int Media, int Baixa);

// PorPrioridade: contagem das tarefas criadas na semana, por prioridade.
// PorPrioridadeVencidas: contagem das vencidas do relatório (ver CalculadoraRelatorioSemanal.Gerar), por prioridade.
public record RelatorioSemanal(
    DateOnly Data,
    DateOnly Inicio,
    DateOnly Fim,
    int Criadas,
    int Concluidas,
    int Vencidas,
    ContagemPorPrioridade PorPrioridade,
    ContagemPorPrioridade PorPrioridadeVencidas);

public static class CalculadoraRelatorioSemanal
{
    // Segunda e domingo da semana que contém a data de referência.
    // DayOfWeek: domingo = 0, ..., sábado = 6; somar 6 e reduzir mod 7 dá quantos dias
    // já passaram desde a segunda-feira (segunda = 0, ..., domingo = 6).
    public static (DateOnly Inicio, DateOnly Fim) SemanaDe(DateOnly referencia)
    {
        var diasDesdeSegunda = ((int)referencia.DayOfWeek + 6) % 7;
        var inicio = referencia.AddDays(-diasDesdeSegunda);
        return (inicio, inicio.AddDays(6));
    }

    // Criadas/concluídas contam pela data em que foram criadas/concluídas (dentro da semana).
    // Vencidas: não concluídas com vencimento (dataLimite) até o fim da semana — na semana ou antes dela.
    public static RelatorioSemanal Gerar(IEnumerable<Tarefa> tarefas, DateOnly referencia)
    {
        var (inicio, fim) = SemanaDe(referencia);
        var lista = tarefas.ToList();

        var criadas = lista.Where(t => t.CriadaEm >= inicio && t.CriadaEm <= fim).ToList();
        var concluidas = lista.Count(t =>
            t.ConcluidaEm is { } concluidaEm && concluidaEm >= inicio && concluidaEm <= fim);
        var vencidas = lista.Where(t =>
            !t.Concluida
            && t.DataLimite is not null
            && DateOnly.TryParseExact(t.DataLimite, "yyyy-MM-dd", out var vencimento)
            && vencimento <= fim).ToList();

        return new RelatorioSemanal(
            referencia,
            inicio,
            fim,
            criadas.Count,
            concluidas,
            vencidas.Count,
            ContarPorPrioridade(criadas),
            ContarPorPrioridade(vencidas));
    }

    private static ContagemPorPrioridade ContarPorPrioridade(IEnumerable<Tarefa> tarefas)
    {
        var lista = tarefas.ToList();
        return new ContagemPorPrioridade(
            lista.Count(t => t.Prioridade == "Alta"),
            lista.Count(t => t.Prioridade == "Media"),
            lista.Count(t => t.Prioridade == "Baixa"));
    }
}
