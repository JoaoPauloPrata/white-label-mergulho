# 044 · Matrícula, desmatrícula e realocação

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas); painel de alocação: Além do orçamento (decisão 2026-12-05) |
| Depende de | 043, 042 |
| Ref. Azulia | `azulia:src/components/turmas/ReallocateStudentModal.tsx`; guia 03 §3.3; pendência FUNC-03 do Azulia |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Mover alunos entre turmas de forma transacional, com histórico.

## O que fazer

- [ ] Matricular e desmatricular aluno em turma
- [ ] Realocação transacional (no Azulia eram 4 chamadas sem rollback: FUNC-03)
- [ ] Histórico de turmas do aluno (`student_class_history`)
- [ ] Aluno sem nível escolhe um nível ao entrar em turma regular
- [ ] Painel "alunos aguardando alocação" (turmas de espera) com realocação assistida
- [ ] Mover aluno de turma é ação de gestão (gestor/coordenador), não do professor

## Critérios de aceite

- Falha no meio da realocação não deixa aluno sem matrícula ativa
- Matrícula duplicada na mesma turma é recusada

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
