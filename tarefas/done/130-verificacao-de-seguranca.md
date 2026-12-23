# 130 · Verificação de segurança e isolamento

| Campo | Valor |
|---|---|
| Área | Qualidade |
| Escopo | Orçamento §2.1 |
| Depende de | 021, 010 |
| Ref. Azulia | Guia 06 (regras R1–R10, checklist de lançamento de tenant); `azulia:docs/auditoria/criterios-seguranca.md` |
| Branch | `feat/130-security-review` |
| Início | 2026-12-23 |
| Conclusão | 2026-12-23 |

## Objetivo

Antes de ir para produção, provar que nada vaza entre clientes e escolas.

## O que fazer

- [x] Revisar todas as tabelas: `tenant_id`, RLS habilitado, índice pivô
- [x] Testes de impersonação entre tenants e entre escolas para todos os papéis
- [x] Advisor de segurança do Supabase sem alerta novo
- [x] Headers de segurança no frontend (CSP, etc.) e CORS da API
- [x] Segredos: nenhum no repositório; todos por ambiente ou Vault
- [x] Checklist de lançamento de tenant em `docs/`

## Critérios de aceite

- Relatório da verificação registrado nas notas desta tarefa

## Pontos em aberto

Nenhum.

## Notas de execução

Relatório da verificação (2026-12-23):

- **Tabelas (pelas migrations 0001–0026):** 46 tabelas, todas com RLS habilitado e nenhuma policy; a API usa o papel
  `azulia_api` e `anon`/`authenticated` perderam os grants padrão (0001). As 42 tabelas de cliente têm `tenant_id`
  e um índice ou PK que começa por ele (`tenant_branding`, `evaluation_models` e `tenant_settings` têm `tenant_id`
  como PK). Sem `tenant_id`, por serem globais: `tenants`, `platform_admins`, `profiles` e `job_runs`. As FKs entre
  tabelas de cliente são compostas (`tenant_id, x_id`), então o banco recusa uma referência a linha de outro cliente.
- **SQL da API:** varredura de todo SQL do Infrastructure. Todo comando sobre tabela de cliente filtra por
  `tenant_id`, com uma exceção intencional e documentada: a autenticação por token pessoal
  (`PersonalAccessTokenAuthenticator`), que roda antes do tenant ser resolvido e confere o tenant do token depois
  (`TenantMemberHandler`). Os comandos sem `school_id` em tabelas da escola foram conferidos um a um: ou são
  subconsultas de uma consulta já presa à escola, ou rodam depois de o handler checar o recurso na escola
  (`CanSeeAsync`, carga do agregado), ou são de administrador do cliente (painel da rede), ou são rotinas globais.
  Nenhum vazamento encontrado.
- **Impersonação:** já existiam a matriz papéis × endpoints, entre escolas e entre tenants (`AuthorizationTests`,
  tarefa 021) e a convenção de que nenhum endpoint lê o tenant da requisição. Faltava o nível de recurso: novo
  `ForeignResourceTests`, que cria turma, aluno, matrícula, observação, post, período, nível e categoria na escola A e
  chama **todo** endpoint com id na rota, com cada um desses ids e um corpo que passa na validação: (1) gestor das
  escolas A e B trabalhando na B; (2) administrador e gestor de outro cliente. Nenhuma escrita passa, nenhuma
  resposta traz dado alheio e os dados da escola A ficam intactos. Único 204: excluir categoria de conteúdo com id
  desconhecido (exclusão idempotente, filtrada por `tenant_id`; o teste confere que a categoria continua lá).
- **Headers e CORS:** frontend (`next.config.ts`) com CSP, HSTS, `nosniff`, `X-Frame-Options: DENY`,
  `Referrer-Policy` e `Permissions-Policy` em todas as rotas. A CSP é sem nonce porque o PPR (`cacheComponents`)
  serve um shell estático que um nonce por requisição não alcança (guia de CSP do Next 16); por isso o
  `script-src` mantém `'unsafe-inline'`, mas bloqueia script de outra origem, `object`, `base`, `frame-ancestors` e
  envio de formulário para fora. `connect-src` libera só o próprio host e o Supabase Auth. Na API, `nosniff`,
  `X-Frame-Options`, `Referrer-Policy: no-referrer` e HSTS fora de desenvolvimento. CORS: `Cors:AllowedOrigins`
  vazio em produção (o navegador só fala com o host do cliente; o Next encaminha `/api`). Testes:
  `SecurityHeadersTests` (headers e CORS recusando origem desconhecida). Conferido no `next start` local com a API e
  o banco de desenvolvimento: login, cadastro e redefinição de senha renderizam em `escola-azul.localhost` sem
  violação de CSP no console do Edge headless. Telas logadas não foram abertas no navegador (a extensão do Chrome
  não respondeu); usam os mesmos scripts e a mesma origem.
- **Segredos:** nenhum no repositório nem no histórico (varredura por chaves do Supabase, JWT, chaves privadas,
  AWS, GitHub, Vercel e senhas em connection string). Os únicos valores são de desenvolvimento local (`dev-only`,
  `postgres` no `.env.example`). Senha do `azulia_api` fora das migrations; segredos da API em `fly secrets`;
  credenciais de integração cifradas no banco (`CredentialProtector`).
- **Checklist:** `docs/checklist-lancamento-cliente.md`.
- **Banco de produção (MCP `supabase`):** as 26 migrations aplicadas batem com `db/migrations/`; as 46 tabelas
  do `public` têm RLS e nenhuma policy; `anon` e `authenticated` não têm nenhum grant em tabela.
- **Advisor de segurança:** (1) INFO "RLS sem policy" nas 46 tabelas: é o desenho (a API usa `azulia_api` com
  BYPASSRLS; o RLS só fecha a Data API do Supabase). (2) WARN `public.rls_auto_enable()`, a função do event
  trigger `ensure_rls` que o Supabase cria para o RLS automático, com `EXECUTE` para `anon`/`authenticated`:
  corrigido pela migration `0027_revoke_rls_auto_enable_execute` (aplicada em 2026-12-23 com autorização do
  usuário; o trigger continua ativo e o alerta sumiu). (3) WARN proteção contra senha vazada desligada no Supabase
  Auth: configuração do dashboard, fica com o usuário e entrou no checklist.
