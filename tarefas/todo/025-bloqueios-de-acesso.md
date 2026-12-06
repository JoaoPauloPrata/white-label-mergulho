# 025 · Bloqueios: sem vínculo, escola pausada, cliente suspenso

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.1 |
| Depende de | 021 |
| Ref. Azulia | `azulia:src/routes/acesso-negado.tsx`, `azulia:src/routes/escola-pausada.tsx`; guia 06 (FUNC-06) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Estados de bloqueio aplicados na API e explicados na tela.

## O que fazer

- [ ] API: usuário sem vínculo ativo, escola pausada ou cliente suspenso recebe recusa padronizada
- [ ] Telas de "acesso negado", "escola pausada" e "cliente suspenso" com a marca do tenant
- [ ] Roteamento pós-login por papel (licenciado vai direto ao conteúdo para famílias, 086)

## Critérios de aceite

- Pausar uma escola bloqueia os membros dela via API, inclusive com chamada direta
- Membro com outra escola ativa continua usando a outra

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
