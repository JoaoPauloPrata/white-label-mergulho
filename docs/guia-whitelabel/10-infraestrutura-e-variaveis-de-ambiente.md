# 10 · Infraestrutura e variáveis de ambiente

> Fonte: `wrangler.jsonc`, `vite.config.ts`, `.env` (só nomes de variável — nenhum valor real está
> reproduzido neste documento), `AGENTS.md` §1 do código-fonte.

## 1. Topologia de deploy atual

- **Hospedagem:** Cloudflare Workers, via `@cloudflare/vite-plugin` + `wrangler` (`wrangler.jsonc`:
  `compatibility_flags: ["nodejs_compat"]`, entrypoint `@tanstack/react-start/server-entry`).
- **Build:** Vite 7, configuração delegada quase inteiramente a um preset da Lovable
  (`@lovable.dev/vite-tanstack-config`) — inclui TanStack Start, React, Tailwind, resolução de path,
  injeção de `VITE_*`, dedupe de React/TanStack e plugins de detecção de sandbox. **Não redeclarar**
  esses plugins manualmente (o comentário no próprio `vite.config.ts` avisa: duplicar quebra o app).
- **Backend:** Supabase gerenciado (não self-hosted) — projeto único hoje: `dhpqltasfgcbcmrqokra`.
- **Sem CI/CD.** Deploy e migrations de banco são aplicados manualmente (via Lovable, via `wrangler`, ou
  via SQL Editor/MCP do Supabase). Um white label com múltiplos tenants **precisa** de pipeline
  automatizado antes de crescer — aplicar migration manualmente por tenant não escala.

## 2. Dois projetos Supabase no histórico — cuidado ao herdar este repositório

| Projeto | Uso | Onde referenciado |
|---|---|---|
| `dhpqltasfgcbcmrqokra` | **O real** — todo dado de produção vive aqui | Hardcoded em `src/lib/supabase.ts` (client) e `src/lib/supabase-admin.server.ts` (admin/service role) |
| `vhnbcigvoxnskuufhten` | Projeto "de fábrica" criado automaticamente pelo Lovable Cloud, **vazio**, vestigial | `.env` + `src/integrations/supabase/client.ts` (scaffolding não registrado — alterar não afeta o app) |

**Lição para a v2:** o client real do app **não lê variável de ambiente nenhuma** — está hardcoded no
código-fonte. Isso funciona para um produto de marca única, mas é **incompatível** com white label (cada
tenant, na estratégia B de `09-multi-tenancy-e-whitelabel-gaps.md`, teria seu próprio projeto Supabase).
Mesmo na estratégia A (banco compartilhado), prefira sempre resolver a URL/chave do Supabase a partir de
configuração de ambiente/tenant, nunca hardcoded no bundle do cliente.

## 3. Inventário de variáveis de ambiente (nomes — sem valores)

| Variável | Onde é lida | Sensibilidade |
|---|---|---|
| `SUPABASE_PROJECT_ID` / `SUPABASE_URL` / `SUPABASE_PUBLISHABLE_KEY` | `src/integrations/supabase/*` (scaffolding não usado em produção) | Pública (chave `anon`/publishable) |
| `VITE_SUPABASE_PROJECT_ID` / `VITE_SUPABASE_URL` / `VITE_SUPABASE_PUBLISHABLE_KEY` | Idem, expostas ao bundle client (prefixo `VITE_`) | Pública |
| `AZULIA_SB_SERVICE_ROLE_KEY` | `src/lib/supabase-admin.server.ts` — **só deve rodar no servidor** | 🔴 **Segredo real** — bypassa todo RLS |
| `SUPABASE_SERVICE_ROLE_KEY` | Citada no inventário como segredo server-side | 🔴 Segredo real |
| `PACTO_API_KEY_SANDBOX` | Código legado (`src/lib/pacto-sync.functions.ts`, marcado como órfão/candidato a remoção) | 🔴 Segredo real (chave global de terceiro — o próprio padrão que a integração nova corrigiu, ver `05-integracoes-externas.md`) |
| `API_KEY` | Linha solta em `.env`, sem consumidor identificado no código atual | 🔴 Segredo real não documentado — investigar antes de herdar |
| `pacto_reconciliacao_auth_header` | **Não é env var** — é um segredo gravado em `vault.secrets` do Postgres, usado pelo cron para autenticar a chamada à Edge Function | 🔴 Segredo real (equivalente à `service_role`) |

### ⚠️ Achado de higiene de segredo encontrado ao montar este guia (2026-09-13)

`.env` está **rastreado pelo Git** neste repositório (`git ls-files .env` confirma) e a versão
**commitada** (`HEAD`) hoje só contém as 6 variáveis públicas (`SUPABASE_*`/`VITE_SUPABASE_*`) — nenhum
segredo real no histórico verificado. Porém a **cópia local de trabalho** (`git status` mostra `.env`
modificado, não commitado) já tem `AZULIA_SB_SERVICE_ROLE_KEY` e `API_KEY` preenchidos com valores que
parecem reais (219 e 74 caracteres respectivamente — compatível com um JWT de service role e uma chave
de API). **Isso é exatamente o cenário que o próprio `docs/auditoria/integracao-pacto-estado.md` já
alertava:** `.gitignore` não cobre `.env`, então um `git add -A` (ou um commit "salvar tudo") publicaria
a `service_role` key — que dá acesso total ao banco, ignorando todo RLS — na íntegra do histórico do
Git, de forma praticamente irreversível (precisaria reescrever histórico **e** rotacionar a chave no
Supabase).

**Recomendação imediata (independente do projeto white label):**
1. Adicionar `.env` ao `.gitignore` (e `.env.example` só com nomes de variável, sem valor).
2. Mover `AZULIA_SB_SERVICE_ROLE_KEY`/`API_KEY` para um cofre de segredo do ambiente de execução
   (Cloudflare secret binding, variável de ambiente do painel Supabase/host — nunca arquivo versionado).
3. Se o valor atual já foi commitado em **algum** momento do histórico (verificar com
   `git log -p -- .env`), **rotacionar a chave no painel do Supabase** — remover do histórico sem
   rotacionar não resolve, a chave antiga continua válida.

## 4. Segredos guardados no Postgres (padrão a copiar, não a evitar)

Diferente das variáveis de ambiente acima, os segredos **por escola/tenant** já seguem o padrão certo —
`vault.secrets` do Supabase, nunca coluna legível por `anon`/`authenticated`:
- Credencial de integração Pacto por escola (`school_pacto_sync.secret_id` → `vault.secrets`).
- Header de autenticação do cron de reconciliação (`pacto_reconciliacao_auth_header`).

**Para a v2:** todo segredo que varia por tenant (não só integrações — também, por exemplo, uma futura
credencial de gateway de pagamento por cliente) deveria seguir este mesmo padrão desde o desenho inicial.

## 5. Cron jobs e Edge Functions em produção

| Job/Function | Tipo | Frequência | O que faz |
|---|---|---|---|
| `pacto-webhook` | Edge Function (Deno), `verify_jwt=false` | Sob demanda (chamada externa da Pacto) | Recebe eventos do ERP externo |
| `pacto-reconciliacao` | Edge Function (Deno), `verify_jwt=true` | Diária, 03h20, via `pg_cron` + `pg_net` | Reconcilia alunos com o ERP externo |
| `pacto_reconciliacao_invocar()` | Função SQL + `pg_cron` | Diária | Dispara a Edge Function acima com o header de autenticação do Vault |
| `apagar_alunos_inativos()` | Função SQL + `pg_cron` | Diária, 00:00 | Apaga (hard delete) alunos inativos há mais de 6 meses |
| `close_expired_evaluation_periods()` | RPC | Hoje disparada pelo **client** ao abrir uma tela | Candidata a virar `pg_cron` puro na v2 |

**Nota de infraestrutura:** `pg_net` (necessário para o `pg_cron` chamar uma Edge Function via HTTP)
precisa ser habilitado explicitamente por projeto Supabase — não vem ligado por padrão. `pg_cron` para
funções SQL puras (sem chamada HTTP, como `apagar_alunos_inativos`) não depende de `pg_net`.

## 6. Checklist de variáveis/segredos para provisionar um tenant novo (rascunho para a v2)

- [ ] URL + chave pública do projeto Supabase que atenderá o tenant (compartilhado ou dedicado, conforme
      a estratégia escolhida em `09-multi-tenancy-e-whitelabel-gaps.md`)
- [ ] `service_role` key **nunca** em variável de bundle/cliente — só em secret binding do runtime server
- [ ] Registro de domínio/subdomínio do tenant + certificado TLS (automatizável via Cloudflare for SaaS
      ou equivalente, se o white label suportar domínio próprio do cliente)
- [ ] Segredo de qualquer integração específica do tenant, gravado no Vault, nunca em coluna `public`
- [ ] Configuração de branding do tenant (ver `08-identidade-visual-design-tokens.md`)
