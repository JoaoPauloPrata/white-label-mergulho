# 030 · Configurações da escola

| Campo | Valor |
|---|---|
| Área | Configurações |
| Escopo | Orçamento §2.6 (Configurações da escola) |
| Depende de | 020, 021 |
| Ref. Azulia | `azulia:src/routes/_app.nucleo-do-reino.tsx` (Núcleo do Reino); guia 03 §3.9 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Tela de configurações da escola para gestor e administrador.

## O que fazer

- [x] Dados da escola: nome, cidade, UF, CEP
- [x] Preferências de notificação por tipo (toggles) — honradas de fato pelo motor de notificação (110, 111), não só salvas
- [x] Atalho para períodos de avaliação (031) e para o cartão de integração (120)

## Critérios de aceite

- Desligar um tipo de notificação faz a escola deixar de recebê-lo

## Pontos em aberto

- No Azulia os toggles não estavam ligados a motor nenhum (guia 03 §3.9): não repetir

## Notas de execução

- Dados da escola editáveis pela gestão (`PUT /api/school/details`), regra "professores podem aprovar" e preferências
  de notificação por tipo (`school_settings`, migration `0008`). As preferências são lidas pelo `Notifier` e pelo job de
  alertas: tipo desligado não é criado (testes em `NotificationTests` e `AlertJobTests`).
- Tela `/settings` com dados, regras, notificações e períodos (031). O cartão de integração entra com a 120.
