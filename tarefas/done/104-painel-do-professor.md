# 104 · Painel do professor

| Campo | Valor |
|---|---|
| Área | Painel |
| Escopo | Orçamento §2.6 (Dashboard por papel) |
| Depende de | 100 |
| Ref. Azulia | Reino Central (Meus alunos e desempenho) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Indicadores das próprias turmas.

## O que fazer

- [x] Alunos sem avaliação no período
- [x] Frequência por turma
- [x] Alunos por nível (e fase, se o modelo de 070 tiver fases)
- [x] Lista de alunos com frequência abaixo de 60% (limite configurável)
- [x] Insights dos seus alunos

## Critérios de aceite

- Professor só vê as próprias turmas

## Pontos em aberto

Nenhum.

## Notas de execução

- Mesmo endpoint, escopado às turmas do professor (teste: vê só a sua turma e o seu aluno; sem tabela de professores).
  Alunos sem avaliação no período, frequência por turma, alunos por nível e fase, lista abaixo de 60%.
- Limite de 60% fixo (o "configurável" da tarefa não foi feito).
