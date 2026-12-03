# 08 · Marca por tenant e design tokens

> **Status:** adaptado ao AzuliaWhiteLabel em 2026-12-03 (Next.js + Tailwind + shadcn/ui no
> frontend, .NET + Dapper no backend).
>
> **Este documento não define identidade visual.** Nenhuma cor, fonte, logo, tom de voz ou nome de
> marca está decidido, nem para o produto-base nem para os clientes. O que está aqui é só o
> **mecanismo**: como uma marca difere da outra dentro do white label, onde isso fica guardado e o
> que o código pode e não pode fazer com isso. Quando a identidade do produto-base for definida, ela
> entra como os **valores** do tema padrão (seção 4), sem mudar nada do que está descrito aqui.

## 1. Princípio

**Marca é dado do tenant, não código.** Trocar de marca é trocar uma linha no banco, nunca alterar um
componente, um arquivo CSS ou fazer um novo deploy.

Consequências diretas:

- Nenhum componente conhece cor, fonte, logo ou nome de produto. Ele usa **tokens semânticos**
  (seção 2) e textos do catálogo de mensagens (seção 6).
- Todos os tenants usam o mesmo layout, os mesmos componentes e a mesma navegação. O que varia é só o
  que está listado no contrato de marca (seção 3). Pedido de cliente fora desse contrato é sinal de
  que falta um campo no contrato, não de que cabe um `if (tenant === ...)` no código.

### O que o Azulia ensinou (sem herdar a marca)

No Reino de Azulia, a identidade inteira era fixa no bundle: paleta em CSS estático, fontes importadas
no HTML global, logo em `public/`, nomes de tela que eram a própria metáfora da marca e textos
institucionais espalhados pelos componentes. O sistema de tokens era bem organizado. O problema era
estar **congelado no código**. Daí vêm as regras deste documento. Nenhum valor visual do Azulia é
referência para este produto.

## 2. Duas camadas de token

| Camada | O que é | Quem define | Varia por tenant? |
|---|---|---|---|
| **Semântica** | O contrato que os componentes usam: `--background`, `--foreground`, `--primary`, `--primary-foreground`, `--accent`, `--muted`, `--border`, `--ring`, `--radius`, `--font-sans`, `--font-heading`… | O produto (este repositório) | **Não.** Os **nomes** são fixos e iguais para todos |
| **Valor** | O que cada token semântico vale | O tema padrão ou o tenant | **Sim**, nos campos permitidos pelo contrato (seção 3) |

- Os nomes seguem a convenção do shadcn/ui (CSS custom properties consumidas pelo
  `tailwind.config`/`@theme`), para que os componentes do shadcn funcionem sem adaptação.
- **Componente só usa token semântico.** Classe como `bg-primary` ou `text-muted-foreground`: sim.
  `bg-[#...]`, `text-blue-600` ou `style={{ color: ... }}` com valor literal: não. Em revisão de
  código, cor literal em componente é bug.
- Token novo só entra quando um componente precisar de um **papel** novo (ex.: `--highlight`), nunca
  para encaixar uma cor específica de um cliente.

### Tokens de estado

`--success`, `--warning`, `--destructive` e `--info` comunicam significado (deu certo, atenção, erro).
**Proposta:** são do produto e não variam por tenant, para que "erro" tenha a mesma aparência em
qualquer marca e o contraste seja validado uma vez só. *(A confirmar.)*

## 3. Contrato de marca: o que o tenant pode variar

A lista é **fechada**. Campo novo entra por decisão de produto, com migration e validação.

| Campo | Obrigatório | Validação |
|---|---|---|
| Nome do produto (como o cliente chama a plataforma) | Sim | Texto curto, sem HTML |
| Logo (versão para fundo claro e, se houver, para fundo escuro) | Sim | Arquivo enviado ao nosso storage; tipo e tamanho limitados |
| Favicon / ícone do app (PWA) | Não (usa o padrão) | Idem |
| Cor primária | Sim | Hex `#RRGGBB`; contraste mínimo (seção 5) |
| Cor de destaque (secundária) | Não (derivada da primária ou do padrão) | Idem |
| Fonte do texto e fonte de títulos | Não (usa a do padrão) | Escolha de uma **lista fechada** (seção 7) |
| Imagem de fundo da tela de login | Não | Mesmo tratamento do logo |
| Rótulos de módulo | Não (usa o rótulo padrão) | Texto curto por módulo de uma lista fechada (seção 6) |
| Arredondamento (`--radius`) | Não | Um de poucos *presets* (ex.: reto / médio / arredondado) |

**Fica de fora do contrato:** layout, espaçamentos, ícones, componentes, estrutura de navegação,
animações, tokens de estado e qualquer CSS livre. **Nunca** aceitar CSS, HTML ou URL externa vindos do
tenant.

Tudo o que não for preenchido cai no tema padrão (seção 4). Assim, um tenant novo funciona com o
mínimo (nome, logo, cor primária).

## 4. Tema padrão (fallback)

Existe **um** conjunto completo de valores para todos os tokens semânticos, usado:

- quando o tenant não preencheu um campo opcional;
- nas telas fora de qualquer tenant (ex.: o painel do operador da plataforma);
- se o branding do tenant não puder ser carregado (falha nunca deixa a tela sem estilo).

**Os valores do tema padrão ainda não estão definidos.** Até a identidade do produto-base ser
decidida, o tema padrão é deliberadamente neutro (escala de cinzas do shadcn/ui) e serve só para
desenvolvimento.

## 5. Valores derivados e contraste

O tenant informa poucas cores. O resto é **derivado no backend**, quando o branding é salvo, e não no
navegador:

- `--primary-foreground` (texto sobre a cor primária) é escolhido por contraste.
- Variações como hover, fundo suave e anel de foco são calculadas a partir da cor base.
- **Contraste mínimo WCAG AA (4,5:1 para texto)** entre cada par usado em texto. Cor que não atinge
  esse mínimo é **recusada** na validação, com mensagem explicando o motivo. Ela não é corrigida em
  silêncio.

Guardar os valores derivados já calculados (e não recalcular a cada requisição) deixa o frontend
simples e garante que o que foi validado é o que aparece na tela.

**Modo escuro:** fora do escopo por ora. O mecanismo comporta, porque seria um segundo conjunto de
valores para os mesmos tokens, mas a decisão de oferecer ou não ainda está pendente.

## 6. Textos e nomenclatura

- **Nome do produto** vem do branding e é interpolado nas mensagens (`{productName}`). Nenhuma string
  de interface contém nome de marca fixo.
- Textos de interface em PT-BR ficam no **catálogo de mensagens**, isolados dos componentes (regra
  geral do repositório). É o mesmo mecanismo que permitiria i18n no futuro.
- **Nomes de módulo** (alunos, turmas, agenda etc.) têm um rótulo padrão neutro no catálogo.
  Identificadores internos (rotas, tabelas, código) são sempre técnicos e em inglês e nunca mudam.
- **Rótulos de módulo por tenant** estão no escopo (`docs/escopo-funcional.md` §2.2): o cliente pode
  sobrescrever o rótulo de exibição de cada módulo ("Tripulação" em vez de "Alunos"). Os rótulos ficam
  numa tabela de sobrescrita por tenant, aplicada sobre o catálogo. A chave é o identificador do
  módulo, de uma lista fechada, e o valor é texto curto validado como os demais campos de marca. A
  sobrescrita muda só o texto exibido, nunca a rota nem a permissão.
- E-mails transacionais usam o mesmo branding: nome do produto, logo, cor primária e domínio de envio
  do tenant (quando houver).

## 7. Fontes

- O app carrega uma **lista fechada** de famílias tipográficas (via `next/font`, auto-hospedadas). O
  tenant escolhe da lista e a escolha vira o valor de `--font-sans`/`--font-heading`.
- Não aceitar URL de fonte enviada pelo tenant: isso abre brecha para conteúdo externo arbitrário e
  quebra o desempenho (fonte fora do bundle, sem preload).
- Qual é a lista é decisão de identidade visual: **ainda não definida**.

## 8. Onde fica cada coisa

### Backend (.NET, `clean-architecture-dapper`)

- O branding faz parte do agregado `Tenant` como value object (`TenantBranding`), gravado na tabela
  `tenant_branding` (1:1 com `tenants`, `tenant_id` como chave). A validação (formato de cor,
  contraste, preset de raio, fonte da lista) fica **no domínio**, em `TenantBranding.Create`, e
  devolve `Result` com erro do catálogo.
- O comando de atualização do branding grava os valores informados **e** os derivados (seção 5) e
  incrementa `branding_version`, usado para invalidar cache.
- Leitura: a query `GetTenantByHost` devolve o `TenantBrandingDto` já pronto para virar CSS variables.
  É a única consulta do caminho crítico de toda página e precisa ser barata (índice em
  `tenant_hosts.host`).
- Arquivos (logo, favicon, fundo de login) ficam no storage, num caminho prefixado pelo `tenant_id`.
  O banco guarda só a referência. A URL pública é montada pelo backend, nunca recebida do cliente.

### Frontend (Next.js App Router)

1. O **middleware** resolve o tenant pelo `host` da requisição (nunca por header ou parâmetro enviado
   pelo cliente) e repassa o identificador às rotas.
2. O **layout raiz** (Server Component) busca o branding (cache por host, invalidado por
   `branding_version`) e renderiza um `<style>` com os valores em `:root { --primary: ...; }` **no
   HTML inicial**. Sem flash da marca errada, sem JavaScript no cliente para aplicar tema.
3. `generateMetadata` monta título, favicon e ícones a partir do branding. `app/manifest.ts` gera o
   manifest do PWA por tenant.
4. Componentes não sabem nada disso: só usam as classes dos tokens semânticos.

### Segurança da injeção

Os valores vão para dentro de um `<style>` e de atributos HTML. Por isso:

- **Só entram valores já validados no backend** (hex, preset, item de lista). Nada de string livre do
  tenant dentro do CSS. Isso impede injeção de CSS ou HTML.
- O frontend monta o `<style>` a partir de um mapa fixo de tokens conhecidos, ignorando chaves
  desconhecidas.

## 9. Responsividade

Independe de marca, mas vale registrar as regras que já causaram incidente no Azulia. Aqui elas são
aplicadas com Tailwind responsivo nativo (`sm:`/`md:`/`lg:`/`xl:`):

- Item flex com `min-w-0` (senão não encolhe abaixo do conteúdo).
- `minmax()` em grid sempre com `min(valor, 100%)`.
- Painel ancorado em um dos lados com `width: min(Npx, calc(100vw - 24px))`.
- Tabela larga rola dentro do próprio contêiner, sem estourar a página.
- Campo de formulário com no mínimo 16px de fonte no mobile (evita o zoom automático do iOS).

## 10. Checklist de revisão

- [ ] Nenhuma cor, fonte ou nome de marca literal em componente ou CSS de componente.
- [ ] Classe de cor sempre por token semântico.
- [ ] Texto de interface vem do catálogo, com `{productName}` onde aparece o nome do produto.
- [ ] Campo de branding novo: migration, validação no domínio e entrada nesta tabela (seção 3).
- [ ] Valor de branding que vai ao HTML/CSS passou pela validação do backend.

## 11. Decisões pendentes

| Decisão | Impacto |
|---|---|
| Identidade visual do produto-base (valores do tema padrão, lista de fontes) | Seções 4 e 7 |
| Tokens de estado fixos ou por tenant | Seção 2 |
| Modo escuro | Seção 5 |
| Quem edita o branding: o próprio tenant (self-service) ou só o operador da plataforma | Permissões (doc 02) e telas |
