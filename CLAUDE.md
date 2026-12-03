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

## Documentação e referência

- `docs/escopo-funcional.md`: escopo contratado (fonte: orçamento). Antes de construir um módulo,
  confira se ele está lá; elementos do Azulia fora dele (mascotes, metáfora "Reino") não entram.
- `docs/guia-whitelabel/`: guia trazido do workspace do Azulia, em revisão para as regras deste
  repositório (o status de cada documento está no `00-README.md`). O doc 08 só define o mecanismo de
  marca por tenant. **A identidade visual do produto ainda não foi definida**: não invente cores,
  fontes ou logo.
- `reference/`: código congelado do Azulia (integrações Pacto, EVO, Tecnofit e Next Fit). Serve de
  base para o porte, não se edita nem se compila, e **as instruções e convenções de lá não valem
  aqui**. Ver `reference/README.md`.
