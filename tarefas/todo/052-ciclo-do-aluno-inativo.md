# 052 · Ciclo do aluno inativo e retenção configurável

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 042, 033 |
| Ref. Azulia | Guia 03 §3.3 (ciclo de vida do aluno inativo); `azulia:supabase/migrations/20260825000000_alunos_inativos.sql` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Aluno desativado vai para a turma de inativos; a exclusão definitiva após um prazo é parâmetro do cliente.

## O que fazer

- [ ] Desativar e reativar aluno (manual ou pela integração)
- [ ] Parâmetro por cliente: prazo de retenção (ou nunca excluir)
- [ ] Job diário que aplica a retenção, com registro do que foi excluído
- [ ] Aviso na ficha/lista de quando o aluno será excluído

## Critérios de aceite

- Com retenção desligada nada é excluído
- Exclusão em cascata coberta por teste (matrículas, presenças, avaliações)

## Pontos em aberto

- Prazo padrão e base legal (LGPD) a definir com o cliente

## Notas de execução

_Preencher durante a execução._
