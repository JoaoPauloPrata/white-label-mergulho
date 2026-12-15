# 043 · Cadastro de aluno com matrícula

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas) |
| Depende de | 041 |
| Ref. Azulia | RPC `create_student_with_enrollment`; `azulia:src/routes/_app.pequenos-azulianos.index.tsx` (Cadastro manual); `azulia:supabase/migrations-manual/20261020_guardian_contato_opcional.sql` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Cadastrar aluno e matricular numa turma em uma operação só.

## O que fazer

- [x] Migration `students` e `enrollments` com `tenant_id`/`school_id`
- [x] Campos: nome, nascimento, gênero, nível; responsável: nome obrigatório, telefone e e-mail opcionais
- [x] Caso de uso transacional aluno + matrícula
- [x] Notificação "aluno criado" (110)

## Critérios de aceite

- Falha na matrícula não deixa aluno órfão
- Professor não cadastra aluno

## Pontos em aberto

Nenhum.

## Notas de execução

- `students` e `enrollments` (migration `0009`, **não aplicada**), com FKs compostas por tenant. Cadastro + matrícula na
  mesma transação; teste: turma lotada recusa e não sobra aluno.
- Professor não cadastra (matriz `ManageStudents`).
- Notificação "aluno criado" fica para a 110.
