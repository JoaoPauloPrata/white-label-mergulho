# 101 · Painel do administrador (visão da rede)

| Campo | Valor |
|---|---|
| Área | Painel |
| Escopo | Orçamento §2.6 (Dashboard por papel) |
| Depende de | 100 |
| Ref. Azulia | Reino Central (Visão geral da rede) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Indicadores de todas as escolas do cliente (e de todos os clientes, para o administrador da plataforma).

## O que fazer

- [x] KPIs: escolas ativas, licenciados, alunos na rede, turmas, avaliações em dia, certificação da equipe
- [x] Alunos por escola e crescimento acumulado da rede
- [x] Insights da rede
- [x] Seleção de escola para descer ao painel do gestor
- [x] Mapa das escolas (105)

## Critérios de aceite

- Números somam exatamente os das escolas individuais

## Pontos em aberto

Nenhum.

## Notas de execução

- `GET /api/dashboard/network` (admin): por escola (alunos, turmas, avaliações feitas/esperadas) e totais calculados
  como soma das escolas (teste). KPIs: escolas ativas, licenciadas, alunos, turmas, avaliações em dia; alunos por escola;
  crescimento; "Abrir" troca a escola ativa para descer ao painel do gestor.
- **Faltam:** certificação da equipe (083) e mapa das escolas (105).
