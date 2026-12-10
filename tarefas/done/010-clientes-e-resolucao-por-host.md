# 010 · Clientes (tenants) e resolução pelo host

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.1, §2.4 |
| Depende de | 001, 004 |
| Ref. Azulia | Guia 09 §3.1 e §3.3; skill `clean-architecture-dapper` §Multi-tenancy |
| Branch | `feat/010-tenants-host-resolution` |
| Início | 2026-12-10 |
| Conclusão | 2026-12-10 |

## Objetivo

Criar a camada de tenant e resolver o cliente da requisição pelo host, nunca por valor enviado pelo navegador.

## O que fazer

- [x] Migration `tenants` + `tenant_hosts` (subdomínio da plataforma e domínios próprios)
- [x] Agregado `Tenant` com comportamento (suspender, reativar, adicionar host)
- [x] API: `TenantResolutionMiddleware` preenche `ITenantContext`; host desconhecido → 404; tenant suspenso → bloqueio
- [x] Frontend: middleware do Next.js resolve o tenant pelo host e passa adiante (SSR)
- [x] Cache curto da resolução host → tenant

## Critérios de aceite

- Dois hosts de teste resolvem dois tenants diferentes
- Nenhum endpoint aceita `tenantId` do corpo/query para filtrar dados
- Teste de integração prova que dado de um tenant não aparece no outro

## Pontos em aberto

Nenhum.

## Notas de execução

- **Como a API conhece o host:** o Next.js reescreve `/api/*` para a API .NET (`next.config.ts`) e o próprio
  Next envia o host original em `X-Forwarded-Host`, sobrescrevendo o que o navegador mandar (testado). A API
  aplica `UseForwardedHeaders` só para proxies confiáveis (loopback por padrão + `ReverseProxy:KnownProxies`).
  Server Components usam `createServerApiClient()`, que repassa o host da requisição no mesmo cabeçalho.
  Consequências: o navegador chama a API na própria origem (sem CORS, inclusive para domínio próprio, 014) e
  `NEXT_PUBLIC_API_BASE_URL` saiu (só `API_BASE_URL`). **Em produção a API não deve ser exposta diretamente
  com o proxy confiável aberto**: quem fala com ela tem de ser o Next (ou IPs em `KnownProxies`).
- **Banco (`0003_create_tenants`):** `tenants` (nome, slug com `check` de rótulo DNS, status
  `active`/`suspended`) e `tenant_hosts` (host como PK, canônico em minúsculas, índice por `tenant_id`), RLS
  nas duas. Tabela de registro de tenant é de plataforma: não tem `tenant_id` nem filtro por `ITenantContext`.
  `trial`/`cancelled` do guia 09 não entraram: são de cobrança, fora do escopo.
- **Domínio:** agregado `Tenant` (criar, `AddHost`, `Suspend`, `Reactivate`, `Restore`) e value object
  `HostName` (normaliza: minúsculas, sem ponto final; exige 2+ rótulos válidos; IDN em punycode). Comandos de
  criação/suspensão não têm endpoint ainda: sem autorização (005/021), expor seria uma brecha; entram com o
  console e o provisionamento (016/017).
- **API:** `TenantResolutionMiddleware` (depois do roteamento) preenche `ITenantContext`; host desconhecido ou
  inválido → 404 `Tenant.NotFound`, suspenso → 403 `Tenant.Suspended`. **Toda rota exige tenant por padrão**;
  `/health`, OpenAPI e diagnóstico saem com `.AllowWithoutTenant()`. `GET /api/tenant` devolve slug e nome.
- **Cache:** `TenantResolver` com `MemoryCache` próprio e limitado (10 mil entradas): 30 s para host conhecido,
  5 s para desconhecido (host aleatório não bate no banco a cada requisição). Suspensão leva até 30 s para valer.
- **Frontend:** desvio do texto da tarefa ("middleware do Next resolve"): no Next 16 o middleware virou
  `proxy` e a documentação diz que ele não deve buscar dados. A resolução fica em `getCurrentTenant()`
  (`src/lib/tenant.ts`, React `cache` por requisição, chamando a API) e o `TenantBoundary` no layout, dentro de
  `<Suspense>`, mostra "Endereço não encontrado", "Acesso suspenso" ou "Serviço indisponível"
  (`role="alert"`). A home mostra o nome do tenant (no lugar do nome do produto até a marca, 011). Como o
  bloqueio aparece depois do shell estático, a resposta é 200, não 404/403; aceitável porque todo dado passa pela
  API, que recusa. O Next ainda renderiza o segmento da página em paralelo (vai no payload RSC, não na tela); o
  aviso de dev "segmento descartado" na tela de suspenso é esperado.
- **Seed de desenvolvimento:** `db/seeds/dev_tenants.sql` (três tenants em `*.localhost`), instruções em
  `docs/banco-e-migrations.md`. Não é migration e não vai para o Supabase.
- **Testado:** `dotnet test` com 69 verdes (Domain 33, Application 6, Api 30). Integração: repositório
  (round trip com hosts e status, host único entre tenants), resolução por host (dois tenants, maiúsculas,
  404, 403, `tenantId` na query ignorado), `/health` e OpenAPI sem tenant, e um teste de convenção que falha se
  algum endpoint ligar parâmetro com "tenant" no nome (rota, query ou corpo). Frontend: `lint`, `typecheck`,
  `build`. Ponta a ponta local com a API conectada como `azulia_api` (confirma os grants da 0001): cada host
  vê o próprio tenant direto e via rewrite, suspenso 403, desconhecido 404, `X-Forwarded-Host` forjado pelo
  navegador é ignorado, e as telas renderizam em 504 e 1280 px.
- **Supabase:** `0003_create_tenants` aplicada com confirmação do usuário. `list_migrations` = 0001–0003 (bate com
  `db/migrations/`); `tenants` e `tenant_hosts` com RLS, `azulia_api` com leitura/escrita e sem `truncate`,
  `anon`/`authenticated` sem acesso. `get_advisors` (security): só o INFO `rls_enabled_no_policy` nas duas
  tabelas, esperado pelo desenho (RLS sem policy fecha a Data API; a API usa `bypassrls`).

## Conclusão

Tenant resolvido pelo host em toda requisição, com bloqueio de desconhecido e suspenso, isolamento coberto por
testes e o frontend servindo cada cliente no próprio host.
