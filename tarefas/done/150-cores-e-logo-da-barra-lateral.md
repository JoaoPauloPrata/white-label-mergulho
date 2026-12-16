# 150 · Cores e logo da barra lateral

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Além do orçamento (pedido do usuário 2026-12-16) |
| Depende de | 011, 012, 026 |
| Ref. Azulia | Barra lateral do Azulia (logo grande no topo, fundo colorido) |
| Branch | `feat/sidebar-branding` |
| Início | 2026-12-16 |
| Conclusão | 2026-12-16 |

## Objetivo

O cliente escolhe a cor de fundo e a cor do texto da barra lateral, e o logo ganha uma área de destaque no
topo dela.

## O que fazer

- [x] Cor de fundo e cor do texto da barra lateral na marca do cliente (domínio, API, banco)
- [x] Validação de contraste do texto sobre o fundo (AA, 4,5:1)
- [x] Tokens da barra lateral aplicados no SSR, junto com o tema do cliente
- [x] Campos e prévia na tela "Marca e textos"
- [x] Área do logo maior e centralizada no topo da barra lateral

## Critérios de aceite

- Cores salvas por cliente e aplicadas na primeira pintura, sem afetar outros clientes
- Texto sem contraste suficiente é recusado com mensagem
- Logo legível com a barra aberta e recolhida

## Pontos em aberto

Nenhum.

## Notas de execução

- Ficou fora da faixa 010–019 (marca) porque ela não tinha número livre; numerada como 150 por decisão do
  usuário.
- Migration `0023_add_sidebar_colors` (colunas opcionais `sidebar_color` e `sidebar_foreground` em
  `tenant_branding`), aplicada no Supabase em 2026-12-16.
- `TenantBranding.UpdateSidebar`: sem cor de texto escolhida, usa branco ou preto (o de maior contraste) sobre
  o fundo; com cor escolhida, exige 4,5:1 sobre o fundo escolhido ou o padrão (`#fafafa`). Erro
  `Branding.SidebarContrastTooLow`.
- `ThemeDto` traz `sidebar` e `sidebarForeground` (efetiva); `overrides.sidebarForeground` traz só a escolhida.
- Frontend: `sidebarVars` (`lib/branding.ts`) deriva o fundo do item ativo/hover e as bordas com `color-mix`
  do texto sobre o fundo; o anel de foco usa a cor do texto. `SidebarLogo` (`app-shell.tsx`): logo até 80 px
  de altura; com a barra recolhida, mostra o favicon, o logo ou a inicial.
- Botão de esconder a barra: já existia (topo da página), mantido.
- Testado: testes de domínio e API; CSS servido conferido localmente. A barra com login não foi vista (sem
  usuário local), fica para conferência em produção.
- Em produção desde 2026-12-16 (merge `0e7bfde`).
