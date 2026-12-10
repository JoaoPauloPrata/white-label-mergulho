# 002 · Projetos de teste (Domain, Application, Api com Testcontainers)

| Campo | Valor |
|---|---|
| Área | Backend |
| Escopo | Técnica |
| Depende de | 001 |
| Ref. Azulia | Skill `clean-architecture-dapper` §Testes |
| Branch | `feat/002-test-projects` |
| Início | 2026-12-09 |
| Conclusão | 2026-12-09 |

## Objetivo

Ter a base de testes que a skill exige, incluindo o único lugar que testa SQL de verdade.

## O que fazer

- [x] `tests/AzuliaWhiteLabel.Domain.Tests` e `tests/AzuliaWhiteLabel.Application.Tests` (xUnit)
- [x] `tests/AzuliaWhiteLabel.Api.Tests` com `WebApplicationFactory` + Postgres em Testcontainers
- [x] Setup que aplica `db/migrations/*.sql` em ordem no container
- [ ] ~~Helpers para autenticar como cada papel e cada tenant~~ → movido para a 005 (ver notas)
- [x] Adicionar os projetos à `AzuliaWhiteLabel.sln`

## Critérios de aceite

- `dotnet test` roda os três projetos localmente (com Docker)
- Um teste de integração lê e grava no Postgres do container

## Pontos em aberto

Nenhum.

## Notas de execução

- Os três projetos e a entrada na `.sln` já tinham vindo da 001; aqui entrou a parte de integração.
- `Testcontainers.PostgreSql` 4.17.0 no `Api.Tests`, imagem `postgres:17-alpine`. Um container por
  execução (`PostgresFixture` + coleção `Postgres`), removido ao final.
- `MigrationRunner` aplica `db/migrations/*.sql` em ordem de nome (ordinal), a mesma do MCP, e cita o
  arquivo que falhou. Criada a pasta `db/migrations/` (vazia, com `.gitkeep`); as migrations chegam na 004.
  `PostgresFixture.CreateDatabaseAsync()` dá um banco vazio no mesmo container para testes isolados.
- `ApiFactory` (`WebApplicationFactory<Program>`) passa a connection string por variável de ambiente:
  o `Program` lê a string ao montar os serviços, antes das fontes de configuração da factory. Isso também
  impede que um `.env` local aponte os testes para um banco real (o `DotEnv` não sobrescreve).
- **Helpers de autenticação por papel/tenant:** não há autenticação (005), papéis nem tenants (010) ainda,
  então não há o que simular sem inventar. O item foi para a 005 (`Api.Tests`, no `ApiFactory`).
- Npgsql 10 devolve `time` como `TimeOnly` (não `TimeSpan`) na leitura direta.
- `dotnet test`: 24 verdes (Domain 5, Application 6, Api 13). Os de integração: migrations em ordem
  gravando e lendo do container, falha de migration nomeando o arquivo, `/health` 200 e o comando de
  diagnóstico com transação distinta por requisição e `time` sem deslocamento de fuso.

## Conclusão

Base de testes de integração pronta: Postgres real em container com as migrations do repositório aplicadas
e a API inteira rodando contra ele. Requer Docker ativo para `dotnet test`.
