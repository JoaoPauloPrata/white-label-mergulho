# 002 · Projetos de teste (Domain, Application, Api com Testcontainers)

| Campo | Valor |
|---|---|
| Área | Backend |
| Escopo | Técnica |
| Depende de | 001 |
| Ref. Azulia | Skill `clean-architecture-dapper` §Testes |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Ter a base de testes que a skill exige, incluindo o único lugar que testa SQL de verdade.

## O que fazer

- [ ] `tests/AzuliaWhiteLabel.Domain.Tests` e `tests/AzuliaWhiteLabel.Application.Tests` (xUnit)
- [ ] `tests/AzuliaWhiteLabel.Api.Tests` com `WebApplicationFactory` + Postgres em Testcontainers
- [ ] Setup que aplica `db/migrations/*.sql` em ordem no container
- [ ] Helpers para autenticar como cada papel e cada tenant (base dos testes de isolamento, ver 021)
- [ ] Adicionar os projetos à `AzuliaWhiteLabel.sln`

## Critérios de aceite

- `dotnet test` roda os três projetos localmente (com Docker)
- Um teste de integração lê e grava no Postgres do container

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
