# Banco e migrations

Como o schema do PostgreSQL (Supabase, projeto `bztvhzayjsqqvedbtvly`) é versionado e revisado. A
skill `clean-architecture-dapper` (§Migrations e §Multi-tenancy) é a fonte das regras; este documento
traz a convenção, o modelo de tabela e o checklist de revisão.

## Convenção

- Um arquivo por mudança em `db/migrations/`, nome `NNNN_snake_case_description.sql` (4 dígitos,
  sequencial): `0002_create_tenants.sql`.
- **Arquivo aplicado não se edita.** Correção é uma migration nova.
- Aplicar pelo MCP do Supabase com `apply_migration`: `name` = nome do arquivo sem extensão, `query` =
  conteúdo do arquivo. Antes, `list_migrations` e aplicar só as pendentes, em ordem; depois,
  `list_tables` e `get_advisors` (security).
- **Sempre com confirmação do usuário** (não há autorização permanente). Migration destrutiva: avisar
  antes e aplicar depois do deploy do backend que deixou de usar o que será removido.
- DDL nunca por `execute_sql` (não entra no histórico). `execute_sql` só para consulta e verificação.
- Os testes de integração (`tests/AzuliaWhiteLabel.Api.Tests`) aplicam todos os arquivos, em ordem, num
  Postgres 17 puro. A migration precisa rodar nos dois: o que só existe no Supabase (papéis `anon`,
  `authenticated`, schemas `auth`/`storage`) vai dentro de um bloco condicional.

## Desenvolvimento local

Postgres 17 em container, com as migrations e o seed de desenvolvimento (`db/seeds/`, **nunca** aplicado no
Supabase):

```sh
docker run -d --rm --name wl-dev-pg -e POSTGRES_PASSWORD=postgres -p 55432:5432 postgres:17-alpine
for f in db/migrations/*.sql db/seeds/dev_tenants.sql; do docker exec -i wl-dev-pg psql -q -v ON_ERROR_STOP=1 -U postgres < "$f"; done
docker exec wl-dev-pg psql -q -U postgres -c "alter role azulia_api with password 'dev-only'"
```

API com `ConnectionStrings__Database=Host=localhost;Port=55432;Database=postgres;Username=azulia_api;Password=dev-only`
e frontend em `http://escola-azul.localhost:3000` / `http://escola-coral.localhost:3000` (ativos) e
`http://escola-pausada.localhost:3000` (suspenso).

## Acesso da API

A API acessa o banco com o papel **`azulia_api`** (migration `0001`), nunca com `postgres` ou
`service_role`:

- Só lê e grava linhas (`select`, `insert`, `update`, `delete`) no schema `public`. Sem DDL, sem
  `truncate`, sem ser dona de nada. Tabelas novas recebem esses grants automaticamente (default
  privileges do dono das migrations).
- `bypassrls`: o RLS habilitado em toda tabela existe para fechar a API pública do Supabase (Data API),
  não para isolar tenant. **O isolamento por tenant é responsabilidade do SQL da API**
  (`where tenant_id = @TenantId`, com o valor vindo do `ITenantContext`).
- `statement_timeout` de 30 s e `idle_in_transaction_session_timeout` de 60 s.
- A senha não fica no repositório. Depois de aplicar a `0001`, definir uma vez no SQL editor do Supabase
  (`alter role azulia_api with password '...'`) e usar em `ConnectionStrings__Database`. Pelo pooler, o
  usuário é `azulia_api.bztvhzayjsqqvedbtvly` (modo session, porta 5432).
- Novas tabelas do `public` **não** são concedidas a `anon`/`authenticated` (default revogado na `0001`).

## Modelo de tabela de cliente

Toda tabela com dado de cliente segue este formato:

```sql
create table class_groups (
    id         uuid primary key,
    tenant_id  uuid not null references tenants(id),
    name       text not null check (length(name) between 1 and 120),
    created_at timestamptz not null,
    updated_at timestamptz not null
);

-- Índice pivô: toda consulta filtra por tenant_id, então ele vem primeiro.
create index ix_class_groups_tenant_id_name on class_groups (tenant_id, name);

-- Regra de negócio no banco, também começando por tenant_id.
create unique index ux_class_groups_tenant_id_name on class_groups (tenant_id, lower(name));

alter table class_groups enable row level security;
-- Sem policies: anon/authenticated não leem nada; a API passa por bypassrls.
```

- `id uuid` gerado na aplicação (`Guid.CreateVersion7()`), não pelo banco.
- Hora com fuso: `timestamptz`. Hora de parede (horário de aula): `time`, nunca convertida com fuso.
- Texto: `text` com `check` de tamanho, não `varchar(n)`. Enum de domínio: `text` com `check (x in (...))`.
- Nomes em `snake_case`, tabelas no plural, índices `ix_<tabela>_<colunas>` e únicos `ux_<tabela>_<colunas>`.

## Checklist de revisão de migration

- [ ] Nome no padrão `NNNN_snake_case.sql`, número seguinte ao último, e nenhum arquivo já aplicado editado.
- [ ] Tabela de cliente tem `tenant_id uuid not null references tenants(id)`.
- [ ] Todo índice de tabela de cliente começa por `tenant_id` (índice pivô).
- [ ] `alter table ... enable row level security` em **toda** tabela nova, sem policies para `anon`/`authenticated`.
- [ ] Regras de negócio que o banco consegue garantir estão no banco: `unique` (inclusive parcial, ex.: um
      período ativo por escola), `check` de domínio, `not null`, FKs. Ver o guia 04 §5 para os que faltavam
      no Azulia.
- [ ] Coluna de segredo ou token (guia 06, R1): não fica em tabela que a Data API alcance e não volta em
      consulta de listagem.
- [ ] Função nova com `set search_path = ''` (ou explícito) e volatilidade correta (guia 06, R7).
- [ ] Tipos certos: `uuid`, `timestamptz`, `time` para hora de parede, `text` + `check`.
- [ ] Roda no Postgres puro dos testes (o específico do Supabase vai em bloco condicional) e `dotnet test` passa.
- [ ] Destrutiva (drop/rename de coluna ou tabela com dados)? Avisar e planejar a ordem com o deploy.
- [ ] Depois de aplicar: `list_migrations` bate com `db/migrations/` e `get_advisors` (security) sem alerta novo.
