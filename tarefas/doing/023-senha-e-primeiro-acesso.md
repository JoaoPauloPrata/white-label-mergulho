# 023 · Redefinição de senha e troca obrigatória no primeiro acesso

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.6 (Equipe) |
| Depende de | 022 |
| Ref. Azulia | Guia 02 §5; guardioes-do-reino (gerar código de redefinição); `azulia:src/routes/login.tsx` (fluxo com código) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | — |

## Objetivo

Sem e-mail transacional, a redefinição é mediada pelo gestor; a troca no primeiro acesso é exigida pela API.

## O que fazer

- [ ] Gestor gera código de redefinição (uso único, 24h); segredo nunca legível fora do servidor (R1)
- [ ] Login aceita o código e leva à definição de nova senha
- [ ] Flag `must_change_password` bloqueia a API (não só a tela) até a troca
- [ ] Senha temporária aleatória por convite/reset (no Azulia era fixa: SEG-08)

## Critérios de aceite

- Usuário com troca pendente recebe recusa em qualquer endpoint além da troca de senha
- Código usado ou vencido é recusado

## Pontos em aberto

- Política de senha inicial a confirmar (000)

## Notas de execução

_Preencher durante a execução._
