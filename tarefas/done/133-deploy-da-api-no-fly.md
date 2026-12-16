# 133 · Deploy contínuo da API no Fly.io

| Campo | Valor |
|---|---|
| Área | Implantação |
| Escopo | Técnica (pedido do usuário 2026-12-15: API no Fly com custo mínimo e deploy a cada push na `main`); parte da 140 |
| Depende de | 132 |
| Ref. Azulia | `reference/azulia-integracao-evo/fly.toml` e `Dockerfile` |
| Branch | `feat/005-auth-session`, `fix/fly-forwarded-headers` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

A API roda no Fly.io pelo menor custo que funciona, e todo push na `main` testa e publica a versão nova.

## O que fazer

- [x] `Dockerfile` e `.dockerignore` da API
- [x] `fly.toml` com máquina mínima e região barata
- [x] App `azulia-whitelabel-api` criado no Fly (org personal)
- [x] GitHub Actions: testes e deploy a cada push na `main` (`.github/workflows/deploy-api.yml`)
- [x] Token de deploy do Fly (só desse app) no segredo `FLY_API_TOKEN` do ambiente `production` do GitHub
- [x] Segredos da API no Fly (`flyctl secrets set`, feito pelo usuário)
- [x] Primeiro deploy e conferência do `/health`

## Critérios de aceite

- Push na `main` que mexe na API roda os testes e, se passarem, publica no Fly
- A API sobe em produção com banco, Supabase Auth e R2 configurados, e `/health` responde `Healthy`
- Nenhum segredo no repositório

## Notas de execução

- 2026-12-15: máquina `shared-cpu-1x` com 256 MB e 512 MB de swap, sempre ligada, uma só (`--ha=false`). As rotinas
  diárias (`Jobs:Enabled`, 00:05, 03:30 e 07:00 BRT) só rodam com a máquina de pé, então não há auto-stop; o
  agendador não recupera horário perdido. GC de estação de trabalho: no container com limite de 256 MB a API ficou
  em ~60 MB.
- Região: começou em `iad` (faixa de preço mais baixa, ao lado do bucket do R2) e foi movida para `sjc` no primeiro
  deploy, quando o host do pooler mostrou o banco em AWS `us-west-2` (Oregon): mesma faixa de preço, e a API faz
  várias consultas por requisição contra poucas chamadas ao R2. O Fly não oferece mais `gru` para apps novos.
- Imagem: `aspnet:10.0` + `libgssapi-krb5-2` (o Npgsql procura GSSAPI ao conectar e registra erro sem ela). QuestPDF
  traz a fonte Lato e as bibliotecas nativas; nenhuma dependência nativa faltando (`ldd`).
- Configuração não secreta no `[env]` do `fly.toml` (`Auth__Authority`, `Storage__Provider/AccountId/Bucket`,
  `Jobs__Enabled`); segredos por `fly secrets set`.
- Workflow: job `test` (suíte inteira, com Testcontainers no runner) e job `deploy` (`flyctl deploy --remote-only
  --ha=false`), só para mudanças em `src/`, `Dockerfile`, `fly.toml` e afins. Só passa a valer quando o arquivo
  chegar à `main`.
- 2026-12-15: primeiro deploy feito daqui (`flyctl deploy --remote-only --ha=false`) com os 5 segredos que o usuário
  definiu (`ConnectionStrings__Database`, `Auth__ServiceKey`, `Files__SigningKey`, `Storage__AccessKeyId`,
  `Storage__SecretAccessKey`). A alocação automática de IPs falhou no primeiro deploy; IPv6 e IPv4 compartilhado
  (grátis) alocados com `flyctl ips`. `https://azulia-whitelabel-api.fly.dev/health` responde `Healthy`.
  Máquina movida para `sjc` com `flyctl machine clone` + `destroy`.
- 2026-12-15: merge da `feat/005-auth-session` na `main`; a action rodou sozinha no push: testes (2 min) e deploy
  (1 min) verdes (run 49701357105). Actions `checkout` e `setup-dotnet` atualizadas para v5 (Node 24; a v4 dava aviso
  de Node 20 descontinuado).
- 2026-12-15: o proxy do Fly chega à máquina por `172.16.x.x` (visto em `/proc/net/tcp` da máquina) e a API só
  confiava em IPs exatos: o `X-Forwarded-Host` do Next.js era ignorado e todo host respondia "cliente não
  encontrado". A API passou a aceitar faixas em `ReverseProxy:KnownNetworks` e o `fly.toml` confia em
  `172.16.0.0/16`.

## Resumo

API em produção no Fly.io (`azulia-whitelabel-api`, uma `shared-cpu-1x` de 256 MB sempre ligada, região `sjc`),
com imagem Docker e deploy pelo GitHub Actions a cada push na `main` que mexe na API, depois da suíte de testes.
O proxy do Fly é confiável para o `X-Forwarded-Host`; CORS não é usado (o navegador chama a API pelo próprio host,
via rewrite do Next.js).
