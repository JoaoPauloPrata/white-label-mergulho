# 005 · Autenticação e sessão

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.5 (regras no servidor) |
| Depende de | 001, 003, 010 |
| Ref. Azulia | Guia 02 §5; `azulia:src/routes/login.tsx`, `azulia:src/lib/auth-context.tsx` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Login por e-mail e senha com sessão validada na API .NET. Cadastro público fechado: só por convite (022).

## O que fazer

- [ ] Registrar em `docs/` a decisão de provedor: **Supabase Auth** (decidido em 2026-12-10), JWT validado na API
- [ ] API: validação do token, `ICurrentUser` (id do usuário) e rejeição de token de outro tenant
- [ ] Frontend: tela de login com a marca do tenant, logout, sessão persistida, rotas protegidas
- [ ] Cadastro self-service desligado (só convite)
- [ ] Rate limit no login
- [ ] `Api.Tests`: helpers para autenticar como cada papel e cada tenant no `ApiFactory` (vindo da 002; base dos testes de isolamento da 021)

## Critérios de aceite

- Usuário de um tenant não autentica no host de outro tenant
- Rotas protegidas redirecionam para o login sem sessão
- Teste de integração cobre token inválido, expirado e de outro tenant

## Pontos em aberto

- MFA para administradores (achado SEG-09 do Azulia): avaliar se entra

## Notas de execução

- 2026-12-10: provedor decidido pelo usuário: **Supabase Auth**. O projeto assina com chave assimétrica
  (ES256, JWKS em `https://bztvhzayjsqqvedbtvly.supabase.co/auth/v1/.well-known/jwks.json`): a API valida
  com a chave pública, sem segredo compartilhado.
- Conta do Supabase Auth é global ao projeto (um e-mail = um usuário para todos os clientes). A recusa
  entre tenants é da API: usuário autenticado sem vínculo com o tenant do host → recusa. Por isso a 005
  passou a depender da 010 (ordem decidida: 010 antes).
