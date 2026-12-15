# 005 · Autenticação e sessão

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.5 (regras no servidor) |
| Depende de | 001, 003, 010 |
| Ref. Azulia | Guia 02 §5; `azulia:src/routes/login.tsx`, `azulia:src/lib/auth-context.tsx` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-10 |
| Conclusão | 2026-12-15 |

## Objetivo

Login por e-mail e senha com sessão validada na API .NET. Cadastro público fechado: só por convite (022).

## O que fazer

- [x] Registrar em `docs/` a decisão de provedor: **Supabase Auth** (decidido em 2026-12-10), JWT validado na API
- [x] API: validação do token, `ICurrentUser` (id do usuário) e rejeição de token de outro tenant
- [x] Frontend: tela de login com a marca do tenant, logout, sessão persistida, rotas protegidas
- [x] Cadastro self-service desligado (só convite)
- [x] Rate limit no login
- [x] `Api.Tests`: helpers para autenticar como cada papel e cada tenant no `ApiFactory` (vindo da 002; base dos testes de isolamento da 021)

## Critérios de aceite

- Usuário de um tenant não autentica no host de outro tenant
- Rotas protegidas redirecionam para o login sem sessão
- Teste de integração cobre token inválido, expirado e de outro tenant

## Pontos em aberto

- MFA para administradores (achado SEG-09 do Azulia): movido para a tarefa 027

## Notas de execução

- 2026-12-10: provedor decidido pelo usuário: **Supabase Auth**. O projeto assina com chave assimétrica
  (ES256, JWKS em `https://fpptkkgnqfosfyjhxjdl.supabase.co/auth/v1/.well-known/jwks.json`): a API valida
  com a chave pública, sem segredo compartilhado.
- Conta do Supabase Auth é global ao projeto (um e-mail = um usuário para todos os clientes). A recusa
  entre tenants é da API: usuário autenticado sem vínculo com o tenant do host → recusa. Por isso a 005
  passou a depender da 010 (ordem decidida: 010 antes).
- Decisão e fluxo completos em `docs/autenticacao.md`.
- **Vínculo usuário × tenant:** não havia tabela; criada `tenant_members` (`0004_create_tenant_members`), com FK
  para `auth.users` (cascade) só quando o schema `auth` existe (Supabase). Os vínculos com escola e papel da
  020 ficam abaixo dela. Escrita por convite (022); por ora, só por SQL/teste.
- **API:** `JwtBearer` com Authority do Supabase (JWKS ES256, sem segredo), `MapInboundClaims=false`, audiência
  `authenticated`. Política de fallback: autenticado **e** membro do tenant (`TenantMemberRequirement`, cache de
  30 s). Pipeline: autenticação → resolução do tenant → autorização. 401/403 como ProblemDetails com código
  (`Auth.Unauthenticated`, `Auth.NotTenantMember`). `GET /api/tenant` ficou anônimo (a tela de login precisa
  dele); `GET /api/me` devolve id e e-mail.
- **Frontend:** `@supabase/ssr` com o padrão da documentação do Supabase para Next 16: `src/proxy.ts` renova a
  sessão com `getClaims()` e redireciona para `/login` (fora de `/api/*`, que a API protege). Tela de login com
  rótulos, mostrar/ocultar senha, erro em `role="alert"`, estado de envio e alvos de 44 px; após o login chama
  `/api/me` e encerra a sessão se a conta não for do cliente. Home com "Conectado como" e "Sair";
  `requireCurrentUser()` manda de volta ao login com o motivo (`?erro=sem-acesso|sessao-expirada`).
- **Rate limit:** o login vai do navegador direto ao Supabase Auth, que limita por IP; passar pelo servidor
  concentraria todos num IP só. A tela trata o 429.
- **Cadastro self-service:** não há tela de cadastro. No Supabase, `disable_signup` estava **false** (conferido em
  `/auth/v1/settings`); desligar é configuração do dashboard (sem ferramenta no MCP), pedida ao usuário.
- **Testes:** `dotnet test` 77 verdes (Api 38). `AuthenticationTests`: membro com token válido (200), membro de
  outro tenant (403), sem token, expirado, assinatura errada, audiência errada e lixo (401), rotas anônimas
  abertas. Helpers `TestAuth`, `ApiFactory.ClientFor(host, userId)` e `TenantSeeder.AddMemberAsync` (papéis
  ficam para 020/021). Frontend: `lint`, `typecheck`, `build`. Local: home sem sessão → 307 para `/login` no
  próprio host, cookie forjado → 307, `/api/me` sem token pela rewrite → 401, tela de login renderiza e o
  tenant suspenso mostra "Acesso suspenso".
- **Não testado por mim:** login real com usuário do Supabase. A senha iria para o Supabase na nuvem, então não
  digito credenciais; fica para o usuário (passos em `docs/autenticacao.md`).
- MFA (ponto em aberto) saiu da 005: virou a tarefa 027 (decisão do usuário, 2026-12-10).
- Migration `0004_create_tenant_members` aplicada no Supabase em 2026-12-10, com confirmação do usuário.
- 2026-12-15: `dotnet restore` passou a falhar com NU1903 (`Microsoft.Bcl.Cryptography` 10.0.2, transitivo do
  `JwtBearer`, GHSA-jhxf-6qff-p2jg). Fixado `Microsoft.Bcl.Cryptography` 10.0.16 na Api. 77 testes verdes.
- **Resumo:** login por Supabase Auth com JWT ES256 validado na API, vínculo `tenant_members` (0004), recusa entre
  tenants, rotas protegidas no Next (`proxy.ts`), helpers de teste por usuário e tenant. Pendências do usuário
  (não bloqueiam o aceite): testar o login real e desligar `disable_signup` no dashboard do Supabase.
