# 015 · PWA com manifest por cliente

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.7 |
| Depende de | 012 |
| Ref. Azulia | Guia 03 §3.11 (Azulia não tinha PWA) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

App instalável no celular e no computador com nome, ícone e cores de cada cliente.

## O que fazer

- [ ] Rota de `manifest.webmanifest` gerada por tenant (nome, ícones, `theme_color`, `background_color`)
- [ ] Geração dos ícones nos tamanhos exigidos a partir do logo/favicon do cliente
- [ ] Service worker com estratégia segura (sem cachear dados de um tenant para outro)
- [ ] Revisão de layout responsivo de todas as telas existentes

## Critérios de aceite

- Instalação funciona no Android (Chrome) e no desktop, com nome e ícone do cliente
- Lighthouse PWA sem erros bloqueantes

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
