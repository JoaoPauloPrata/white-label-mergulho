# 031 · Períodos de avaliação

| Campo | Valor |
|---|---|
| Área | Configurações |
| Escopo | Orçamento §2.6 (Avaliação, Configurações) |
| Depende de | 030, 033 |
| Ref. Azulia | Núcleo do Reino (Períodos de Avaliação); RPCs `rotate_evaluation_period` e `close_expired_evaluation_periods`; `azulia:src/lib/auto-close-evaluation-periods.ts` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Um período de avaliação ativo por escola, com abertura, encerramento manual e encerramento automático.

## O que fazer

- [x] Migration `evaluation_periods` com índice único parcial (um ativo por escola)
- [x] Criar período encerra o anterior na mesma transação
- [x] Encerrar manualmente
- [x] Job diário encerra períodos vencidos (no Azulia rodava via pg_cron e ao abrir o painel)
- [x] Notificações de período iniciando/terminando (111)

## Critérios de aceite

- Duas criações concorrentes não deixam dois períodos ativos
- Período vencido é encerrado pelo job sem ação humana

## Pontos em aberto

Nenhum.

## Notas de execução

- `evaluation_periods` com índice único parcial (um ativo por escola). Abrir encerra o ativo na mesma transação; a
  inserção usa savepoint e devolve `EvaluationPeriod.ConcurrentChange` se outro ficou ativo ao mesmo tempo (teste com 6
  aberturas simultâneas: sobra um ativo). Encerrar manual. Job diário `close-expired-evaluation-periods` (033).
- Telas na página de configurações (`/settings`).
- Notificações de período iniciando/terminando ficam com a 111 (alertas automáticos).
- Migration `0008_create_academic_structure` (**não aplicada**).
