# 044 · Matrícula, desmatrícula e realocação

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas); painel de alocação: Além do orçamento (decisão 2026-12-05) |
| Depende de | 043, 042 |
| Ref. Azulia | `azulia:src/components/turmas/ReallocateStudentModal.tsx`; guia 03 §3.3; pendência FUNC-03 do Azulia |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Mover alunos entre turmas de forma transacional, com histórico.

## O que fazer

- [x] Matricular e desmatricular aluno em turma
- [x] Realocação transacional (no Azulia eram 4 chamadas sem rollback: FUNC-03)
- [x] Histórico de turmas do aluno (`student_class_history`)
- [x] Aluno sem nível escolhe um nível ao entrar em turma regular
- [x] Painel "alunos aguardando alocação" (turmas de espera) com realocação assistida
- [x] Mover aluno de turma é ação de gestão (gestor/coordenador), não do professor

## Critérios de aceite

- Falha no meio da realocação não deixa aluno sem matrícula ativa
- Matrícula duplicada na mesma turma é recusada

## Pontos em aberto

Nenhum.

## Notas de execução

- Matricular, desmatricular, mudar de turma (encerra uma matrícula e abre outra na mesma transação; teste com destino
  lotado mantém a origem), desativar e reativar. Matrícula ativa duplicada é recusada pelo índice único parcial.
- Histórico de turmas = as próprias matrículas (início/fim), na ficha do aluno.
- Aluno sem nível que entra em turma regular recebe o nível escolhido ou o da turma; sem nenhum, recusa.
- Painel "Aguardando alocação" (`/students?tab=waiting`) com mudança assistida por aluno.
- Mover é ação de gestão (`ManageStudents`): professor não move.
