# 09 · Multi-tenancy atual × o que falta para White Label

> Este é o documento-síntese do guia: define o que já existe (reaproveitável) e o que precisa ser
> desenhado do zero para a plataforma deixar de ser "um produto único (Azulia) com vários clientes
> isolados por escola" e passar a ser "uma base de código que hospeda várias marcas/produtos
> independentes para diferentes donos de negócio".

## 1. Distinção que este documento assume

- **Multi-tenant (o que a Azulia já é):** vários clientes (escolas/organizations) usam a **mesma marca,
  mesmo domínio, mesma UI**, isolados entre si por dado (RLS + `school_id`).
- **White label (o que falta):** cada cliente do white label (um revendedor, uma franquia de software,
  um parceiro de negócio) recebe uma instância com **sua própria marca, seu próprio domínio, e
  potencialmente sua própria configuração comercial** (planos, limites, integrações habilitadas) — por
  baixo, rodando a mesma base de código e (idealmente) a mesma infraestrutura compartilhada, para manter
  o custo marginal baixo por cliente.

A Azulia resolveu bem a primeira camada. A segunda camada **não existe ainda** — é o que este guia
existe para mapear antes da construção.

## 2. O que já é reaproveitável tal como está

| Peça já pronta | Por que serve de base |
|---|---|
| `organizations` → `schools` → `school_members` | Já modela "uma rede com várias unidades operacionais e usuários com papéis por unidade" — é literalmente o modelo de tenant + sub-tenant que um white label com filiais precisa |
| `azulia_admin` (papel global acima de todas as escolas) | É o esqueleto do papel de "dono da instância" — só precisa ganhar um escopo (hoje é global de toda a plataforma; precisa virar por-tenant) |
| `schools.school_type = 'licenciado'` | Já existe o conceito de "parceiro/revendedor" com acesso restrito — próximo de um papel de "sub-white-label" |
| `schools.is_active` (pausar cliente sem apagar) | Mecanismo de suspensão por inadimplência/decisão comercial já existe, só precisa de acionamento automático (billing) |
| Padrão de credencial isolada por tenant no Vault (integração Pacto) | Copiar esse padrão para **qualquer** segredo específico de tenant (gateway de pagamento, outro ERP, WhatsApp Business etc.) |
| RLS como fronteira real de isolamento de dado (mesmo que incompleta hoje) | A arquitetura de segurança está no lugar certo (banco, não aplicação) — falta fechar as lacunas listadas em `06-seguranca-licoes-aprendidas.md` |

## 3. O que falta — mapeado por decisão de arquitetura

### 3.1 Camada de tenant acima de `organizations`
Hoje **não existe** uma tabela que represente "o cliente do white label" (o revendedor/franqueador dono
da marca). Precisa de algo como:

```
tenants (o cliente do white label)
  id, name, slug, custom_domain, status (trial/active/suspended/cancelled),
  plan_id, billing_customer_id, created_at
tenant_branding
  tenant_id, primary_color, secondary_color, logo_url, favicon_url,
  font_family, product_name, login_background_url, module_labels (jsonb)
tenant_admins (o "azulia_admin" de hoje, mas escopado a UM tenant em vez de global)
  tenant_id, user_id
```

`organizations`/`schools` passam a pendurar em `tenant_id` (toda escola pertence a uma organization, que
pertence a um tenant). Isso **não quebra** o modelo atual — só adiciona uma camada acima dele.

### 3.2 Duas estratégias de isolamento de dado entre tenants — decidir antes de codar

| Estratégia | Como funciona | Prós | Contras |
|---|---|---|---|
| **A. Banco compartilhado, `tenant_id` em toda tabela** (extensão natural do que já existe com `school_id`) | Um único projeto Supabase; RLS ganha mais uma camada de filtro (`tenant_id`) acima da de `school_id` | Custo de infraestrutura baixo; fácil de operar; migrations e updates de produto batem em todo mundo de uma vez | Um erro de RLS vaza dado **entre clientes de negócio diferentes**, não só entre escolas do mesmo cliente — o dano de qualquer lacuna de segurança listada em `06-seguranca-licoes-aprendidas.md` fica maior |
| **B. Um projeto Supabase por tenant** | Provisionamento automatizado de projeto novo por cliente (Supabase Management API) | Isolamento físico real — bug de RLS de um tenant não afeta outro; permite planos enterprise com "seu próprio banco" | Custo e complexidade operacional por tenant; migrations precisam rodar em N bancos; mais caro para clientes pequenos |
| **C. Híbrido** | Plano básico em banco compartilhado (A); plano enterprise migra para projeto dedicado (B) | Monetiza isolamento como feature premium | Mais complexo de construir e manter as duas vias ao mesmo tempo |

**Recomendação:** começar pela **estratégia A**, porque é a evolução direta do que já existe (só estende
o padrão `school_id` para `tenant_id`), **mas só depois de fechar as lacunas de RLS descritas em
`06-seguranca-licoes-aprendidas.md`** — multiplicar tenants sobre uma fronteira de segurança incompleta
multiplica o risco, não só a receita. Migrar tenants grandes para B fica como evolução futura (roadmap).

### 3.3 Resolução de tenant por domínio
Hoje o app aponta para **um** domínio (`plataformaazulia.lovable.app`) e **um** projeto Supabase
hardcoded no bundle (`src/lib/supabase.ts`). Para white label:
- Middleware/SSR resolve o tenant a partir do **host** da requisição (subdomínio `cliente.produto.com`
  ou domínio próprio do cliente via CNAME + verificação de propriedade).
- O tenant resolvido injeta: branding (tokens de tema), `tenant_id` usado no filtro de dado, e
  (se a estratégia B for adotada para aquele tenant) qual projeto Supabase usar.
- **Nunca resolver tenant por dado enviado pelo cliente sem validação** (ex.: um header arbitrário) —
  resolver sempre pelo host da requisição, verificado no servidor.

### 3.4 Segredos e configuração por tenant
Estender o padrão já usado para a credencial Pacto (`vault.secrets` + só `id` do segredo em coluna
`public`) para: chave de gateway de pagamento, credencial de e-mail transacional próprio (se o tenant
quiser enviar com o próprio domínio), qualquer chave de API de terceiro específica do cliente.

### 3.5 Billing e limites de plano — inexistente hoje, obrigatório para um white label comercial
Nada disso existe na base atual:
- Plano por tenant (quantidade de escolas, alunos, armazenamento, features habilitadas).
- Integração com gateway de pagamento/assinatura.
- Enforcement de limite (bloquear ou avisar ao ultrapassar) — hoje `schools.is_active` só serve para
  pausa manual, não para suspensão automática por inadimplência.
- Feature flags por plano (ex.: módulo de Certificação só no plano avançado).

### 3.6 Onboarding self-service de tenant
Hoje **toda** escola nova é criada manualmente por um `azulia_admin` (fluxo em "Guardiões do Reino").
Um white label que queira crescer sem intervenção manual por cliente precisa de:
- Fluxo de cadastro do próprio tenant (nome, domínio desejado, plano) com verificação de e-mail/CNPJ.
- Provisionamento automático (criar `organization` + `schools[0]` + `tenant_admin` inicial + tema
  padrão) — hoje esse provisionamento é feito manualmente por código de servidor (`createSchoolWithManager`).
- Trial/período de avaliação, se fizer parte do modelo comercial.

### 3.7 Observabilidade e suporte multi-tenant
Nada disso existe hoje (não há CI/CD nem telemetria centralizada): logging estruturado por tenant,
métricas de uso por tenant (para cobrança baseada em uso, se aplicável), e um painel interno para o
time do white label diagnosticar problemas de um tenant específico sem acessar dados de outros.

## 4. Coisas que **não** precisam mudar

- O modelo de papéis (`manager`/`coordinator`/`teacher`) dentro de uma escola já é genérico o
  suficiente para qualquer segmento vertical parecido (natação hoje; qualquer escola/curso/academia
  amanhã) — o vocabulário de nomes é que é específico de natação, não a estrutura de permissões.
- O padrão RLS + `createServerFn` como camadas de autorização é a arquitetura certa — só precisa ficar
  completo (`06-seguranca-licoes-aprendidas.md`) e ganhar mais uma dimensão de escopo (`tenant_id`).
- A modelagem pedagógica (níveis, competências, avaliação, progressão) é o produto em si — só deveria
  virar "vertical plugável" se o white label pretender vender para segmentos muito diferentes de escola
  de natação; caso contrário, mantenha como está e generalize só a marca.

## 5. Ordem de prioridade sugerida (ver detalhe de fases em `11-roadmap-de-construcao.md`)

1. Fechar as lacunas de segurança de RLS existentes (pré-requisito de qualquer multiplicação de tenant).
2. Introduzir `tenants`/`tenant_branding` e o middleware de resolução por domínio — sem isso não há
   white label, só um produto com um nome.
3. Migrar tokens de tema de CSS estático para dado carregado em runtime.
4. Billing e provisionamento self-service — só depois que o produto-base multi-marca está estável.
