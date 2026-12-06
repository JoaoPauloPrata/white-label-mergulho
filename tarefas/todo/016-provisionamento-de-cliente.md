# 016 · Provisionamento de cliente novo

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.8 |
| Depende de | 010, 011, 020, 022, 042 |
| Ref. Azulia | `azulia:src/lib/signup.functions.ts` (`createSchoolWithManager`); `azulia:src/routes/_app.guardioes-do-reino.tsx` (visão de rede) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

O administrador da plataforma cria um cliente que já nasce com uma escola, um gestor e a marca padrão.

## O que fazer

- [ ] Caso de uso transacional: tenant + host + marca padrão + escola + turmas de espera + convite do gestor
- [ ] Tela do administrador da plataforma com formulário e resultado (convite/código do gestor)
- [ ] Idempotência: repetir não duplica

## Critérios de aceite

- Cliente recém-criado abre no seu subdomínio, com marca padrão, e o gestor completa o cadastro pelo convite
- Falha no meio não deixa cliente pela metade

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
