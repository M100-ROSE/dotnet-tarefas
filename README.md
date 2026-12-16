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
- **Relatório semanal** em `GET /relatorios/semanal` (ver Novidades).

## Novidades

### Prioridade, vencimento e datas da tarefa

- **`prioridade`**: `baixa`, `media` ou `alta` (caixa e acento ignorados na entrada — `ALTA`, `média` funcionam), padrão `media`. Valor inválido retorna `400` com `{"erro":"Prioridade inválida. Use Baixa, Media ou Alta."}`. Na resposta, a prioridade sai normalizada como `Baixa`/`Media`/`Alta`.
- **`vencimento`**: prazo opcional no formato `yyyy-MM-dd`, campo novo que é **alias de `dataLimite`** (o campo que já existia). Os dois nomes são aceitos na entrada (criação e `PUT`), e a resposta traz os dois com o mesmo valor (`null` quando a tarefa não tem prazo). Se os dois vierem preenchidos, `dataLimite` tem precedência. Formato inválido retorna `400`.
- **`criadaEm`** (data de criação, `yyyy-MM-dd`) e **`concluidaEm`** (data da conclusão, `null` enquanto pendente; volta a `null` se a tarefa for reaberta) passaram a fazer parte da resposta — campos aditivos, os atuais não mudaram.

```bash
curl -X POST http://localhost:5199/tarefas -H "Content-Type: application/json" \
  -d '{"titulo":"Entregar relatório","prioridade":"alta","vencimento":"2026-12-31"}'
# 201 -> {"id":1,"titulo":"Entregar relatório","descricao":"","concluida":false,
#         "prioridade":"Alta","dataLimite":"2026-12-31","etiquetas":[],
#         "criadaEm":"2026-12-15","concluidaEm":null,"vencimento":"2026-12-31"}
```

### Filtros combinados na listagem

`GET /tarefas` aceita combinar `concluida`, `prioridade`, `vencidas`, `busca` e os filtros que já existiam (`tag`, `ordenar`). `vencidas=true` significa pendente com vencimento anterior a hoje. Prioridade inválida no filtro também retorna `400` (antes era ignorada).

```bash
curl "http://localhost:5199/tarefas?vencidas=true&prioridade=alta&busca=relat&concluida=false"
```

### Relatório semanal — `GET /relatorios/semanal`

Aceita `?data=AAAA-MM-DD` (alias `?dataReferencia=`); sem data, usa hoje. A semana é de **segunda a domingo** da data informada, e a data inválida retorna `400`. Contagens:

- `criadas` / `concluidas`: tarefas cuja `criadaEm` / `concluidaEm` cai dentro da semana;
- `vencidas`: não concluídas com vencimento até o fim da semana (vencimento na semana ou antes dela);
- `porPrioridade`: criadas na semana, por prioridade; `porPrioridadeVencidas`: as vencidas acima, por prioridade.

O cálculo das datas (início/fim da semana, inclusive virada de mês/ano) fica na função pura `CalculadoraRelatorioSemanal.SemanaDe`/`Gerar` em `RelatorioSemanal.cs`, coberta por testes unitários.

```bash
curl "http://localhost:5199/relatorios/semanal?data=2026-12-15"
# 200 -> {"data":"2026-12-15","inicio":"2026-12-14","fim":"2026-12-20",
#         "criadas":3,"concluidas":1,"vencidas":1,
#         "porPrioridade":{"alta":1,"media":2,"baixa":0},
#         "porPrioridadeVencidas":{"alta":1,"media":0,"baixa":0}}
```

### Testes

```bash
dotnet test   # xUnit: unitários do relatório + integração HTTP da API (33 testes)
```

## Tecnologias

- **C# 13 / .NET 10** (SDK 10) — template `dotnet new web`
- **ASP.NET Core Minimal APIs** (`WebApplication`, `Results.*`)
- **GitHub Actions** (setup-dotnet 10, `dotnet build`, `dotnet test` e smoke test com `curl` dos endpoints)
- **xUnit** (`dotnet-tarefas.Tests`, via `Microsoft.AspNetCore.Mvc.Testing`) — testes unitários do relatório semanal e de integração da API

> 💾 Os dados ficam **em memória** (somam para um estudo de API; reiniciar o servidor zera a lista). Para persistir, o próximo passo natural seria EF Core + SQLite.

## Como rodar

```bash
dotnet run            # http://localhost:5xxx (porta no output / launchSettings)
dotnet build          # compilar (API + testes, via solution)
dotnet test           # rodar os testes xUnit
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
Program.cs                  # Minimal API completa: rotas, validação e records
RelatorioSemanal.cs         # cálculo puro do relatório semanal (segunda–domingo)
dotnet-tarefas.csproj       # projeto .NET 10 (Microsoft.NET.Sdk.Web)
dotnet-tarefas.sln          # solution (API + testes) p/ `dotnet test` na raiz
dotnet-tarefas.Tests/       # testes xUnit: unitários do relatório e integração HTTP
appsettings.json            # configuração padrão do ASP.NET Core
```
