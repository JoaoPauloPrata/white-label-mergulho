# 043 · Cadastro de aluno com matrícula

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas) |
| Depende de | 041 |
| Ref. Azulia | RPC `create_student_with_enrollment`; `azulia:src/routes/_app.pequenos-azulianos.index.tsx` (Cadastro manual); `azulia:supabase/migrations-manual/20261020_guardian_contato_opcional.sql` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Cadastrar aluno e matricular numa turma em uma operação só.

## O que fazer

- [ ] Migration `students` e `enrollments` com `tenant_id`/`school_id`
- [ ] Campos: nome, nascimento, gênero, nível; responsável: nome obrigatório, telefone e e-mail opcionais
- [ ] Caso de uso transacional aluno + matrícula
- [ ] Notificação "aluno criado" (110)

## Critérios de aceite

- Falha na matrícula não deixa aluno órfão
- Professor não cadastra aluno

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
