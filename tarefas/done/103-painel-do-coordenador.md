# 103 · Painel do coordenador

| Campo | Valor |
|---|---|
| Área | Painel |
| Escopo | Orçamento §2.6 (Dashboard por papel) |
| Depende de | 100 |
| Ref. Azulia | Reino Central (Indicadores das suas turmas) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Indicadores das turmas supervisionadas.

## O que fazer

- [x] Mesmo tipo de dado do gestor, escopado às turmas supervisionadas (ou todas, se "vê todas as turmas")
- [x] Frequência por turma; desempenho dos professores dessas turmas; insights

## Critérios de aceite

- Coordenador não vê indicador de turma que não supervisiona

## Pontos em aberto

Nenhum.

## Notas de execução

- Mesmo endpoint, escopado pela visibilidade do coordenador (supervisionadas, ou todas com "vê todas as turmas").
  Teste: coordenador sem turmas supervisionadas vê zero.
