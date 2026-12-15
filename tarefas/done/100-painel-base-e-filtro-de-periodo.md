# 100 · Painel: estrutura por papel e filtro de período

| Campo | Valor |
|---|---|
| Área | Painel |
| Escopo | Orçamento §2.6 (Dashboard por papel) |
| Depende de | 026, 031 |
| Ref. Azulia | `azulia:src/routes/_app.reino-central.tsx` (Reino Central); guia 03 §3.2 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Uma tela com conteúdo por papel, filtrada por período.

## O que fazer

- [x] Rota única que escolhe a visão pelo papel na escola ativa
- [x] Filtro universal: este mês, 30 dias, este ano, período de avaliação ativo, tudo, personalizado
- [x] Endpoints de indicadores agregados no banco (sem N+1: DES-08)
- [x] Gráficos carregados sob demanda (DES-24)
- [x] Componente de insights automáticos (frases geradas a partir dos indicadores)

## Critérios de aceite

- Trocar o período atualiza todos os blocos do painel

## Pontos em aberto

Nenhum.

## Notas de execução

- Rota única `/` escolhe os blocos pelo papel; filtro universal (este mês, 30 dias, este ano, período de avaliação
  ativo, tudo, personalizado) na URL: trocar o período recarrega todos os blocos.
- `GET /api/dashboard/school` agrega no banco com CTEs (turmas e alunos visíveis ao papel), sem N+1.
- Barras simples em CSS (série única na cor primária do cliente, valores em texto ao lado, tabela para os dados por
  turma), sem biblioteca de gráficos: nada pesado para carregar sob demanda.
- Insights gerados no frontend a partir dos indicadores (ocupação, pendências, sem avaliação, frequência baixa, sem nível).
