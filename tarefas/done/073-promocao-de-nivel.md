# 073 · Promoção de nível e realocação

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica) |
| Depende de | 072, 044 |
| Ref. Azulia | `azulia:src/lib/level-promotion.ts`; Portal de Nível (Aguardando promoção de nível); FUNC-09 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Promover o aluno de nível a partir da avaliação aprovada, com realocação de turma feita pela gestão.

## O que fazer

- [x] Aprovação por coordenador/gestor promove na hora e oferece realocação de turma
- [x] Auto-aprovação do professor deixa a promoção pendente de confirmação da gestão
- [x] Histórico de níveis do aluno (`student_level_history`)
- [x] Notificação de progressão de nível

## Critérios de aceite

- Professor não consegue mudar aluno de turma por nenhum caminho

## Pontos em aberto

Nenhum.

## Notas de execução

- Atingir a fase máxima: aprovação pela gestão promove na hora ao próximo nível ativo; autoaprovação deixa a promoção
  pendente até a gestão confirmar ou manter (teste). Histórico em `student_level_history`.
- Professor não muda aluno de turma por nenhum caminho: mover/matricular exigem `ManageStudents` e a decisão de
  promoção também (teste: 403). A realocação de turma é feita pela ficha do aluno.
- Notificação de progressão fica para a 110.
