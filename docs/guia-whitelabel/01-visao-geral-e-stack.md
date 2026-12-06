# 01 · Visão geral e stack técnica

> Fonte: auditoria em `REINO_DE_AZULIA/analise/`, código em `REINO_DE_AZULIA/codigo-fonte/plataformaazulia/`.
> Este guia descreve a plataforma **Reino de Azulia** como ela existe hoje, para servir de base ao
> desenho de uma versão **white label** (multi-cliente, com marca própria por cliente).

## O que é o produto

SaaS de **gestão de escolas de natação**: cadastro de alunos, turmas, chamada/frequência, avaliação
pedagógica com progressão de nível (gamificada — "mascotes" por nível), conteúdo de treinamento para
professores (biblioteca + certificação), mural social interno e importação de dados de um ERP externo
(Pacto Soluções).

O modelo comercial atual já tem uma camada de "rede": existe o conceito de **admin global (`azulia_admin`)**
que enxerga e administra **todas as escolas-cliente**, e um tipo de escola especial (`licenciado`) que é
mais um parceiro/revendedor do que uma escola operacional comum. Isso é relevante para o white label: a
plataforma **já nasceu multi-tenant por escola**, mas **nunca foi multi-marca** — há uma única identidade
visual e um único domínio para todos os clientes (ver `08-identidade-visual-design-tokens.md` e
`09-multi-tenancy-e-whitelabel-gaps.md`).

## Stack técnica

| Camada | Tecnologia | Observação |
|---|---|---|
| Frontend/SSR | **TanStack Start** (React 19) + **TanStack Router** + Vite 7 + TypeScript | Roteamento por arquivo em `src/routes/` |
| UI | **Radix UI** (primitivos) + **Tailwind CSS 4** + `lucide-react` (ícones) + `sonner` (toasts) | Boa parte da UI usa `style` inline (ver seção de responsividade no `AGENTS.md` do código-fonte) em vez de classes Tailwind — decisão herdada do gerador Lovable |
| Formulários | `react-hook-form` + `zod` | Validação client-side |
| Gráficos/relatórios | `recharts` (dashboards), `react-simple-maps` + `d3-geo` (mapa do Brasil), `jspdf` + `jspdf-autotable` (PDFs de avaliação/certificado/frequência), `xlsx` (exportação Excel), `html2canvas` | |
| Backend | **Supabase**: Postgres + PostgREST (API REST automática) + GoTrue (Auth) + Storage + Realtime + Edge Functions (Deno) | Projeto único hoje: `dhpqltasfgcbcmrqokra` |
| Autorização | Row Level Security (RLS) no Postgres + `createServerFn` (server functions do TanStack Start) para operações sensíveis | Ver `02-papeis-e-permissoes.md` e `06-seguranca-licoes-aprendidas.md` |
| Deploy | **Cloudflare Workers** via `@cloudflare/vite-plugin` + `wrangler` | `wrangler.jsonc` na raiz do projeto |
| Geração original | **Lovable** (`lovable.dev`) — o projeto nasceu de um "prompt de fundação" (`README.md`) e segue recebendo alterações via prompt | Não há CI/CD tradicional; migrations de banco são aplicadas manualmente (SQL Editor ou MCP do Supabase) |
| Gerenciador de pacotes | `bun` | `bunfig.toml`, `bun.lock` |

## Por que isso importa para o white label

1. **SSR real, mas sem uso real de SSR.** Nenhuma rota usa `loader` do TanStack Router — todo dado é
   buscado no client depois da hidratação. Um rebuild pode aproveitar o SSR de verdade (dado já
   presente no primeiro HTML) sem mudar de framework.
2. **RLS é a fronteira de segurança, mas hoje é incompleta.** A maior parte das regras de autorização
   vive no componente React (esconder botão, redirecionar rota) e não no banco. Isso **precisa** ser
   invertido na v2 — ver `06-seguranca-licoes-aprendidas.md`. Um white label multiplicará o número de
   clientes com acesso à mesma API; qualquer regra que hoje só existe na tela vira um vazamento entre
   clientes.
3. **Um projeto Supabase para tudo.** Todos os clientes (escolas) compartilham o mesmo projeto, banco e
   Storage, isolados só por `school_id` + RLS. Isso é o modelo certo para "multi-tenant SaaS clássico"
   e é **reaproveitável para white label** desde que (a) a marca/tema deixe de ser hardcoded no bundle e
   passe a ser dado (por tenant/domínio) e (b) a fronteira de dados entre tenants seja auditada e fechada
   de verdade — não só no front. Ver `09-multi-tenancy-e-whitelabel-gaps.md` para as opções de arquitetura
   (schema único multi-tenant vs. projeto Supabase por cliente vs. híbrido).
4. **`bun` + Cloudflare Workers é uma escolha leve e barata**, adequada a um SaaS white label com muitos
   clientes pequenos (custo marginal baixo por tenant). Vale manter, endereçando os gargalos listados em
   `07-desempenho-licoes-aprendidas.md` antes de escalar o número de clientes.

## Dependências completas (para orçar a reescrita/fork)

Ver `codigo-fonte/plataformaazulia/package.json`. Resumo por função:

- **Roteamento/SSR:** `@tanstack/react-start`, `@tanstack/react-router`, `@tanstack/router-plugin`
- **Dados:** `@supabase/supabase-js`, `@tanstack/react-query` (**instalado mas não usado hoje** — achado
  DES-22; a v2 deveria efetivamente usá-lo)
- **UI:** `@radix-ui/*` (accordion, dialog, dropdown, popover, select, tabs, tooltip, etc.), `tailwindcss`,
  `class-variance-authority`, `cmdk`, `vaul`, `embla-carousel-react`, `react-resizable-panels`
- **Formulário:** `react-hook-form`, `@hookform/resolvers`, `zod`, `input-otp`, `react-day-picker`
- **Documentos/mídia:** `jspdf`, `jspdf-autotable`, `xlsx`, `html2canvas`
- **Visualização:** `recharts`, `react-simple-maps`, `d3-geo`
- **Deploy:** `@cloudflare/vite-plugin`, `wrangler`, `nitro`

## Convenções gerais do código-fonte atual

- Idioma: **português** em textos de interface, comentários e nomes de tela/rota (`reino-central`,
  `pequenos-azulianos`, `mare-do-dia` etc.) — a marca usa uma metáfora de "reino/oceano". Um white label
  provavelmente **não** deve herdar os nomes fantasiosos da marca Azulia; ver `08-identidade-visual-design-tokens.md`.
- Sem CI/CD; sem testes automatizados (não há pasta `tests`/`__tests__` no projeto).
- `tsc --noEmit` e `eslint` são usados como verificação manual antes de aplicar mudanças — não fazem
  parte de um pipeline.
