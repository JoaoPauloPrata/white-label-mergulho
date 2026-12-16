# 032 · Gestão das escolas do cliente

| Campo | Valor |
|---|---|
| Área | Configurações |
| Escopo | Orçamento §2.5 (administrador do cliente) |
| Depende de | 020, 022, 042 |
| Ref. Azulia | `azulia:src/routes/_app.guardioes-do-reino.tsx` (visão de rede do admin) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

O administrador do cliente cria, pausa e reativa escolas do próprio cliente.

## O que fazer

- [x] Listagem das escolas do cliente com busca, status e gestor
- [x] Criar escola: dados + gestor (convite) + turmas de espera padrão
- [x] Pausar e reativar escola (efeito no servidor, 025)
- [x] Geocodificação do CEP ao criar/editar (usada pelo mapa, 105)

## Critérios de aceite

- Escola criada já aparece no seletor do gestor convidado
- Administrador de um cliente não vê escolas de outro

## Pontos em aberto

Nenhum.

## Notas de execução

- Listar (busca, status, gestores), criar, editar, pausar e reativar escolas (feito junto com a 021). Escola nova nasce
  com as turmas de espera (042). O gestor é convidado pela tela da equipe (022) logo após criar; no provisionamento
  de cliente novo (016) o convite já sai junto.
- Teste: escola criada aparece no seletor de quem foi convidado (convite em duas escolas, `InvitationTests`);
  administrador de um cliente não vê escolas de outro (`AuthorizationTests`).
- Geocodificação do CEP fica com a 105 (mapa).
