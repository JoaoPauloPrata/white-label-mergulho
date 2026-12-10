# 004 · Banco base e fluxo de migrations

| Campo | Valor |
|---|---|
| Área | Banco |
| Escopo | Técnica |
| Depende de | 001 |
| Ref. Azulia | Skill `clean-architecture-dapper` §Migrations; guia 04 §5–6; guia 06 (regras R1–R10) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Preparar `db/migrations/` e o banco do Supabase para receber as tabelas do produto com isolamento por tenant desde o início.

## O que fazer

- [ ] Criar `db/migrations/` e a convenção `NNNN_snake_case.sql`
- [ ] Usuário de banco próprio da API (não `service_role`), com grants mínimos
- [ ] Padrão de tabela de cliente: `tenant_id uuid not null`, índice começando por `tenant_id`, RLS habilitado sem policies para `anon`/`authenticated`
- [ ] Checklist de revisão de migration (RLS, índice pivô, `tenant_id`, constraints de negócio) no `docs/`
- [ ] Aplicar via MCP só com confirmação do usuário; depois `get_advisors` (security)

## Critérios de aceite

- `list_migrations` do Supabase bate com `db/migrations/`
- Advisor de segurança sem tabela exposta

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
