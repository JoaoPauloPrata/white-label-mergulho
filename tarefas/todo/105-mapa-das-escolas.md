# 105 · Mapa das escolas

| Campo | Valor |
|---|---|
| Área | Painel |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 101, 032 |
| Ref. Azulia | `azulia:src/components/reino/BrazilSchoolsMap.tsx`; `azulia:src/lib/geocode.server.ts` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Mapa com a localização de cada escola do cliente, geocodificada pelo CEP.

## O que fazer

- [ ] Geocodificação do CEP no servidor, com cache e tolerância a falha do provedor
- [ ] Mapa no painel do administrador, carregado sob demanda
- [ ] Escola sem coordenadas não quebra o mapa

## Critérios de aceite

- Mapa renderiza com 50 escolas sem travar a tela

## Pontos em aberto

- Provedor de geocodificação e mapa base (sem custo ou com chave por ambiente)

## Notas de execução

_Preencher durante a execução._
