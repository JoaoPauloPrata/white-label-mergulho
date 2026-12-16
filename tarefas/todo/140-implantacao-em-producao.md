# 140 · Implantação em produção

| Campo | Valor |
|---|---|
| Área | Entrega |
| Escopo | Orçamento §2.9 |
| Depende de | 130, 131 |
| Ref. Azulia | Guia 10; `reference/azulia-integracao-evo/fly.toml` e `Dockerfile` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Publicar banco, frontend e API em produção.

## O que fazer

- [ ] Supabase: projeto de produção, migrations aplicadas, backups habilitados (no Azulia não havia: CONF-01)
- [ ] API .NET no Fly.io (Dockerfile, segredos, workers ligados só em produção)
- [ ] Frontend na Vercel com domínios dos clientes
- [ ] CI: build, testes e lint a cada PR
- [ ] Logs com `tenant_id` e alerta de erro
- [ ] Runbook de operação e suporte por tenant

## Critérios de aceite

- Cliente piloto acessa pelo próprio domínio em produção
- Deploy reproduzível a partir da `main`

## Pontos em aberto

Nenhum.

## Notas de execução

- 2026-12-15: a API no Fly.io e o deploy pela `main` foram adiantados na tarefa 133.
