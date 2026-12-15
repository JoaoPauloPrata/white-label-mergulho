# 047 · Rematrícula e alerta de vencimento

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 046, 111 |
| Ref. Azulia | `azulia:src/lib/renewal.ts` (vence em ≤ 10 dias); painel do gestor (Rematrículas próximas) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Controlar a data de rematrícula e avisar antes de vencer.

## O que fazer

- [x] Data de rematrícula na matrícula; editável na ficha
- [x] Selo "rematrícula em N dias" nas listas quando faltam ≤ 10 dias (prazo configurável)
- [x] Notificação de matrícula a vencer (111)
- [x] KPI no painel do gestor (102)

## Critérios de aceite

- Aluno com rematrícula em 5 dias aparece com o selo e gera a notificação uma vez

## Pontos em aberto

Nenhum.

## Notas de execução

- Data de rematrícula por matrícula, editável na ficha por quem gerencia alunos
  (`PUT /api/students/{id}/enrollments/{enrollmentId}/renewal`).
- Prazo de aviso por escola (`renewal_warning_days`, padrão 10, de 1 a 90; migration `0020`, **não aplicada**), na tela
  de configurações.
- Lista de alunos mostra "Rematrícula em N dias" dentro do prazo (`renewalInDays` calculado na API pela data de Brasília).
- Alerta diário `renewalDue` (111) para gestão e coordenação, deduplicado por matrícula + data (uma vez só).
- KPI "rematrículas próximas" do painel da escola passa a usar o prazo da escola.
- Testes: selo com 5 dias e sem selo com 30; alerta gerado uma vez em duas execuções; professor não altera a data.
