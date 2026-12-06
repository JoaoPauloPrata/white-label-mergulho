# 061 · Chamada da aula

| Campo | Valor |
|---|---|
| Área | Agenda |
| Escopo | Orçamento §2.6 (Agenda e chamada) |
| Depende de | 060 |
| Ref. Azulia | Maré do Dia (`ChamadaModal`); `azulia:AGENTS.md` §3 (uma chamada por turma/data/horário, `attendances.source`) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Registrar presença da aula de forma idempotente.

## O que fazer

- [ ] Migration `class_sessions` (único por turma/data/horário) e `attendances` com origem (manual ou catraca)
- [ ] Todos presentes por padrão; alternar presença/ausência por aluno
- [ ] Refazer a chamada do mesmo dia e horário sobrescreve em vez de duplicar
- [ ] Indicador de presença registrada pela catraca (126) e de "presença automática ativa"
- [ ] Origem da presença não pode ser forjada pelo navegador

## Critérios de aceite

- Duas gravações concorrentes da mesma aula resultam em uma sessão só
- Professor só faz chamada das próprias turmas

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
