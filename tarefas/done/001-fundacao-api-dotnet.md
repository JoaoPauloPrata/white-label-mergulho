# 001 · Fundação da API .NET (Clean Architecture + Dapper)

| Campo | Valor |
|---|---|
| Área | Backend |
| Escopo | Técnica |
| Depende de | — |
| Ref. Azulia | Skill `clean-architecture-dapper` (Layout, Padrões); `reference/azulia-integracao-evo/` como exemplo de API .NET já em produção |
| Branch | `feat/001-api-foundation` |
| Início | 2026-12-08 |
| Conclusão | 2026-12-08 |

## Objetivo

Deixar os 4 projetos de `src/` prontos para receber features: pipeline de casos de uso, acesso a dados com Dapper e endpoints finos.

## O que fazer

- [x] Domain: `Entity`, `Result`, `Error` e convenção de catálogo de erros (mensagens PT-BR fora do código)
- [x] Application: Mediator, FluentValidation, `ValidationBehavior`, `UnitOfWorkBehavior`, `ITenantContext`, `ICurrentUser`, `IUnitOfWork`
- [x] Infrastructure: `DbSession` (conexão + transação por escopo), `DapperConfiguration` (snake_case, type handlers de `DateTimeOffset`, `DateOnly`, `TimeOnly`)
- [x] Api: `IEndpointGroup` com descoberta automática, ProblemDetails para `Result` com falha, OpenAPI, health check (`/health`)
- [x] Configuração por variáveis de ambiente (connection string, CORS do frontend); `.env` fora do repo
- [x] Hora de parede (`time` sem fuso) mapeada como `TimeOnly`, nunca convertida com fuso (armadilha 3 do `reference/azulia-integracao-evo/AGENTS.md`)
- [x] Pacotes Microsoft/Npgsql fixados em 10.x

## Critérios de aceite

- `dotnet build` e `dotnet test` verdes
- Um endpoint de exemplo percorre Api → Application → Infrastructure com transação aberta/commitada pelo pipeline
- Nenhuma referência a Dapper/Npgsql fora do Infrastructure

## Pontos em aberto

Nenhum.

## Notas de execução

- `Directory.Build.props` na raiz com `net10.0`, nullable, `TreatWarningsAsErrors` e
  `InvariantGlobalization=false` (mesmo padrão do `reference/azulia-integracao-evo`). Removidos os pacotes de
  EF Core que vieram do scaffold.
- Pacotes: Dapper 2.1.100, Npgsql 10.0.4, Microsoft.* 10.0.15, Mediator 3.0.2, FluentValidation 12.2.0.
- **Erros:** `Error(Code, Type)` no Domain, declarados como campos estáticos em classes `*Errors`. O texto PT-BR fica em
  `src/AzuliaWhiteLabel.Api/Resources/ErrorMessages.pt-BR.json` (recurso embutido). Um teste em
  `Api.Tests` falha se algum código declarado no Domain/Application não tiver mensagem. Validadores usam
  `WithErrorCode` com o código do catálogo; a mensagem do FluentValidation (cultura pt-BR) é só fallback.
- `ErrorType` → HTTP: Validation 400, NotFound 404, Conflict 409, Unauthorized 401, Forbidden 403,
  BusinessRule 422. Falha de validação sai como `HttpValidationProblemDetails` com campos em camelCase.
  Exceção não tratada vira 500 com a mensagem genérica, sem detalhes internos.
- **Mediator:** gerador de código no Application (como na skill), lifetime `Scoped` (handlers dependem do
  `DbSession`). Ordem do pipeline: `ValidationBehavior` → `UnitOfWorkBehavior` → handler. O
  `ValidationBehavior` monta a falha via `IResultFactory<T>` (membro estático abstrato), sem reflexão.
- `ITenantContext` e `ICurrentUser` ficaram só como interfaces; as implementações chegam com 010 e 005.
- **Exemplo ponta a ponta:** `POST /api/diagnostics/database-round-trip` (só em Development) envia
  `RunDatabaseRoundTripCommand`, que lê `pg_current_xact_id()`, `now()` e `time '08:00'` pela conexão do
  `DbSession`.
- **Configuração:** `ConnectionStrings__Database` e `Cors__AllowedOrigins__N` por variável de ambiente;
  em desenvolvimento, `.env` na raiz (git-ignored) é carregado por `DotEnv` sem sobrescrever variáveis já
  definidas. Modelo em `.env.example`. O CORS é uma lista fixa por enquanto; domínio próprio por tenant
  (014) vai exigir origem dinâmica.
- **Testado localmente** contra Postgres 17 em container: `/health` 200 (503 com o banco parado), o
  endpoint de exemplo responde `inTransaction: true` com um id de transação por requisição e
  `wallClockTime: "08:00:00"` (sem deslocamento de fuso), `pg_stat_database` com commits e 0 rollbacks,
  OpenAPI em `/openapi/v1.json` e preflight de CORS para `http://localhost:3000`.
- `dotnet test`: 20 testes verdes (Domain 5, Application 6, Api 9). Testes de integração com
  `WebApplicationFactory` + Testcontainers ficam para a 002.
