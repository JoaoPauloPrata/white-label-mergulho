# 033 · Rotinas agendadas na API

| Campo | Valor |
|---|---|
| Área | Backend |
| Escopo | Técnica |
| Depende de | 001 |
| Ref. Azulia | Guia 10 §5 (cron jobs do Azulia); `reference/azulia-integracao-evo/` (Workers com Cronos, `WORKERS_ATIVOS`) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Infraestrutura de jobs agendados na API .NET, no lugar do pg_cron/Edge Functions do Azulia.

## O que fazer

- [ ] `BackgroundService` com agenda por expressão cron (ex.: Cronos)
- [ ] Liga só com variável de ambiente explícita (desligado em desenvolvimento)
- [ ] Execução por tenant com isolamento e log por tenant
- [ ] Trava para não rodar em duplicidade com mais de uma instância
- [ ] Registro de execuções (início, fim, resultado)

## Critérios de aceite

- Rodar a API localmente não dispara job nenhum
- Job de teste roda no horário e grava o registro

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
