# 004 · Banco base e fluxo de migrations

| Campo | Valor |
|---|---|
| Área | Banco |
| Escopo | Técnica |
| Depende de | 001 |
| Ref. Azulia | Skill `clean-architecture-dapper` §Migrations; guia 04 §5–6; guia 06 (regras R1–R10) |
| Branch | `feat/004-database-baseline` |
| Início | 2026-12-09 |
| Conclusão | 2026-12-10 |

## Objetivo

Preparar `db/migrations/` e o banco do Supabase para receber as tabelas do produto com isolamento por tenant desde o início.

## O que fazer

- [x] Criar `db/migrations/` e a convenção `NNNN_snake_case.sql`
- [x] Usuário de banco próprio da API (não `service_role`), com grants mínimos
- [x] Padrão de tabela de cliente: `tenant_id uuid not null`, índice começando por `tenant_id`, RLS habilitado sem policies para `anon`/`authenticated`
- [x] Checklist de revisão de migration (RLS, índice pivô, `tenant_id`, constraints de negócio) no `docs/`
- [x] Aplicar via MCP só com confirmação do usuário; depois `get_advisors` (security)

## Critérios de aceite

- `list_migrations` do Supabase bate com `db/migrations/`
- Advisor de segurança sem tabela exposta

## Pontos em aberto

Nenhum.

## Notas de execução

- Convenção, modelo de tabela de cliente e checklist de revisão em `docs/banco-e-migrations.md`.
- **`0001_create_api_role`:** papel `azulia_api` (login, `noinherit`, `bypassrls`, sem `createdb`/
  `createrole`), `statement_timeout` 30 s e `idle_in_transaction_session_timeout` 60 s. Só
  `select/insert/update/delete` em tabelas e `usage/select` em sequências do `public`, inclusive das
  criadas depois (default privileges do `postgres`, dono das migrations). Sem `CREATE` no schema.
  Revoga o default do Supabase que concedia tabelas, sequências e funções novas a `anon`/`authenticated`
  (em bloco condicional, para rodar também no Postgres puro dos testes).
- **Por que `bypassrls`:** RLS habilitado sem policies bloquearia a própria API. O RLS fica como barreira
  da Data API do Supabase; o isolamento por tenant continua no SQL da API, como na skill.
- **`0002_grant_api_function_execute`:** a revogação de funções da 0001 tornou explícita a ACL padrão de
  funções (`{postgres=X}`), tirando o `execute` implícito do `PUBLIC`; o `azulia_api` não chamaria funções
  criadas depois. Corrigido com grant explícito (0001 já estava aplicada, então virou migration nova).
- O projeto Supabase estava **pausado** (`INACTIVE`); foi restaurado com autorização do usuário.
- Aplicadas com confirmação: `list_migrations` = `0001_create_api_role`, `0002_grant_api_function_execute`
  (bate com `db/migrations/`); `get_advisors` (security) sem alertas; ACL padrão do `public` conferida
  (`anon`/`authenticated` fora, `azulia_api` com `arwd`, `rU` e `X`).
- Observação: o default de tabelas do `service_role` no projeto aparece como `Dxtm` (sem leitura/escrita).
  Não foi alterado por estas migrations e não afeta a API, que não usa `service_role`.
- Testes de integração (`ApiRoleTests`): o papel grava e lê tabela criada depois mesmo com RLS, executa
  função criada depois e recebe `insufficient_privilege` em `create table`, `truncate`, `drop` e `alter`.
  `dotnet test`: 30 verdes.
- **Pendente do usuário:** definir a senha do `azulia_api` no SQL editor do Supabase
  (`alter role azulia_api with password '...'`) e usá-la em `ConnectionStrings__Database`. Não foi feita
  aqui para a senha não passar pelo repositório nem pela conversa.

## Conclusão

`db/migrations/` em uso, banco do Supabase alinhado com o repositório e a API com papel próprio de
privilégio mínimo. As tabelas do produto entram a partir da 010 seguindo o modelo do doc.
