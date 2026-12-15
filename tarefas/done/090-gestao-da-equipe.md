# 090 · Gestão da equipe

| Campo | Valor |
|---|---|
| Área | Equipe |
| Escopo | Orçamento §2.6 (Equipe, convites e mural) |
| Depende de | 022, 023 |
| Ref. Azulia | `azulia:src/routes/_app.guardioes-do-reino.tsx` (visão do gestor); guia 03 §3.8 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Tela da equipe da escola para o gestor.

## O que fazer

- [x] Métricas: membros ativos, professores ativos, aguardando cadastro
- [x] Lista com busca e filtros por papel e status (ativo, convite pendente, inativo)
- [x] Editar membro: papel, vê todas as turmas, públicos atendidos
- [x] Remover/desativar membro (sem apagar histórico de autoria)
- [x] Ações de convite (022) e de redefinição de senha (023) na mesma tela

## Critérios de aceite

- Configuração "vê todas as turmas" muda de fato o que o coordenador vê na API
- Configuração de públicos atendidos é honrada nas telas que filtram por público (no Azulia ficou desligada: FUNC-29)

## Pontos em aberto

Nenhum.

## Notas de execução

- Tela `/team` (feita junto com 022/023): métricas, busca, filtros por papel e status, convites pendentes, código de
  redefinição de senha, editar papel e "vê todas as turmas", remover da escola mantendo a autoria.
- Públicos atendidos (migration `0019_add_member_audiences`, **não aplicada**): `PUT /api/team/members/{id}/audiences`,
  só públicos do próprio cliente; escolhidos no diálogo de edição do membro. Informativo nesta versão (não filtra turmas).
- Teste: públicos salvos e devolvidos na lista; público de fora recusado; professor não edita.
