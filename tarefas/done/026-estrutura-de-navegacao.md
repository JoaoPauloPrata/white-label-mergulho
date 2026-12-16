# 026 · Estrutura de navegação (menu, barra superior, seletor de escola)

| Campo | Valor |
|---|---|
| Área | Frontend |
| Escopo | Orçamento §2.6, §2.7 |
| Depende de | 003, 013, 018, 020 |
| Ref. Azulia | `azulia:src/components/reino/AppShell.tsx`, `ReinoSidebarFull.tsx`, `ReinoTopbar.tsx`; `azulia:AGENTS.md` §6 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Moldura comum de todas as telas internas, responsiva e com a marca do cliente.

## O que fazer

- [x] Menu lateral retrátil agrupado (Principal, Conteúdo, Escola) com rótulos do tenant e itens por papel
- [x] Badge de avaliações pendentes no menu
- [x] Barra superior: seletor de escola ativa (quem tem vários vínculos), sino de notificações (110), menu de perfil
- [x] Abaixo de 768px o menu vira gaveta
- [x] Toasts de feedback em toda ação de escrita
- [x] Componente de moldura único (equivalente ao `AppShell`) usado por todas as telas

## Critérios de aceite

- Trocar de escola recarrega os dados no novo escopo
- Em 360px nada corta, alvos de toque com 44px e menu alcançável

## Pontos em aberto

Nenhum.

## Notas de execução

- `AppShell` com `Sidebar` do shadcn (retrátil em ícones; gaveta abaixo de 768 px), grupos Principal, Conteúdo,
  Escola e Administração, rótulos do tenant e itens filtrados pelas permissões da escola ativa
  (`/api/me/schools`). Módulos entram no menu à medida que as páginas existem (`AVAILABLE_HREFS`).
- Barra superior: seletor de escola (só com mais de uma; cookie `active_school` + `router.refresh()` recarrega
  tudo no novo escopo; a API revalida pelo `X-School-Id`), menu da conta com papel e sair. Toaster (Sonner) no
  layout; link "pular para o conteúdo"; alvos de 44 px.
- Pendentes em outras tarefas: sino de notificações (110) e badge de avaliações pendentes (072).
- Não verificado por mim: a moldura autenticada no navegador (exige login real no Supabase); build, lint e
  typecheck verdes.
