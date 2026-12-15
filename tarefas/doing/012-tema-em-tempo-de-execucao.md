# 012 · Tema em tempo de execução sem flash

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.3 |
| Depende de | 003, 011 |
| Ref. Azulia | Guia 08 §8 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | — |

## Objetivo

Os tokens do cliente são aplicados já no primeiro carregamento, sem piscar a marca errada.

## O que fazer

- [ ] Injetar as CSS variables do tenant no SSR (layout raiz do Next.js)
- [ ] Título, favicon e imagem de login por tenant no `<head>`
- [ ] Cache por tenant (revalidação quando a marca muda)
- [ ] Modo claro/escuro derivado dos tokens, se a marca definir

## Critérios de aceite

- Primeira pintura já com as cores do cliente (verificado com throttling de rede)
- Nenhum componente usa cor fixa fora dos tokens

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
