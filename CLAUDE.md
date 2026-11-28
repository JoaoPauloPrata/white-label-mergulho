# AzuliaWhiteLabel

Plataforma white-label para escolas e operadoras de mergulho. Complementa o `CLAUDE.md`
global; o que está aqui tem prioridade.

## Backend .NET

- **Use a skill do projeto `clean-architecture-dapper`** (`.claude/skills/clean-architecture-dapper/`)
  no lugar da skill global `clean-architecture`. Carregue-a antes de criar ou alterar código .NET.
- **Não usar EF Core.** Acesso a dados com Dapper + Npgsql, só no Infrastructure.
- .NET 10: pacotes Microsoft/Npgsql fixados na linha 10.x.

## Banco e migrations

- PostgreSQL no Supabase (projeto `bztvhzayjsqqvedbtvly`), acessado pelo MCP `supabase` (`.mcp.json`).
- Migrations são arquivos SQL em `db/migrations/NNNN_descricao.sql`, aplicadas com
  `apply_migration` do MCP. Sem autorização permanente: sempre confirmar com o usuário antes de aplicar.

## Frontend

- Next.js (App Router) + TypeScript + Tailwind CSS + shadcn/ui em `frontend/`.
- Tenant resolvido pelo host no middleware; tema do cliente via CSS variables.
