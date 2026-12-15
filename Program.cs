using System.Collections.Concurrent;

// Lista de Tarefas do M-1000 — ASP.NET Core Minimal API (.NET 10)
// CRUD de tarefas em memória com prioridade, prazo, filtros, ordenação e resumo.

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// "Banco" em memória: dicionário concorrente de tarefas, seguro para requisições simultâneas.
var tarefas = new ConcurrentDictionary<int, Tarefa>();
var proximoId = 0;

string? NormalizarPrioridade(string? prioridade) =>
    prioridade?.Trim().ToLowerInvariant() switch
    {
        "alta" => "Alta",
        "media" or "média" => "Media",
        "baixa" => "Baixa",
        _ => null,
    };

bool DataValida(string? data) =>
    data is not null && DateOnly.TryParseExact(data, "yyyy-MM-dd", out _);

bool Vencida(Tarefa t) =>
    !t.Concluida
    && t.DataLimite is not null
    && DateOnly.ParseExact(t.DataLimite, "yyyy-MM-dd") < DateOnly.FromDateTime(DateTime.Today);

int PesoPrioridade(string prioridade) => prioridade switch
{
    "Alta" => 0,
    "Media" => 1,
    _ => 2,
};

// Valida título/prioridade/prazo e monta a tarefa (para POST).
Result<Tarefa> ValidarECriar(string? titulo, string? descricao, string? prioridade, string? dataLimite)
{
    if (string.IsNullOrWhiteSpace(titulo))
        return Result<Tarefa>.Falha("Informe o título da tarefa.");
    var prioridadeOk = prioridade is null ? "Media" : NormalizarPrioridade(prioridade);
    if (prioridadeOk is null)
        return Result<Tarefa>.Falha("Prioridade inválida. Use Baixa, Media ou Alta.");
    if (dataLimite is not null && !DataValida(dataLimite))
        return Result<Tarefa>.Falha("Data limite inválida. Use o formato yyyy-MM-dd.");
    return Result<Tarefa>.Ok(new Tarefa(
        ++proximoId, titulo.Trim(), (descricao ?? string.Empty).Trim(), false, prioridadeOk, dataLimite));
}

app.MapGet("/saude", () => Results.Ok(new { status = "ok", servico = "dotnet-tarefas" }));

app.MapGet("/tarefas/resumo", () =>
{
    var todas = tarefas.Values.ToList();
    return Results.Ok(new
    {
        total = todas.Count,
        concluidas = todas.Count(t => t.Concluida),
        pendentes = todas.Count(t => !t.Concluida),
        vencidas = todas.Count(Vencida),
        porPrioridade = new
        {
            Alta = todas.Count(t => t.Prioridade == "Alta"),
            Media = todas.Count(t => t.Prioridade == "Media"),
            Baixa = todas.Count(t => t.Prioridade == "Baixa"),
        },
    });
});

app.MapGet("/tarefas", (bool? concluida, string? prioridade, string? busca, bool? vencidas, string? ordenar) =>
{
    IEnumerable<Tarefa> lista = tarefas.Values;
    if (concluida.HasValue)
        lista = lista.Where(t => t.Concluida == concluida.Value);
    if (prioridade is not null && NormalizarPrioridade(prioridade) is { } p)
        lista = lista.Where(t => t.Prioridade == p);
    if (!string.IsNullOrWhiteSpace(busca))
        lista = lista.Where(t =>
            t.Titulo.Contains(busca, StringComparison.OrdinalIgnoreCase)
            || t.Descricao.Contains(busca, StringComparison.OrdinalIgnoreCase));
    if (vencidas == true)
        lista = lista.Where(Vencida);

    lista = ordenar switch
    {
        "prioridade" => lista.OrderBy(t => PesoPrioridade(t.Prioridade)).ThenBy(t => t.Id),
        "prazo" => lista.OrderBy(t => t.DataLimite ?? "9999-12-31").ThenBy(t => t.Id),
        _ => lista.OrderBy(t => t.Id),
    };
    return Results.Ok(new { tarefas = lista.ToList() });
});

app.MapGet("/tarefas/{id:int}", (int id) =>
    tarefas.TryGetValue(id, out var tarefa)
        ? Results.Ok(tarefa)
        : Results.NotFound(new { erro = "Tarefa não encontrada." }));

app.MapPost("/tarefas", (TituloRequest req) =>
{
    var resultado = ValidarECriar(req.Titulo, req.Descricao, req.Prioridade, req.DataLimite);
    if (resultado.Erro is not null)
        return Results.BadRequest(new { erro = resultado.Erro });
    tarefas[resultado.Valor!.Id] = resultado.Valor;
    return Results.Created($"/tarefas/{resultado.Valor.Id}", resultado.Valor);
});

app.MapPut("/tarefas/{id:int}", (int id, TituloRequest req) =>
{
    if (!tarefas.TryGetValue(id, out var atual))
        return Results.NotFound(new { erro = "Tarefa não encontrada." });
    if (string.IsNullOrWhiteSpace(req.Titulo))
        return Results.BadRequest(new { erro = "Informe o título da tarefa." });

    var prioridadeOk = atual.Prioridade;
    if (req.Prioridade is not null)
    {
        var normalizada = NormalizarPrioridade(req.Prioridade);
        if (normalizada is null)
            return Results.BadRequest(new { erro = "Prioridade inválida. Use Baixa, Media ou Alta." });
        prioridadeOk = normalizada;
    }
    if (req.DataLimite is not null && !DataValida(req.DataLimite))
        return Results.BadRequest(new { erro = "Data limite inválida. Use o formato yyyy-MM-dd." });

    var atualizada = atual with
    {
        Titulo = req.Titulo.Trim(),
        Descricao = (req.Descricao ?? atual.Descricao).Trim(),
        Prioridade = prioridadeOk,
        DataLimite = req.DataLimite ?? atual.DataLimite,
    };
    tarefas[id] = atualizada;
    return Results.Ok(atualizada);
});

app.MapPatch("/tarefas/{id:int}/concluir", (int id) =>
{
    if (!tarefas.TryGetValue(id, out var atual))
        return Results.NotFound(new { erro = "Tarefa não encontrada." });
    var atualizada = atual with { Concluida = !atual.Concluida };
    tarefas[id] = atualizada;
    return Results.Ok(atualizada);
});

app.MapDelete("/tarefas/{id:int}", (int id) =>
    tarefas.TryRemove(id, out _)
        ? Results.NoContent()
        : Results.NotFound(new { erro = "Tarefa não encontrada." }));

app.Run();

public record Tarefa(int Id, string Titulo, string Descricao, bool Concluida, string Prioridade, string? DataLimite);

public record TituloRequest(string? Titulo, string? Descricao, string? Prioridade, string? DataLimite);

public record Result<T>(T? Valor, string? Erro)
{
    public static Result<T> Ok(T valor) => new(valor, null);
    public static Result<T> Falha(string erro) => new(default, erro);
}
