# 024 · Completar perfil

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 020 |
| Ref. Azulia | `azulia:src/routes/completar-perfil.tsx`; guia 02 §5 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Contas sem CPF, telefone ou nascimento completam o perfil antes de usar a plataforma (o CPF sai no certificado, 084).

## O que fazer

- [x] Tela de completar perfil com máscara e validação de CPF e telefone
- [x] Redirecionamento automático quando faltar dado obrigatório
- [x] Tela "Meu perfil" para editar os próprios dados e trocar senha
- [x] CPF/telefone/nascimento visíveis só a quem precisa (achado SEG-07 do Azulia)

## Critérios de aceite

- Usuário sem CPF é levado ao formulário e não acessa o resto até completar

## Pontos em aberto

Nenhum.

## Notas de execução

- `GET/PUT /api/me/profile` (dados pessoais só do próprio usuário). `/api/me/schools` devolve `profileComplete`; a
  moldura manda para `/account` enquanto faltar CPF, telefone ou nascimento.
- O bloqueio do perfil incompleto é só de tela (é qualidade de dado, não segurança); o da troca de senha é na API.
- CPF/telefone de colegas só aparecem para quem gere a equipe (`TeamQueries`, SEG-07).
