# 010 · Clientes (tenants) e resolução pelo host

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.1, §2.4 |
| Depende de | 001, 004 |
| Ref. Azulia | Guia 09 §3.1 e §3.3; skill `clean-architecture-dapper` §Multi-tenancy |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Criar a camada de tenant e resolver o cliente da requisição pelo host, nunca por valor enviado pelo navegador.

## O que fazer

- [ ] Migration `tenants` + `tenant_hosts` (subdomínio da plataforma e domínios próprios)
- [ ] Agregado `Tenant` com comportamento (suspender, reativar, adicionar host)
- [ ] API: `TenantResolutionMiddleware` preenche `ITenantContext`; host desconhecido → 404; tenant suspenso → bloqueio
- [ ] Frontend: middleware do Next.js resolve o tenant pelo host e passa adiante (SSR)
- [ ] Cache curto da resolução host → tenant

## Critérios de aceite

- Dois hosts de teste resolvem dois tenants diferentes
- Nenhum endpoint aceita `tenantId` do corpo/query para filtrar dados
- Teste de integração prova que dado de um tenant não aparece no outro

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
