using System.Collections.Concurrent;

// Lista de Tarefas do M-1000 — ASP.NET Core Minimal API (.NET 10)
// CRUD de tarefas em memória com prioridade, prazo/vencimento, etiquetas, filtros, ordenação, resumo, relatório semanal e ações em lote.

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

string[] NormalizarEtiquetas(string[]? etiquetas)
{
    if (etiquetas is null) return [];
    var vistas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var resultado = new List<string>();
    foreach (var item in etiquetas)
    {
        var limpa = item?.Trim() ?? string.Empty;
        if (limpa.Length > 0 && vistas.Add(limpa))
            resultado.Add(limpa);
    }
    return [.. resultado];
}

// Valida título/prioridade/prazo/etiquetas e monta a tarefa (para POST).
Result<Tarefa> ValidarECriar(string? titulo, string? descricao, string? prioridade, string? dataLimite, string[]? etiquetas)
{
    if (string.IsNullOrWhiteSpace(titulo))
        return Result<Tarefa>.Falha("Informe o título da tarefa.");
    var prioridadeOk = prioridade is null ? "Media" : NormalizarPrioridade(prioridade);
    if (prioridadeOk is null)
        return Result<Tarefa>.Falha("Prioridade inválida. Use Baixa, Media ou Alta.");
    if (dataLimite is not null && !DataValida(dataLimite))
        return Result<Tarefa>.Falha("Data limite inválida. Use o formato yyyy-MM-dd.");
    if (etiquetas is { Length: > 10 })
        return Result<Tarefa>.Falha("No máximo 10 etiquetas por tarefa.");
    var etiquetasOk = NormalizarEtiquetas(etiquetas);
    if (etiquetasOk.Any(e => e.Length > 30))
        return Result<Tarefa>.Falha("Cada etiqueta pode ter no máximo 30 caracteres.");
    return Result<Tarefa>.Ok(new Tarefa(
        ++proximoId, titulo.Trim(), (descricao ?? string.Empty).Trim(), false, prioridadeOk, dataLimite, etiquetasOk,
        DateOnly.FromDateTime(DateTime.Today), null));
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
        etiquetasDistintas = todas
            .SelectMany(t => t.Etiquetas)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count(),
    });
});

// Relatório da semana (segunda a domingo) da data informada; sem data, usa hoje.
// Aceita ?data=AAAA-MM-DD (alias ?dataReferencia=) e responde 400 para formato inválido.
app.MapGet("/relatorios/semanal", (string? data, string? dataReferencia) =>
{
    var referenciaTexto = !string.IsNullOrWhiteSpace(data) ? data.Trim() : dataReferencia?.Trim();
    if (string.IsNullOrWhiteSpace(referenciaTexto))
        return Results.Ok(CalculadoraRelatorioSemanal.Gerar(tarefas.Values, DateOnly.FromDateTime(DateTime.Today)));
    if (!DateOnly.TryParseExact(referenciaTexto, "yyyy-MM-dd", out var referencia))
        return Results.BadRequest(new { erro = "Data inválida. Use o formato yyyy-MM-dd." });
    return Results.Ok(CalculadoraRelatorioSemanal.Gerar(tarefas.Values, referencia));
});

app.MapGet("/tarefas/etiquetas", () =>
{
    var contagem = tarefas.Values
        .SelectMany(t => t.Etiquetas)
        .GroupBy(e => e, StringComparer.OrdinalIgnoreCase)
        .Select(g => new { etiqueta = g.Key, total = g.Count() })
        .OrderBy(x => x.etiqueta, StringComparer.OrdinalIgnoreCase)
        .ToList();
    return Results.Ok(new { etiquetas = contagem });
});

app.MapPost("/tarefas/concluir-todas", () =>
{
    var alteradas = 0;
    foreach (var atual in tarefas.Values)
    {
        if (atual.Concluida) continue;
        tarefas[atual.Id] = atual with { Concluida = true, ConcluidaEm = DateOnly.FromDateTime(DateTime.Today) };
        alteradas++;
    }
    return Results.Ok(new { concluidas = alteradas });
});

app.MapDelete("/tarefas/concluidas", () =>
{
    var removidas = 0;
    foreach (var atual in tarefas.Values)
    {
        if (atual.Concluida && tarefas.TryRemove(atual.Id, out _))
            removidas++;
    }
    return Results.Ok(new { removidas });
});

app.MapGet("/tarefas", (bool? concluida, string? prioridade, string? busca, bool? vencidas, string? ordenar, string? tag) =>
{
    IEnumerable<Tarefa> lista = tarefas.Values;
    if (concluida.HasValue)
        lista = lista.Where(t => t.Concluida == concluida.Value);
    if (!string.IsNullOrWhiteSpace(tag))
        lista = lista.Where(t => t.Etiquetas.Any(e => string.Equals(e, tag.Trim(), StringComparison.OrdinalIgnoreCase)));
    if (!string.IsNullOrWhiteSpace(prioridade))
    {
        var p = NormalizarPrioridade(prioridade);
        if (p is null)
            return Results.BadRequest(new { erro = "Prioridade inválida. Use Baixa, Media ou Alta." });
        lista = lista.Where(t => t.Prioridade == p);
    }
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
    // "vencimento" é alias de "dataLimite" (o prazo); dataLimite tem precedência se ambos vierem.
    var resultado = ValidarECriar(req.Titulo, req.Descricao, req.Prioridade, req.DataLimite ?? req.Vencimento, req.Etiquetas);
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
    var dataLimiteInformada = req.DataLimite ?? req.Vencimento;
    if (dataLimiteInformada is not null && !DataValida(dataLimiteInformada))
        return Results.BadRequest(new { erro = "Data limite inválida. Use o formato yyyy-MM-dd." });
    if (req.Etiquetas is { Length: > 10 })
        return Results.BadRequest(new { erro = "No máximo 10 etiquetas por tarefa." });
    var etiquetasOk = NormalizarEtiquetas(req.Etiquetas);
    if (etiquetasOk.Any(e => e.Length > 30))
        return Results.BadRequest(new { erro = "Cada etiqueta pode ter no máximo 30 caracteres." });

    var atualizada = atual with
    {
        Titulo = req.Titulo.Trim(),
        Descricao = (req.Descricao ?? atual.Descricao).Trim(),
        Prioridade = prioridadeOk,
        DataLimite = dataLimiteInformada ?? atual.DataLimite,
        Etiquetas = req.Etiquetas is null ? atual.Etiquetas : etiquetasOk,
    };
    tarefas[id] = atualizada;
    return Results.Ok(atualizada);
});

app.MapPatch("/tarefas/{id:int}/concluir", (int id) =>
{
    if (!tarefas.TryGetValue(id, out var atual))
        return Results.NotFound(new { erro = "Tarefa não encontrada." });
    var concluindo = !atual.Concluida;
    var atualizada = atual with
    {
        Concluida = concluindo,
        ConcluidaEm = concluindo ? DateOnly.FromDateTime(DateTime.Today) : null,
    };
    tarefas[id] = atualizada;
    return Results.Ok(atualizada);
});

app.MapDelete("/tarefas/{id:int}", (int id) =>
    tarefas.TryRemove(id, out _)
        ? Results.NoContent()
        : Results.NotFound(new { erro = "Tarefa não encontrada." }));

app.Run();

public record Tarefa(
    int Id,
    string Titulo,
    string Descricao,
    bool Concluida,
    string Prioridade,
    string? DataLimite,
    string[] Etiquetas,
    DateOnly CriadaEm = default,
    DateOnly? ConcluidaEm = null)
{
    // Alias de DataLimite (o vencimento/prazo da tarefa), só de leitura.
    public string? Vencimento => DataLimite;
}

public record TituloRequest(string? Titulo, string? Descricao, string? Prioridade, string? DataLimite, string[]? Etiquetas, string? Vencimento = null);

public record Result<T>(T? Valor, string? Erro)
{
    public static Result<T> Ok(T valor) => new(valor, null);
    public static Result<T> Falha(string erro) => new(default, erro);
}

// Visível para os testes de integração (WebApplicationFactory<Program>).
public partial class Program { }
