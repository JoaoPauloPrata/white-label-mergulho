# Autenticação e sessão

Decisão de 2026-12-10 (tarefa 005): **Supabase Auth** como provedor de identidade, com o token validado
na API .NET.

## Como funciona

1. **Login** no navegador, direto no Supabase Auth (`signInWithPassword`), na tela `/login` do host do
   cliente. Não existe tela de cadastro: quem entra é sempre convidado (022).
2. Logo depois do login, o frontend chama `GET /api/me`. A API valida o token e confere se o usuário é
   membro do tenant do host (`tenant_members`). Se não for, a resposta é 403 `Auth.NotTenantMember`, o
   frontend encerra a sessão e mostra "Esta conta não tem acesso a este endereço".
3. **Sessão** em cookies do próprio host (`sb-<ref>-auth-token`, sem atributo `Domain`): cada cliente tem
   sessão própria, e entrar em `escola-a` não loga em `escola-b`.
4. O **`proxy`** do Next (`src/proxy.ts`) renova a sessão a cada página e manda para `/login` quem não tem
   sessão válida. Ele usa `getClaims()`, que verifica a assinatura, então cookie forjado não passa. É só a
   barreira otimista: quem decide é a API.
5. **Toda chamada à API** leva `Authorization: Bearer <access token>`: do navegador, pela rewrite `/api/*`
   (`createBrowserApiClient`); do servidor, por `createServerApiClient` (que também repassa o host).

## Na API

- `JwtBearer` com `Auth:Authority` = `https://fpptkkgnqfosfyjhxjdl.supabase.co/auth/v1` e audiência
  `authenticated`. As chaves vêm do JWKS público do projeto (ES256): **nenhum segredo do Supabase fica na
  API**.
- **Por padrão, toda rota exige** usuário autenticado **e** membro do tenant do host (política de fallback).
  Exceções explícitas com `.AllowAnonymous()`: `/health`, OpenAPI, diagnóstico e `GET /api/tenant`.
- Erros: 401 `Auth.Unauthenticated` (sem token, expirado, assinatura ou audiência errada) e 403
  `Auth.NotTenantMember`, no mesmo formato ProblemDetails dos outros erros.
- `ICurrentUser` expõe o `sub` (id do usuário no Supabase Auth) e o e-mail do token.
- O vínculo usuário × tenant fica em cache por 30 s: remover um membro leva até 30 s para valer.

## Uma conta, vários clientes

Uma conta do Supabase Auth vale para o projeto inteiro: o mesmo e-mail é o mesmo usuário em todos os
clientes, com a mesma senha. O isolamento é o vínculo em `tenant_members`, conferido pela API. Uma pessoa
que trabalhe para dois clientes tem dois vínculos e uma senha só.

## Configuração do Supabase (dashboard)

- **Cadastro público desligado** (guia 06, R9): Authentication → Sign In / Providers → desmarcar "Allow new
  users to sign up". Com ele ligado, qualquer pessoa cria conta no projeto; a API recusa por falta de vínculo,
  mas a conta existe.
- **Limite de tentativas de login**: o login vai do navegador direto ao Supabase Auth, que limita por IP
  (Authentication → Rate Limits). Fazer o login passar pelo servidor do Next quebraria esse limite (todos os
  usuários sairiam do mesmo IP). A tela trata o 429 com "Muitas tentativas seguidas".
- Usuários de teste: Authentication → Users → Add user (com "Auto Confirm User").

## Variáveis

- API: `Auth__Authority`, `Auth__Audience` (padrões em `appsettings.json`).
- Frontend: `NEXT_PUBLIC_SUPABASE_URL` e `NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY` (valores públicos).

## Testes

`tests/AzuliaWhiteLabel.Api.Tests` emite tokens no formato do Supabase com uma chave só de teste
(`TestAuth`); a `ApiFactory` confia nela no lugar do JWKS. `ApiFactory.ClientFor(host, userId)` faz a
requisição no host de um tenant como um usuário, e `TenantSeeder.AddMemberAsync` cria o vínculo. Papéis
(gestor, professor…) chegam com a 020/021.
