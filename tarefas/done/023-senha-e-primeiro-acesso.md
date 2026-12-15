# 023 · Redefinição de senha e troca obrigatória no primeiro acesso

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.6 (Equipe) |
| Depende de | 022 |
| Ref. Azulia | Guia 02 §5; guardioes-do-reino (gerar código de redefinição); `azulia:src/routes/login.tsx` (fluxo com código) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Sem e-mail transacional, a redefinição é mediada pelo gestor; a troca no primeiro acesso é exigida pela API.

## O que fazer

- [x] Gestor gera código de redefinição (uso único, 24h); segredo nunca legível fora do servidor (R1)
- [x] Login aceita o código e leva à definição de nova senha
- [x] Flag `must_change_password` bloqueia a API (não só a tela) até a troca
- [x] Senha temporária aleatória por convite/reset (no Azulia era fixa: SEG-08)

## Critérios de aceite

- Usuário com troca pendente recebe recusa em qualquer endpoint além da troca de senha
- Código usado ou vencido é recusado

## Pontos em aberto

- Política de senha inicial a confirmar (000)

## Notas de execução

- Gestor gera código de redefinição (24 h, uso único, hash) para membro da escola ativa; gestor não redefine admin nem
  a si mesmo. A pessoa usa o código em `/reset-password` e define a senha nova direto: **não existe senha temporária**
  (nem fixa como no Azulia, SEG-08, nem aleatória).
- `must_change_password` bloqueia a API inteira (`Access.PasswordChangeRequired`) menos `/me`, `/me/schools`,
  `/me/profile` e `/me/password` (teste). Hoje nada liga a flag: fica para provisionamento/uso administrativo.
- Troca de senha própria em `/account` confere a senha atual no Supabase.
- Política de senha inicial (ponto do 000): resolvida por não haver senha inicial; registrada no doc de revisão.
