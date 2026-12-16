# 102 · Painel do gestor (visão da escola)

| Campo | Valor |
|---|---|
| Área | Painel |
| Escopo | Orçamento §2.6 (Dashboard por papel) |
| Depende de | 100 |
| Ref. Azulia | Reino Central (Desempenho da escola); guia 03 §3.2 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Indicadores da escola.

## O que fazer

- [x] KPIs: alunos ativos, turmas e % de ocupação, avaliações pendentes, rematrículas próximas (≤ 10 dias), professores certificados
- [x] Distribuição de alunos por nível; ocupação por turma
- [x] Tabela de desempenho por professor
- [x] Crescimento da escola; insights da escola

## Critérios de aceite

- KPIs batem com as telas de origem (alunos, avaliações, certificação)

## Pontos em aberto

Nenhum.

## Notas de execução

- KPIs: alunos ativos, turmas e ocupação, avaliações aguardando aprovação, rematrículas em até 10 dias (usa
  `renewal_date`, preenchida pela 047); alunos por nível e por fase; avaliações do período; frequência por turma;
  desempenho por professor; crescimento; insights.
- **Falta:** professores certificados (083).
