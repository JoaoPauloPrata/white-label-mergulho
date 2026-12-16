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
- 2026-12-15: frontend na Vercel, projeto `azulia-whitelabel` (conta pessoal joaopauloprata), ligado ao repositório
  com raiz `frontend/`; deploy de produção a cada push na `main` pela integração Git da Vercel. Variáveis:
  `API_BASE_URL=https://azulia-whitelabel-api.fly.dev`, `NEXT_PUBLIC_SUPABASE_URL`,
  `NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY`. Sem domínio próprio ainda (decisão do usuário).
- 2026-12-15: banco de produção estava vazio. Criado o cliente operador "Operação da plataforma" (slug `plataforma`)
  com o host `azulia-whitelabel.vercel.app`, só para o operador entrar e cadastrar os clientes reais pelo painel
  (o cadastro pela API exige um administrador da plataforma logado num host de cliente).
