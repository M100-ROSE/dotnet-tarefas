# Lista de Tarefas — ASP.NET Core · M-1000

Uma API de lista de tarefas feita com **C# + ASP.NET Core (Minimal API)** no **.NET 10**, parte do portfólio de [Kaike Guerlinguer (@M100-ROSE)](https://github.com/M100-ROSE). Depois dos back-ends em Node/Fastify e Python/Flask, este projeto explora o **ecossistema .NET**: `dotnet new web`, endpoints minimalistas com `MapGet/MapPost/...`, records imutáveis e um `ConcurrentDictionary` como banco em memória.

## O que dá para fazer

- **CRUD completo** de tarefas: criar (`201 Created` com a URL do recurso), listar, ver uma, atualizar e remover (`204`).
- **Filtro por status**: `GET /tarefas?concluida=true` (ou `false`).
- **Alternar conclusão**: `PATCH /tarefas/<id>/concluir`.
- **Validação**: título obrigatório (`400` com mensagem), não encontrado (`404`).
- **Prioridade** (Baixa/Media/Alta) e **data limite** (`yyyy-MM-dd`) em cada tarefa; filtros `?prioridade=Alta`, `?busca=...` e `?vencidas=true` (pendentes com prazo passado).
- **Ordenação** com `?ordenar=prioridade` ou `?ordenar=prazo`.
- **Resumo** em `GET /tarefas/resumo`: totais, concluídas, pendentes, vencidas e contagem por prioridade.
- **Etiquetas** 🏷️: campo `etiquetas` (máx. 10, 30 caracteres cada, sem repetição) com filtro `?tag=estudo` (ignora caixa), listagem com contagem em `GET /tarefas/etiquetas` e `etiquetasDistintas` no resumo.
- **Ações em lote**: `POST /tarefas/concluir-todas` conclui todas as pendentes de uma vez; `DELETE /tarefas/concluidas` apaga todas as concluídas — ambas retornam quantas tarefas foram afetadas.
- Concorrência segura com `ConcurrentDictionary<int, Tarefa>` e records imutáveis (`with` para atualizações).

## Tecnologias

- **C# 13 / .NET 10** (SDK 10) — template `dotnet new web`
- **ASP.NET Core Minimal APIs** (`WebApplication`, `Results.*`)
- **GitHub Actions** (setup-dotnet 10, `dotnet build` e smoke test com `curl` dos endpoints)

> 💾 Os dados ficam **em memória** (somam para um estudo de API; reiniciar o servidor zera a lista). Para persistir, o próximo passo natural seria EF Core + SQLite.

## Como rodar

```bash
dotnet run            # http://localhost:5xxx (porta no output / launchSettings)
dotnet build          # compilar
```

Exemplos (após subir o servidor):

```bash
curl -X POST http://localhost:5199/tarefas -H "Content-Type: application/json" \
  -d "{\"titulo\":\"Estudar física\",\"descricao\":\"queda livre\"}"
curl http://localhost:5199/tarefas?concluida=true
curl -X PATCH http://localhost:5199/tarefas/1/concluir
```

## Estrutura

```
Program.cs               # Minimal API completa: rotas, validação e records
dotnet-tarefas.csproj    # projeto .NET 10 (Microsoft.NET.Sdk.Web)
appsettings.json         # configuração padrão do ASP.NET Core
```
