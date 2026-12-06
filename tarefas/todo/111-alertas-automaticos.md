# 111 · Alertas automáticos

| Campo | Valor |
|---|---|
| Área | Notificações |
| Escopo | Orçamento §2.6 (Notificações em tempo real) |
| Depende de | 110, 033 |
| Ref. Azulia | Catálogo do Azulia (27 tipos): `student_low_frequency`, `class_low_frequency`, `student_absence_streak`, `evaluation_overdue`, `student_missing_evaluation`, `period_started`, `period_ending`, `students_pending_allocation`, renovação |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Notificações geradas por rotina agendada, sem ação de um usuário.

## O que fazer

- [ ] Baixa frequência de aluno e de turma
- [ ] Sequência de faltas
- [ ] Avaliação atrasada e aluno sem avaliação no período
- [ ] Período de avaliação iniciando e terminando
- [ ] Matrícula a vencer (047)
- [ ] Alunos aguardando alocação (vindos de importação/integração)
- [ ] Sem duplicar o mesmo alerta no mesmo dia; honrar preferências da escola

## Critérios de aceite

- Cada tipo coberto por teste do job

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
