# 050 · Exclusão em massa por planilha

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 049 |
| Ref. Azulia | Guia 03 §3.3 (planilha com coluna "Ação" = "EXCLUIR") |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Remover vários alunos de uma vez por planilha, com prévia.

## O que fazer

- [x] Formato com coluna de ação; prévia com os alunos encontrados e não encontrados
- [x] Aplicação manda os alunos para a turma de excluídos (042), sem apagar histórico
- [x] Restrito a gestor/administrador

## Critérios de aceite

- Nenhum aluno é removido sem passar pela prévia

## Pontos em aberto

Nenhum.

## Notas de execução

- Aba "Excluir em massa" na mesma tela, só para gestor e administrador (a API recusa os demais).
- Planilha com `nome`, `nascimento` (opcional, desempata homônimos) e `acao`; só linhas `excluir` contam. Prévia lista
  encontrados, não encontrados e ignorados (homônimo sem data, já inativo, repetido).
- Aplicação em lote: encerra matrículas ativas, matricula na turma de inativos e desativa, sem apagar histórico.
- Teste: professor recebe 403; prévia não altera nada; aplicar desativa só os encontrados.
