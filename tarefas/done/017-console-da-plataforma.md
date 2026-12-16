# 017 · Console do administrador da plataforma

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.5 (administrador da plataforma) |
| Depende de | 016 |
| Ref. Azulia | Guia 02 §1; guia 09 §3.1 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Visão de todos os clientes, com suspensão e reativação.

## O que fazer

- [x] Listagem de clientes com busca, status, nº de escolas e alunos
- [x] Suspender e reativar cliente (bloqueio efetivo no servidor, ver 025)
- [x] Atalho para editar marca, rótulos e domínios do cliente
- [x] Acesso restrito ao papel administrador da plataforma

## Critérios de aceite

- Cliente suspenso não acessa nada (API recusa), e reativar devolve o acesso
- Administrador do cliente não enxerga o console

## Pontos em aberto

Nenhum.

## Notas de execução

- `/platform` (só administrador da plataforma; o menu mostra só para ele): lista com busca, status, nº de escolas e
  alunos ativos; suspender/reativar; atalho para a tela de marca no host do cliente.
- Suspender limpa o cache de resolução de host: o bloqueio vale na hora (teste); reativar devolve o acesso.
- Administrador do cliente recebe 403 (teste). Rótulos e domínios: a edição de marca/rótulos é feita no host do
  cliente; cadastro de domínio próprio fica com a 014.
