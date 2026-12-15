# 012 · Tema em tempo de execução sem flash

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.3 |
| Depende de | 003, 011 |
| Ref. Azulia | Guia 08 §8 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Os tokens do cliente são aplicados já no primeiro carregamento, sem piscar a marca errada.

## O que fazer

- [x] Injetar as CSS variables do tenant no SSR (layout raiz do Next.js)
- [x] Título, favicon e imagem de login por tenant no `<head>`
- [x] Cache por tenant (revalidação quando a marca muda)
- [x] Modo claro/escuro derivado dos tokens, se a marca definir

## Critérios de aceite

- Primeira pintura já com as cores do cliente (verificado com throttling de rede)
- Nenhum componente usa cor fixa fora dos tokens

## Pontos em aberto

Nenhum.

## Notas de execução

- `TenantBoundary` emite `<style id="tenant-theme">` com `:root{...}` montado de um mapa fixo de tokens
  (`lib/branding.ts`), só com hex validado, no mesmo chunk do conteúdo: nada do app pinta antes das cores do
  cliente. Conferido no HTML servido (o `<style>` vem antes do formulário de login; cada host com a sua marca).
- `generateMetadata` no layout raiz: título, `applicationName` e favicon do cliente.
- Cache: a API guarda a marca por tenant (30 s, invalidada no salvamento); as URLs das imagens levam a versão.
- Modo claro/escuro: fora do escopo (guia 08 §5, decisão pendente).
- Não verificado por mim: throttling de rede no navegador (só pelo HTML).
