# 111 · Alertas automáticos

| Campo | Valor |
|---|---|
| Área | Notificações |
| Escopo | Orçamento §2.6 (Notificações em tempo real) |
| Depende de | 110, 033 |
| Ref. Azulia | Catálogo do Azulia (27 tipos): `student_low_frequency`, `class_low_frequency`, `student_absence_streak`, `evaluation_overdue`, `student_missing_evaluation`, `period_started`, `period_ending`, `students_pending_allocation`, renovação |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Notificações geradas por rotina agendada, sem ação de um usuário.

## O que fazer

- [x] Baixa frequência de aluno e de turma
- [x] Sequência de faltas
- [x] Avaliação atrasada e aluno sem avaliação no período
- [x] Período de avaliação iniciando e terminando
- [x] Matrícula a vencer (047)
- [x] Alunos aguardando alocação (vindos de importação/integração)
- [x] Sem duplicar o mesmo alerta no mesmo dia; honrar preferências da escola

## Critérios de aceite

- Cada tipo coberto por teste do job

## Pontos em aberto

Nenhum.

## Notas de execução

- Job diário `notification-alerts` (7h, Brasília): faltas seguidas (3), frequência baixa (< 60% com ao menos 4 aulas em
  30 dias), alunos aguardando alocação, período começando, período terminando (7 dias) e alunos sem avaliação perto do
  fim. SQL em lote entre tenants, só para gestão e coordenação da escola, escola ativa, preferências honradas.
- Sem duplicar no mesmo dia: chave de deduplicação + índice único parcial (teste roda duas vezes).
- Teste cobre faltas seguidas, frequência baixa, aguardando alocação, sem avaliação e o tipo desligado; período
  começando não tem teste próprio.
- Matrícula a vencer fica com a 047.
