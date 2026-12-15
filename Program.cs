using System.Collections.Concurrent;

// Lista de Tarefas do M-1000 — ASP.NET Core Minimal API (.NET 10)
// CRUD de tarefas em memória com validação, filtro e alternância de conclusão.

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// "Banco" em memória: dicionário concorrente de tarefas, seguro para requisições simultâneas.
var tarefas = new ConcurrentDictionary<int, Tarefa>();
var proximoId = 0;

Tarefa CriarTarefa(string titulo, string? descricao) =>
    new(++proximoId, titulo.Trim(), (descricao ?? string.Empty).Trim(), false);

Result<Tarefa> ValidarECriar(string? titulo, string? descricao)
{
    if (string.IsNullOrWhiteSpace(titulo))
        return Result<Tarefa>.Falha("Informe o título da tarefa.");
    return Result<Tarefa>.Ok(CriarTarefa(titulo, descricao));
}

app.MapGet("/saude", () => Results.Ok(new { status = "ok", servico = "dotnet-tarefas" }));

app.MapGet("/tarefas", (bool? concluida) =>
{
    var lista = tarefas.Values.OrderBy(t => t.Id).AsEnumerable();
    if (concluida.HasValue)
        lista = lista.Where(t => t.Concluida == concluida.Value);
    return Results.Ok(new { tarefas = lista.ToList() });
});

app.MapGet("/tarefas/{id:int}", (int id) =>
    tarefas.TryGetValue(id, out var tarefa)
        ? Results.Ok(tarefa)
        : Results.NotFound(new { erro = "Tarefa não encontrada." }));

app.MapPost("/tarefas", (TituloRequest req) =>
{
    var resultado = ValidarECriar(req.Titulo, req.Descricao);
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
    var atualizada = atual with
    {
        Titulo = req.Titulo.Trim(),
        Descricao = (req.Descricao ?? atual.Descricao).Trim(),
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

public record Tarefa(int Id, string Titulo, string Descricao, bool Concluida);

public record TituloRequest(string? Titulo, string? Descricao);

public record Result<T>(T? Valor, string? Erro)
{
    public static Result<T> Ok(T valor) => new(valor, null);
    public static Result<T> Falha(string erro) => new(default, erro);
}
