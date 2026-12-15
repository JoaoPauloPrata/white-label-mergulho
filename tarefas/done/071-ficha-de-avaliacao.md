# 071 · Ficha de avaliação

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica) |
| Depende de | 070, 031, 061 |
| Ref. Azulia | `azulia:src/routes/_app.avaliacao.nova.tsx`, `azulia:src/routes/_app.avaliacao.$alunoId.tsx` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Preencher a avaliação do aluno no período ativo.

## O que fazer

- [x] Migration `student_evaluations` (uma por aluno por período: índice único parcial)
- [x] Tela "nova avaliação": buscar aluno
- [x] Ficha: competências do nível do aluno, frequência calculada das chamadas do período, atitudes, observações
- [x] Salvar rascunho e enviar
- [x] Frequência zero é válida (turma sem chamadas)

## Critérios de aceite

- Segunda avaliação do mesmo aluno no mesmo período é recusada
- Professor só avalia os próprios alunos

## Pontos em aberto

Nenhum.

## Notas de execução

- `evaluations` (migration `0012`, **não aplicada**), única por aluno e período. Abrir: aluno visível, período ativo,
  competências do nível do aluno. Frequência calculada das chamadas do período a cada salvamento; zero aulas vale 0
  (teste). Segunda avaliação recusada (teste). Professor só avalia os próprios alunos (teste: outro professor recebe 404).
- Telas `/evaluations` (botão "Avaliar" abre a ficha) e `/evaluations/[id]` com prévia dos pontos; o servidor
  recalcula tudo.
