# 042 · Turmas de espera

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 041 |
| Ref. Azulia | Guia 03 §3.3 (holding classes: Aguardando distribuição, Excluídos, Inativos); `azulia:src/lib/turmas-helpers.ts` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Cada escola tem turmas de espera fixas que mostram alunos que precisam de ação humana antes de entrar numa turma regular.

## O que fazer

- [x] Turmas de espera criadas automaticamente com a escola (por público): aguardando distribuição, excluídos, inativos
- [x] Não editáveis nem desativáveis como turma comum; nomes configuráveis
- [x] Destino padrão de alunos vindos de importação e integração

## Critérios de aceite

- Escola nova nasce com as turmas de espera
- Turma de espera não entra na agenda nem na ocupação

## Pontos em aberto

- Mecanismo a confirmar com o cliente (000)

## Notas de execução

- Três turmas de espera por escola (aguardando distribuição, excluídos, inativos), criadas junto com a escola (e pela
  migration para escolas já existentes). Não editáveis/desativáveis como turma comum; nome configurável
  (`/classes/{id}/holding-name`). Não têm professor nem capacidade; a agenda (060) as ignora.
- Por escola, não por público (decisão registrada).
- Desmatricular da última turma estaciona o aluno em "Aguardando distribuição"; desativar leva para "Inativos".
- Destino padrão da importação/integração: "Aguardando distribuição" (usado em 049 e 121).
