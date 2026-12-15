# 061 · Chamada da aula

| Campo | Valor |
|---|---|
| Área | Agenda |
| Escopo | Orçamento §2.6 (Agenda e chamada) |
| Depende de | 060 |
| Ref. Azulia | Maré do Dia (`ChamadaModal`); `azulia:AGENTS.md` §3 (uma chamada por turma/data/horário, `attendances.source`) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Registrar presença da aula de forma idempotente.

## O que fazer

- [x] Migration `class_sessions` (único por turma/data/horário) e `attendances` com origem (manual ou catraca)
- [x] Todos presentes por padrão; alternar presença/ausência por aluno
- [x] Refazer a chamada do mesmo dia e horário sobrescreve em vez de duplicar
- [x] Indicador de presença registrada pela catraca (126) e de "presença automática ativa"
- [x] Origem da presença não pode ser forjada pelo navegador

## Critérios de aceite

- Duas gravações concorrentes da mesma aula resultam em uma sessão só
- Professor só faz chamada das próprias turmas

## Pontos em aberto

Nenhum.

## Notas de execução

- `class_sessions` única por (turma, data, início) e `attendances` com origem (migration `0011`, **não aplicada**).
  Gravação por upsert: 4 gravações simultâneas da mesma aula resultam em uma sessão (teste); refazer sobrescreve.
- Todos presentes por padrão; o navegador manda só a lista de faltas. A origem é definida no servidor (`manual`);
  presença da catraca continua `turnstile` se o professor confirmar presença. Ícone de catraca na lista.
- Só aceita data/horário que existam na grade da turma e datas até hoje (fuso de Brasília).
- Professor só faz chamada das próprias turmas (teste: outro professor recebe 404); gestor/admin não fazem chamada
  (matriz), mas veem a lista.
- "Presença automática ativa" (indicador da integração) entra com a 126.
