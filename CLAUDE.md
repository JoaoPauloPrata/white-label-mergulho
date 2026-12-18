# AzuliaWhiteLabel

Plataforma white-label para escolas e operadoras de mergulho. Complementa o `CLAUDE.md`
global; o que está aqui tem prioridade.

## Backend .NET

- **Use a skill do projeto `clean-architecture-dapper`** (`.claude/skills/clean-architecture-dapper/`)
  no lugar da skill global `clean-architecture`. Carregue-a antes de criar ou alterar código .NET.
- **Não usar EF Core.** Acesso a dados com Dapper + Npgsql, só no Infrastructure.
- .NET 10: pacotes Microsoft/Npgsql fixados na linha 10.x.

## Banco e migrations

- PostgreSQL no Supabase (projeto `fpptkkgnqfosfyjhxjdl`), acessado pelo MCP `supabase` (`.mcp.json`).
- Migrations são arquivos SQL em `db/migrations/NNNN_descricao.sql`, aplicadas com
  `apply_migration` do MCP. Sem autorização permanente: sempre confirmar com o usuário antes de aplicar.

## Frontend

- Next.js (App Router) + TypeScript + Tailwind CSS + shadcn/ui em `frontend/`.
- Tenant resolvido **pela API** a partir do host. O Next.js encaminha `/api/*` para a API no host do cliente
  (`X-Forwarded-Host`); Server Components usam `createServerApiClient()`. Tema do cliente via CSS variables.
- Next.js 16: antes de usar uma API do Next, ler `frontend/node_modules/next/dist/docs/` (o `middleware` virou `proxy`).

## Documentação e referência

- `docs/escopo-funcional.md`: escopo contratado (fonte: orçamento). Antes de construir um módulo,
  confira se ele está lá; elementos do Azulia fora dele (mascotes, metáfora "Reino") não entram.
- `docs/guia-whitelabel/`: guia trazido do workspace do Azulia, em revisão para as regras deste
  repositório (o status de cada documento está no `00-README.md`). O doc 08 só define o mecanismo de
  marca por tenant. **Visual do produto-base** (2026-12-18): estilo "soft UI" (fundo claro azulado, cards
  brancos com cantos grandes e sombra suave, fonte Plus Jakarta Sans, cores de estado do produto), com os
  tokens em `frontend/src/app/globals.css`. Cor primária, logo e nome continuam sendo do cliente: não fixe
  cores de marca em componente.
- `reference/`: código congelado do Azulia (integrações Pacto, EVO, Tecnofit e Next Fit). Serve de
  base para o porte, não se edita nem se compila, e **as instruções e convenções de lá não valem
  aqui**. Ver `reference/README.md`.

## Tarefas (`tarefas/`)

O quadro de tarefas fica em `tarefas/`, um arquivo `.md` por tarefa, em `todo/`, `doing/` ou `done/`.
Detalhes, numeração e modelo em `tarefas/README.md`.

- **Ao iniciar:** conferir se as tarefas de "Depende de" estão em `done/` (se não, perguntar);
  resolver a branch pelo git flow; `git mv tarefas/todo/<arquivo>.md tarefas/doing/`; preencher
  `Branch` e `Início`.
- **Durante:** marcar os itens de "O que fazer" e registrar decisões em "Notas de execução". Trabalho
  novo descoberto vira tarefa nova em `todo/` (próximo número livre do grupo), não cresce a atual.
- **Ao concluir:** critérios de aceite atendidos e testados localmente; preencher `Conclusão` e o
  resumo; `git mv tarefas/doing/<arquivo>.md tarefas/done/` no último commit da branch, antes do merge.
- **Se parar no meio:** devolver para `todo/` com nota de onde parou.
- Sempre `git mv` (preserva o histórico). Não editar arquivo em `done/`.
- Ao terminar qualquer trabalho, conferir se ele corresponde a uma tarefa e movê-la; se não houver
  tarefa, perguntar se deve ser criada.
