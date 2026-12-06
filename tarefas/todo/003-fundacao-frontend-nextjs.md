# 003 · Fundação do frontend (Next.js + Tailwind + shadcn/ui)

| Campo | Valor |
|---|---|
| Área | Frontend |
| Escopo | Técnica |
| Depende de | — |
| Ref. Azulia | Guia 08 (mecanismo de marca); `azulia:AGENTS.md` §6 (regras de responsividade que nasceram de defeito real) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Criar `frontend/` com a base sobre a qual todas as telas serão construídas, sem identidade visual própria.

## O que fazer

- [ ] Next.js (App Router) + TypeScript + Tailwind CSS + shadcn/ui em `frontend/`
- [ ] Cliente HTTP tipado para a API .NET (base URL por ambiente, envio do token de sessão)
- [ ] Tokens de design como CSS variables neutras (placeholders) prontos para serem sobrescritos pela marca do tenant (012)
- [ ] Catálogo de textos PT-BR isolado (strings de UI fora dos componentes)
- [ ] Lint, format e type-check configurados
- [ ] Carregar a skill `frontend-workflow` / `ui-ux-pro-max` antes de montar a base visual

## Critérios de aceite

- `npm run build` e `npm run lint` verdes
- Página inicial renderiza usando só tokens (nenhuma cor/fonte fixa no componente)
- Funciona em 360px, 768px e 1280px sem rolagem horizontal

## Pontos em aberto

- Identidade visual do produto-base não definida: usar só placeholders neutros

## Notas de execução

_Preencher durante a execução._
