# 003 · Fundação do frontend (Next.js + Tailwind + shadcn/ui)

| Campo | Valor |
|---|---|
| Área | Frontend |
| Escopo | Técnica |
| Depende de | — |
| Ref. Azulia | Guia 08 (mecanismo de marca); `azulia:AGENTS.md` §6 (regras de responsividade que nasceram de defeito real) |
| Branch | `feat/003-frontend-foundation` |
| Início | 2026-12-09 |
| Conclusão | 2026-12-09 |

## Objetivo

Criar `frontend/` com a base sobre a qual todas as telas serão construídas, sem identidade visual própria.

## O que fazer

- [x] Next.js (App Router) + TypeScript + Tailwind CSS + shadcn/ui em `frontend/`
- [x] Cliente HTTP tipado para a API .NET (base URL por ambiente, envio do token de sessão)
- [x] Tokens de design como CSS variables neutras (placeholders) prontos para serem sobrescritos pela marca do tenant (012)
- [x] Catálogo de textos PT-BR isolado (strings de UI fora dos componentes)
- [x] Lint, format e type-check configurados
- [x] Carregar a skill `frontend-workflow` / `ui-ux-pro-max` antes de montar a base visual

## Critérios de aceite

- `npm run build` e `npm run lint` verdes
- Página inicial renderiza usando só tokens (nenhuma cor/fonte fixa no componente)
- Funciona em 360px, 768px e 1280px sem rolagem horizontal

## Pontos em aberto

- Identidade visual do produto-base não definida: usar só placeholders neutros

## Notas de execução

- **Versões:** Next.js 16.5.1 (App Router, Turbopack), React 19.3, Tailwind 4.3, shadcn/ui (preset
  `base-nova`, primitivos Base UI, ícones lucide), TypeScript 5. O `create-next-app` liga
  `cacheComponents` e `partialPrefetching`; mantidos. O `frontend/AGENTS.md` é gerado pelo Next e avisa que
  a API difere da versão conhecida: consultar `node_modules/next/dist/docs/` antes de usar recurso novo.
  Atenção para a 010: no Next 16 o `middleware` virou **`proxy`** (`getting-started/proxy.md`).
- **Tokens** (`src/app/globals.css`): nomes do shadcn (contrato do guia 08 §2), valores neutros (escala
  de cinza do shadcn) como placeholder. Removido o único matiz que veio no tema (`--sidebar-primary` no
  `.dark`). Fontes: pilha do sistema em `--font-sans`/`--font-heading` via `@theme`, sobrescrevíveis em
  `:root` pela marca (012). Removidas as fontes Geist, os SVGs e o favicon do template. `.dark` ficou como
  veio, mas não é aplicado (modo escuro é decisão pendente). `--success`/`--warning`/`--info` **não**
  foram criados: são cores de significado e o guia marca como "a confirmar"; entram quando a primeira tela
  precisar, junto com a decisão.
- **Textos:** `src/messages/pt-BR.ts` (objeto `as const` + `format` para `{productName}`). Nome do produto
  é o placeholder "Plataforma" até a marca do tenant (010/011).
- **Cliente HTTP** (`src/lib/api/`): `createApiClient({ baseUrl, getAccessToken })` devolve
  `ApiResult<T>` (`ok`/`error`), no mesmo espírito do `Result` do backend. Lê o ProblemDetails da API
  (`title` em PT-BR, `code`, `errors` por campo em camelCase); falha de rede vira `status: 0` e
  `Network.Unavailable`. Base URL: `API_BASE_URL` no servidor e `NEXT_PUBLIC_API_BASE_URL` no navegador
  (`frontend/.env.example`; `.env.local` git-ignored). O token vem de um provedor injetado: o mecanismo
  de sessão é decisão da 005. Tipos são escritos à mão por ora; gerar do OpenAPI é opção futura.
- **Página inicial:** título, descrição e um card "Status da API" que lê `/health` a cada requisição
  (`connection()` + `<Suspense>`; rota ◐ Partial Prerender). Sem o `connection()` a build tentava ler no
  prerender e a rota saía estática.
- **Ferramentas:** ESLint (config do Next), Prettier com `prettier-plugin-tailwindcss` e scripts
  `lint`, `typecheck`, `format`, `format:check`.
- **Verificado:** `format:check`, `lint`, `typecheck` e `build` verdes. Com `npm run dev`: API desligada →
  "Indisponível"; API + Postgres em container → "Conectada". Largura medida em iframes de 360, 768 e
  1280px: `scrollWidth` igual à largura nos três, sem rolagem horizontal (o Edge headless tem janela
  mínima de 504px, por isso a medição em iframe). A extensão Claude in Chrome não conectou.
- **Revisão `ui-ux-pro-max`:** contraste do `muted-foreground` sobre o fundo ≈ 4,7:1 (AA); status não
  depende só de cor (texto + ponto `aria-hidden`); `aria-live` no card; `lang="pt-BR"`, viewport sem
  bloqueio de zoom; nenhuma cor/fonte literal em componente. **Desvio:** os botões do shadcn têm 32–36px
  de altura, abaixo dos 44px de alvo de toque que a skill pede. Não mexi nos tamanhos agora (não há botão
  na página); revisar ao montar a primeira tela com ação (005/026).

## Conclusão

Base do frontend pronta e neutra: tokens semânticos sobrescrevíveis, catálogo de textos, cliente HTTP
tipado para a API e ferramentas de qualidade. Nenhuma identidade visual foi inventada.
