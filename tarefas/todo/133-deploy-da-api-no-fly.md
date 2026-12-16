# 133 · Deploy contínuo da API no Fly.io

| Campo | Valor |
|---|---|
| Área | Implantação |
| Escopo | Técnica (pedido do usuário 2026-12-15: API no Fly com custo mínimo e deploy a cada push na `main`); parte da 140 |
| Depende de | 132 |
| Ref. Azulia | `reference/azulia-integracao-evo/fly.toml` e `Dockerfile` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | — |

## Objetivo

A API roda no Fly.io pelo menor custo que funciona, e todo push na `main` testa e publica a versão nova.

## O que fazer

- [x] `Dockerfile` e `.dockerignore` da API
- [x] `fly.toml` com máquina mínima e região barata
- [x] App `azulia-whitelabel-api` criado no Fly (org personal)
- [x] GitHub Actions: testes e deploy a cada push na `main` (`.github/workflows/deploy-api.yml`)
- [x] Token de deploy do Fly (só desse app) no segredo `FLY_API_TOKEN` do ambiente `production` do GitHub
- [ ] Segredos da API no Fly (`fly secrets set`, feito pelo usuário)
- [ ] Primeiro deploy e conferência do `/health`

## Critérios de aceite

- Push na `main` que mexe na API roda os testes e, se passarem, publica no Fly
- A API sobe em produção com banco, Supabase Auth e R2 configurados, e `/health` responde `Healthy`
- Nenhum segredo no repositório

## Notas de execução

- 2026-12-15: máquina `shared-cpu-1x` com 256 MB e 512 MB de swap, sempre ligada, uma só (`--ha=false`). As rotinas
  diárias (`Jobs:Enabled`, 00:05, 03:30 e 07:00 BRT) só rodam com a máquina de pé, então não há auto-stop; o
  agendador não recupera horário perdido. GC de estação de trabalho: no container com limite de 256 MB a API ficou
  em ~60 MB.
- Região `iad` (Ashburn): faixa de preço mais baixa do Fly e ao lado do bucket do R2 (ENAM). O Fly não oferece mais
  `gru` para apps novos (a lista de regiões tem só sin, nrt, fra, lhr, iad e sjc). A região do Supabase não foi
  conferida (o MCP não tem permissão para ler o projeto); se o banco estiver em `sa-east-1`, cada consulta paga
  ~120 ms de ida e volta.
- Imagem: `aspnet:10.0` + `libgssapi-krb5-2` (o Npgsql procura GSSAPI ao conectar e registra erro sem ela). QuestPDF
  traz a fonte Lato e as bibliotecas nativas; nenhuma dependência nativa faltando (`ldd`).
- Configuração não secreta no `[env]` do `fly.toml` (`Auth__Authority`, `Storage__Provider/AccountId/Bucket`,
  `Jobs__Enabled`); segredos por `fly secrets set`.
- Workflow: job `test` (suíte inteira, com Testcontainers no runner) e job `deploy` (`flyctl deploy --remote-only
  --ha=false`), só para mudanças em `src/`, `Dockerfile`, `fly.toml` e afins. Só passa a valer quando o arquivo
  chegar à `main`.
- Pendente para quando o frontend for publicado (140): `Cors__AllowedOrigins__N` e `ReverseProxy:KnownProxies`
  (o proxy do Fly chega por IP privado; sem confiar nele, o `X-Forwarded-Host` do Next.js é ignorado e o tenant não
  é resolvido pelo host do cliente).
