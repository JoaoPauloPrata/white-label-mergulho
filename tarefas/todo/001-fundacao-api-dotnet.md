# 001 · Fundação da API .NET (Clean Architecture + Dapper)

| Campo | Valor |
|---|---|
| Área | Backend |
| Escopo | Técnica |
| Depende de | — |
| Ref. Azulia | Skill `clean-architecture-dapper` (Layout, Padrões); `reference/azulia-integracao-evo/` como exemplo de API .NET já em produção |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Deixar os 4 projetos de `src/` prontos para receber features: pipeline de casos de uso, acesso a dados com Dapper e endpoints finos.

## O que fazer

- [ ] Domain: `Entity`, `Result`, `Error` e convenção de catálogo de erros (mensagens PT-BR fora do código)
- [ ] Application: Mediator, FluentValidation, `ValidationBehavior`, `UnitOfWorkBehavior`, `ITenantContext`, `ICurrentUser`, `IUnitOfWork`
- [ ] Infrastructure: `DbSession` (conexão + transação por escopo), `DapperConfiguration` (snake_case, type handlers de `DateTimeOffset`, `DateOnly`, `TimeOnly`)
- [ ] Api: `IEndpointGroup` com descoberta automática, ProblemDetails para `Result` com falha, OpenAPI, health check (`/health`)
- [ ] Configuração por variáveis de ambiente (connection string, CORS do frontend); `.env` fora do repo
- [ ] Hora de parede (`time` sem fuso) mapeada como `TimeOnly`, nunca convertida com fuso (armadilha 3 do `reference/azulia-integracao-evo/AGENTS.md`)
- [ ] Pacotes Microsoft/Npgsql fixados em 10.x

## Critérios de aceite

- `dotnet build` e `dotnet test` verdes
- Um endpoint de exemplo percorre Api → Application → Infrastructure com transação aberta/commitada pelo pipeline
- Nenhuma referência a Dapper/Npgsql fora do Infrastructure

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
