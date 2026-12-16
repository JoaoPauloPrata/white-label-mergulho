# 046 · Ficha do aluno

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas) |
| Depende de | 043, 021 |
| Ref. Azulia | `azulia:src/routes/_app.pequenos-azulianos.$alunoId.tsx`; guia 03 §3.3 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Ficha completa do aluno com dados, histórico e observações.

## O que fazer

- [x] Dados pessoais e de matrícula (turma atual, nível, status, data de matrícula/rematrícula)
- [x] Dados do responsável ocultos ao professor, com o recorte feito na API
- [x] Histórico de avaliações com download do PDF de cada uma (074)
- [x] Histórico de frequência por período
- [x] Linha do tempo de progressões de nível e de turmas
- [x] Observações internas

## Critérios de aceite

- Resposta da API para o professor não contém os campos do responsável

## Pontos em aberto

Nenhum.

## Notas de execução

- Ficha `/students/[id]`: dados pessoais e de matrícula, responsável recortado na API para o professor (SEG-04),
  histórico de turmas, avaliações (link para a ficha da avaliação, onde está o "Baixar PDF" da 074).
- `GET /api/students/{id}/history`: frequência por período de avaliação (presenças, faltas e %; aulas fora de período em
  uma linha à parte) e linha do tempo de níveis (`student_level_history`).
- Observações internas (migration `0018_create_student_notes`, **não aplicada**): quem vê o aluno lê e escreve; remove o
  autor ou quem gerencia alunos (`canDelete` vem da API).
- Teste: frequência agrupada no período, professor de fora da turma não vê, gestor remove observação alheia.
