# 033 · Rotinas agendadas na API

| Campo | Valor |
|---|---|
| Área | Backend |
| Escopo | Técnica |
| Depende de | 001 |
| Ref. Azulia | Guia 10 §5 (cron jobs do Azulia); `reference/azulia-integracao-evo/` (Workers com Cronos, `WORKERS_ATIVOS`) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Infraestrutura de jobs agendados na API .NET, no lugar do pg_cron/Edge Functions do Azulia.

## O que fazer

- [x] `BackgroundService` com agenda por expressão cron (ex.: Cronos)
- [x] Liga só com variável de ambiente explícita (desligado em desenvolvimento)
- [x] Execução por tenant com isolamento e log por tenant
- [x] Trava para não rodar em duplicidade com mais de uma instância
- [x] Registro de execuções (início, fim, resultado)

## Critérios de aceite

- Rodar a API localmente não dispara job nenhum
- Job de teste roda no horário e grava o registro

## Pontos em aberto

Nenhum.

## Notas de execução

- `JobScheduler` (`BackgroundService`) com agenda cron (pacote Cronos), fuso de Brasília. Só é registrado com
  `Jobs:Enabled=true` (desligado por padrão: API local não dispara nada). Trava entre instâncias por
  `pg_try_advisory_xact_lock(hashtext(job))`; cada execução vai para `job_runs` (migration `0010`, **não aplicada**).
- Jobs implementam `IScheduledJob` (Application). Primeiro job: encerrar períodos vencidos. `IJobTrigger` roda um job
  na hora (testes e operação).
- "Execução por tenant com log por tenant": os jobs atuais são de plataforma (um SQL para todos os tenants); o log é
  por job. Quando surgir job por tenant (052, 047), ele itera os tenants e registra o resumo por tenant no `details`.
- Pendência do usuário: definir `Jobs__Enabled=true` em uma instância de produção.
