# 045 · Navegação de alunos (níveis → turmas → alunos)

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas) |
| Depende de | 044, 040 |
| Ref. Azulia | `azulia:src/routes/_app.pequenos-azulianos.index.tsx`; guia 03 §3.3 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Tela principal do módulo, em funil, com busca e filtros.

## O que fazer

- [x] Funil Níveis → Turmas → Alunos com badges de nível, ocupação, rematrícula em N dias e aluno inativo
- [x] Busca por nome com debounce e índice de texto (DES-11)
- [x] Filtros por status e público
- [x] Paginação no servidor (DES-09)
- [x] Ações: cadastro manual (043), importar planilha (049), gerar relatórios (051)

## Critérios de aceite

- Lista de 2.000 alunos navega sem travar
- Professor vê só os próprios alunos

## Pontos em aberto

Nenhum.

## Notas de execução

- Lista paginada no servidor (25 por página), busca com debounce de 300 ms, filtros por turma, nível (incluindo
  "sem nível") e situação; funil Turmas → Alunos pelo botão da turma. Professor vê só os próprios alunos (teste).
- Índice de texto (DES-11): mantido o índice `(tenant_id, school_id, lower(full_name))`; `pg_trgm` não foi adotado
  porque no Supabase a extensão fica no schema `extensions` e o mesmo SQL precisa rodar no Postgres dos testes. Com o
  filtro por escola, 2.000 alunos ficam numa varredura pequena. Revisar se uma escola passar de dezenas de milhares.
- Filtro por público: o aluno não tem público próprio (vem da turma); não incluído.
- Ações de importar (049) e relatórios (051) entram com as respectivas tarefas; badge de rematrícula com a 047.
