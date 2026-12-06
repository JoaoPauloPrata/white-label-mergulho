# 100 · Painel: estrutura por papel e filtro de período

| Campo | Valor |
|---|---|
| Área | Painel |
| Escopo | Orçamento §2.6 (Dashboard por papel) |
| Depende de | 026, 031 |
| Ref. Azulia | `azulia:src/routes/_app.reino-central.tsx` (Reino Central); guia 03 §3.2 |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Uma tela com conteúdo por papel, filtrada por período.

## O que fazer

- [ ] Rota única que escolhe a visão pelo papel na escola ativa
- [ ] Filtro universal: este mês, 30 dias, este ano, período de avaliação ativo, tudo, personalizado
- [ ] Endpoints de indicadores agregados no banco (sem N+1: DES-08)
- [ ] Gráficos carregados sob demanda (DES-24)
- [ ] Componente de insights automáticos (frases geradas a partir dos indicadores)

## Critérios de aceite

- Trocar o período atualiza todos os blocos do painel

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
