# 025 · Bloqueios: sem vínculo, escola pausada, cliente suspenso

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.1 |
| Depende de | 021 |
| Ref. Azulia | `azulia:src/routes/acesso-negado.tsx`, `azulia:src/routes/escola-pausada.tsx`; guia 06 (FUNC-06) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Estados de bloqueio aplicados na API e explicados na tela.

## O que fazer

- [x] API: usuário sem vínculo ativo, escola pausada ou cliente suspenso recebe recusa padronizada
- [x] Telas de "acesso negado", "escola pausada" e "cliente suspenso" com a marca do tenant
- [x] Roteamento pós-login por papel (licenciado vai direto ao conteúdo para famílias, 086)

## Critérios de aceite

- Pausar uma escola bloqueia os membros dela via API, inclusive com chamada direta
- Membro com outra escola ativa continua usando a outra

## Pontos em aberto

Nenhum.

## Notas de execução

- API: escola pausada → `Access.SchoolPaused`; sem vínculo → `Access.SchoolForbidden`; cliente suspenso →
  `Tenant.Suspended` (já da 010). Pausar limpa o cache: o bloqueio vale na requisição seguinte; quem tem outra
  escola ativa continua nela (teste `Pausing_a_school_blocks_its_members_at_once_and_keeps_their_other_schools`).
- Telas com a marca: "Sem acesso", "Escola pausada" (`hasPausedSchools` de `/api/me/schools`), "Acesso negado"
  (`/access-denied`) e "Acesso suspenso" (já existente).
- Roteamento do licenciado direto ao conteúdo para famílias fica com a 086 (o menu dele só mostra esse módulo).
