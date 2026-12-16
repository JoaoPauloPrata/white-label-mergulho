# 051 · Relatórios exportáveis

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 046, 062 |
| Ref. Azulia | `azulia:src/routes/_app.pequenos-azulianos.index.tsx` (Gerar relatórios); guia 03 §3.3 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Relatórios do módulo de alunos, com filtro de período.

## O que fazer

- [x] Frequência (PDF)
- [x] Progressões de nível (PDF)
- [x] Alunos ativos (PDF)
- [x] Alunos excluídos (Excel)
- [x] Seleção de tipo e período (mês atual, último trimestre, ano letivo, personalizado)
- [x] PDF com a marca do cliente (logo e cores)

## Critérios de aceite

- Relatórios respeitam o escopo do papel (professor só as próprias turmas)

## Pontos em aberto

Nenhum.

## Notas de execução

- Página `/reports` (menu "Relatórios", quem vê alunos): tipo e período (mês atual, último trimestre, ano letivo,
  personalizado).
- Frequência em PDF (062), progressões de nível em PDF, alunos ativos em PDF e alunos excluídos em Excel (.xlsx com
  ClosedXML, licença MIT).
- PDFs pelo modelo do cliente: novo tipo de modelo "Outros relatórios" (`report`), editável em /branding. **A migration
  `0015` (ainda não aplicada) foi alterada para aceitar esse tipo.**
- **Decisão:** "ano letivo" = 1º de janeiro até hoje.
- Escopo: alunos com matrícula em turma visível ao usuário (professor só as próprias turmas).
- Teste: Excel do gestor traz os dois excluídos, o do professor só o da turma dele; PDFs gerados para o professor.
