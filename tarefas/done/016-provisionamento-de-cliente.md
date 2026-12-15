# 016 · Provisionamento de cliente novo

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.8 |
| Depende de | 010, 011, 020, 022, 042 |
| Ref. Azulia | `azulia:src/lib/signup.functions.ts` (`createSchoolWithManager`); `azulia:src/routes/_app.guardioes-do-reino.tsx` (visão de rede) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

O administrador da plataforma cria um cliente que já nasce com uma escola, um gestor e a marca padrão.

## O que fazer

- [x] Caso de uso transacional: tenant + host + marca padrão + escola + turmas de espera + convite do gestor
- [x] Tela do administrador da plataforma com formulário e resultado (convite/código do gestor)
- [x] Idempotência: repetir não duplica

## Critérios de aceite

- Cliente recém-criado abre no seu subdomínio, com marca padrão, e o gestor completa o cadastro pelo convite
- Falha no meio não deixa cliente pela metade

## Pontos em aberto

Nenhum.

## Notas de execução

- `POST /api/platform/tenants` numa transação: tenant + host + marca padrão + escola + turmas de espera + convite do
  gestor; devolve o código uma vez. Identificador repetido é recusado (`Platform.SlugTaken`), então repetir não duplica.
- Endpoints de plataforma rodam sem tenant (`AllowWithoutTenant` + política só de autenticação) e conferem
  `platform_admins` no banco a cada requisição. O handler entra no tenant recém-criado por `ITenantContextSetter`.
- Teste: cliente novo responde no próprio host com a marca padrão, o gestor conclui o cadastro pelo convite e vê a
  escola, e a escola tem as turmas de espera.
- Tela no console `/platform` (017).
