# 015 · PWA com manifest por cliente

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.7 |
| Depende de | 012 |
| Ref. Azulia | Guia 03 §3.11 (Azulia não tinha PWA) |
| Branch | `feat/015-pwa` |
| Início | 2026-12-16 |
| Conclusão | — |

## Objetivo

App instalável no celular e no computador com nome, ícone e cores de cada cliente.

## O que fazer

- [x] Rota de `manifest.webmanifest` gerada por tenant (nome, ícones, `theme_color`, `background_color`)
- [x] Geração dos ícones nos tamanhos exigidos a partir do logo/favicon do cliente
- [x] Service worker com estratégia segura (sem cachear dados de um tenant para outro)
- [ ] Revisão de layout responsivo de todas as telas existentes

## Critérios de aceite

- Instalação funciona no Android (Chrome) e no desktop, com nome e ícone do cliente
- Lighthouse PWA sem erros bloqueantes

## Pontos em aberto

Nenhum.

## Notas de execução

- 2026-12-16: `src/app/manifest.ts` lê o cliente pelo host: nome, `short_name` (até 12 caracteres), `theme_color` =
  primária do cliente (branco sem tema), fundo branco (identidade do produto não definida: só tokens neutros).
- Ícones em `src/app/pwa-icon/[variant]/route.tsx` com `ImageResponse`: 192, 512, maskable (logo dentro da zona
  segura de 80%) e apple (180, ligado no `layout.tsx` com `appleWebApp`). A logo é lida pela API no host do cliente
  e só PNG/JPEG são desenhados (o renderizador não aceita WebP); sem logo ou com WebP, a inicial do nome na primária
  do cliente com a cor de contraste que a API calcula. A versão da marca vai na URL (`?v=`), então logo nova troca
  o ícone. Cache de 1 dia por host.
- `public/sw.js`: só guarda `/_next/static/` (arquivos com hash, iguais para todos os clientes); páginas, `/api` e
  imagens da marca vão sempre à rede, então nada de um cliente, escola ou usuário fica no aparelho. Registrado só
  em produção (`src/components/service-worker.tsx`); `sw.js` sem cache (`next.config.ts`).
- `proxy.ts` deixa passar manifest, ícones e `sw.js` sem sessão (o navegador busca sem cookie).
- Conferido no `next start` local apontando para a API de produção com o host do cliente operador: manifest com
  nome e cor do cliente, os quatro ícones em PNG, variante inválida 404, `sw.js` com `no-store`. Typecheck, lint e
  build verdes.
- Parado aqui: (1) revisão responsiva de todas as telas, que precisa navegar logado (não foi feita); (2) critérios de
  aceite — instalar no Android (Chrome) e no desktop e rodar o Lighthouse — só depois do deploy. O Lighthouse 12
  tirou a categoria PWA; a checagem vira o painel Application do Chrome (manifest e instalabilidade).
- 2026-12-16 (revisão responsiva, parcial; branch `fix/schedule-sidebar-overlap`): na agenda, arrastar a grade para o
  lado rolava a página toda e a coluna de horários (sticky, `z-10`) passava por cima da barra lateral (também `z-10`).
  `SidebarInset` ganhou `min-w-0` (só o contêiner com `overflow-x-auto` rola; vale para painéis, relatório de
  frequência e integrações) e a grade da agenda ganhou `isolate` (o `z-index` da coluna fica preso a ela).
  Typecheck e lint verdes; não conferido no navegador logado.
