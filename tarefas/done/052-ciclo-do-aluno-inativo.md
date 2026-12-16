# 052 · Ciclo do aluno inativo e retenção configurável

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 042, 033 |
| Ref. Azulia | Guia 03 §3.3 (ciclo de vida do aluno inativo); `azulia:supabase/migrations/20260825000000_alunos_inativos.sql` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Aluno desativado vai para a turma de inativos; a exclusão definitiva após um prazo é parâmetro do cliente.

## O que fazer

- [x] Desativar e reativar aluno (manual ou pela integração)
- [x] Parâmetro por cliente: prazo de retenção (ou nunca excluir)
- [x] Job diário que aplica a retenção, com registro do que foi excluído
- [x] Aviso na ficha/lista de quando o aluno será excluído

## Critérios de aceite

- Com retenção desligada nada é excluído
- Exclusão em cascata coberta por teste (matrículas, presenças, avaliações)

## Pontos em aberto

- Prazo padrão e base legal (LGPD) a definir com o cliente

## Notas de execução

- Desativar e reativar já existiam (042); a integração (120+) usará os mesmos comandos.
- Retenção por cliente em `tenant_settings.inactive_student_retention_days` (null = nunca; 30 a 3650 dias), editada pelo
  administrador na tela de escolas. Migration `0021` (**não aplicada**).
- Job diário `purge-inactive-students` (03:30 UTC) exclui de uma vez, em SQL, os alunos inativos há mais que o prazo;
  matrículas, presenças, avaliações, histórico de nível e observações saem em cascata. Registro em `student_deletions`
  sem dados pessoais (LGPD). Jobs continuam desligados por padrão (`Jobs:Enabled`).
- Ficha mostra "Exclusão automática em DD/MM/AAAA" para inativo com retenção ligada.
- **Pendência anotada:** PDFs de avaliação já gerados no storage não são apagados junto (ficam órfãos).
- Teste: retenção desligada e prazo maior não excluem; com 30 dias exclui aluno e histórico e registra o log.
