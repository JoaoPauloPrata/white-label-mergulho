# 071 · Ficha de avaliação

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica) |
| Depende de | 070, 031, 061 |
| Ref. Azulia | `azulia:src/routes/_app.avaliacao.nova.tsx`, `azulia:src/routes/_app.avaliacao.$alunoId.tsx` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Preencher a avaliação do aluno no período ativo.

## O que fazer

- [ ] Migration `student_evaluations` (uma por aluno por período: índice único parcial)
- [ ] Tela "nova avaliação": buscar aluno
- [ ] Ficha: competências do nível do aluno, frequência calculada das chamadas do período, atitudes, observações
- [ ] Salvar rascunho e enviar
- [ ] Frequência zero é válida (turma sem chamadas)

## Critérios de aceite

- Segunda avaliação do mesmo aluno no mesmo período é recusada
- Professor só avalia os próprios alunos

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
