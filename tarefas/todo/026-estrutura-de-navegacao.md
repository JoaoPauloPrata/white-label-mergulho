# 026 · Estrutura de navegação (menu, barra superior, seletor de escola)

| Campo | Valor |
|---|---|
| Área | Frontend |
| Escopo | Orçamento §2.6, §2.7 |
| Depende de | 003, 013, 018, 020 |
| Ref. Azulia | `azulia:src/components/reino/AppShell.tsx`, `ReinoSidebarFull.tsx`, `ReinoTopbar.tsx`; `azulia:AGENTS.md` §6 |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Moldura comum de todas as telas internas, responsiva e com a marca do cliente.

## O que fazer

- [ ] Menu lateral retrátil agrupado (Principal, Conteúdo, Escola) com rótulos do tenant e itens por papel
- [ ] Badge de avaliações pendentes no menu
- [ ] Barra superior: seletor de escola ativa (quem tem vários vínculos), sino de notificações (110), menu de perfil
- [ ] Abaixo de 768px o menu vira gaveta
- [ ] Toasts de feedback em toda ação de escrita
- [ ] Componente de moldura único (equivalente ao `AppShell`) usado por todas as telas

## Critérios de aceite

- Trocar de escola recarrega os dados no novo escopo
- Em 360px nada corta, alvos de toque com 44px e menu alcançável

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
