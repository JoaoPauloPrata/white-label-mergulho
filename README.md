# AzuliaWhiteLabel

Plataforma white-label para escolas e operadoras de mergulho.

## Stack

- **Backend:** .NET 10, Clean Architecture (`src/`), Dapper + PostgreSQL (Supabase)
- **Frontend:** Next.js (App Router) + TypeScript + Tailwind CSS + shadcn/ui (`frontend/`)

## Estrutura

```
src/
  AzuliaWhiteLabel.Domain/
  AzuliaWhiteLabel.Application/
  AzuliaWhiteLabel.Infrastructure/
  AzuliaWhiteLabel.Api/
tests/
frontend/
```

## Documentação

- [`docs/escopo-funcional.md`](docs/escopo-funcional.md): o que a plataforma entrega (fonte: orçamento)
- [`docs/guia-whitelabel/`](docs/guia-whitelabel/00-README.md): guia de construção do white label (em revisão)
- [`tarefas/`](tarefas/README.md): quadro de tarefas (todo, doing, done)
- [`reference/`](reference/README.md): código de integração do Azulia, congelado como referência para o porte
