# 047 · Rematrícula e alerta de vencimento

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 046, 111 |
| Ref. Azulia | `azulia:src/lib/renewal.ts` (vence em ≤ 10 dias); painel do gestor (Rematrículas próximas) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Controlar a data de rematrícula e avisar antes de vencer.

## O que fazer

- [ ] Data de rematrícula na matrícula; editável na ficha
- [ ] Selo "rematrícula em N dias" nas listas quando faltam ≤ 10 dias (prazo configurável)
- [ ] Notificação de matrícula a vencer (111)
- [ ] KPI no painel do gestor (102)

## Critérios de aceite

- Aluno com rematrícula em 5 dias aparece com o selo e gera a notificação uma vez

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
