# 090 · Gestão da equipe

| Campo | Valor |
|---|---|
| Área | Equipe |
| Escopo | Orçamento §2.6 (Equipe, convites e mural) |
| Depende de | 022, 023 |
| Ref. Azulia | `azulia:src/routes/_app.guardioes-do-reino.tsx` (visão do gestor); guia 03 §3.8 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | — |

## Objetivo

Tela da equipe da escola para o gestor.

## O que fazer

- [ ] Métricas: membros ativos, professores ativos, aguardando cadastro
- [ ] Lista com busca e filtros por papel e status (ativo, convite pendente, inativo)
- [ ] Editar membro: papel, vê todas as turmas, públicos atendidos
- [ ] Remover/desativar membro (sem apagar histórico de autoria)
- [ ] Ações de convite (022) e de redefinição de senha (023) na mesma tela

## Critérios de aceite

- Configuração "vê todas as turmas" muda de fato o que o coordenador vê na API
- Configuração de públicos atendidos é honrada nas telas que filtram por público (no Azulia ficou desligada: FUNC-29)

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
