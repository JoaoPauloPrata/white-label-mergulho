# 013 · Rótulos de módulo por cliente

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.2 |
| Depende de | 011 |
| Ref. Azulia | `docs/escopo-funcional.md` §7 (nomes neutros); guia 08 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | — |

## Objetivo

O cliente renomeia os módulos (Painel, Alunos e turmas, Agenda, Avaliações, Biblioteca, Conteúdo para famílias, Equipe, Mural, Configurações).

## O que fazer

- [ ] Catálogo de chaves de módulo com o nome neutro padrão
- [ ] Armazenar sobrescritas por tenant
- [ ] Menu, títulos de página e breadcrumbs leem o rótulo do tenant
- [ ] Tela de edição junto da marca (011)

## Critérios de aceite

- Renomear um módulo muda o menu e o título da tela só daquele cliente
- Rótulo vazio volta ao padrão

## Pontos em aberto

Nenhum. Os termos do domínio (aluno, turma, nível, aula...) ficam na tarefa 018, que reaproveita o
mesmo mecanismo de sobrescrita por tenant e a mesma tela de edição.

## Notas de execução

_Preencher durante a execução._
