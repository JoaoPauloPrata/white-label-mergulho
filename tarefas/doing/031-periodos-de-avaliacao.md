# 031 · Períodos de avaliação

| Campo | Valor |
|---|---|
| Área | Configurações |
| Escopo | Orçamento §2.6 (Avaliação, Configurações) |
| Depende de | 030, 033 |
| Ref. Azulia | Núcleo do Reino (Períodos de Avaliação); RPCs `rotate_evaluation_period` e `close_expired_evaluation_periods`; `azulia:src/lib/auto-close-evaluation-periods.ts` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Um período de avaliação ativo por escola, com abertura, encerramento manual e encerramento automático.

## O que fazer

- [ ] Migration `evaluation_periods` com índice único parcial (um ativo por escola)
- [ ] Criar período encerra o anterior na mesma transação
- [ ] Encerrar manualmente
- [ ] Job diário encerra períodos vencidos (no Azulia rodava via pg_cron e ao abrir o painel)
- [ ] Notificações de período iniciando/terminando (111)

## Critérios de aceite

- Duas criações concorrentes não deixam dois períodos ativos
- Período vencido é encerrado pelo job sem ação humana

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
