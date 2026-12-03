# 07 · Lições de desempenho (aplicar desde o primeiro commit da v2)

> Fonte: `analise/03-desempenho/desempenho.md`. A base atual é pequena (334 alunos, 6 escolas) e
> "não está lenta hoje" — mas a análise mediu que **quase todo custo é linear ou quadrático no volume de
> dados**, sem nenhuma contenção no código. Um white label multiplica o número de tenants (e portanto o
> volume agregado) rapidamente; os mesmos padrões que hoje são "risco de escala" viram incidente real
> muito antes do esperado. Este documento converte os 25 achados de desempenho em práticas a adotar
> desde o início, não em débito técnico a pagar depois.

## A causa raiz que explica a maior parte do resto

As funções usadas dentro de **toda** policy de RLS (`get_my_school_ids()` e equivalentes) precisam ser
marcadas **`STABLE`** no Postgres. Sem isso, o planejador as trata como `VOLATILE` e as reexecuta **uma
vez por linha examinada** — medido: uma consulta que deveria custar +1 `seq_scan` custou **+309**.
Como essas funções entram em ~80% das policies de um schema multi-tenant típico, esse único detalhe
(3 linhas de `ALTER FUNCTION ... STABLE`) tem efeito multiplicativo em todo o banco.

**Regra para a v2:** toda função usada dentro de uma policy de RLS **nasce** com a volatilidade correta
declarada (`STABLE` se só lê e não depende de side effects por chamada) e `search_path` fixo — isso
também fecha uma lição de segurança de graça (`06-seguranca-licoes-aprendidas.md`, R7).

## Regras a adotar desde o início (não como otimização depois)

| # | Prática | Por quê (evidência da Azulia) |
|---|---|---|
| 1 | **Toda função de RLS é `STABLE`/`IMMUTABLE`** conforme o caso, nunca deixada no default `VOLATILE` | Ganho medido de 2,9× em custo e 2,4× em I/O lógico já com apenas 334 linhas — cresce com o volume |
| 2 | **Índice em toda FK usada em filtro ou policy**, desde a migration que cria a tabela | 48 FKs sem índice encontradas; duas tabelas pequenas (16 e 2 linhas) receberam >1 milhão e >1,3 milhão de varreduras cada, respectivamente |
| 3 | **Paginar toda listagem desde o primeiro protótipo** (`.range()` no Supabase, ou equivalente) | Zero ocorrências de `.range()` em todo o app atual — o PostgREST trunca silenciosamente acima do limite de linhas, então uma turma "some" da lista sem erro nenhum. É o modo de falha mais perigoso: silencioso |
| 4 | **Usar de fato a camada de cache/data-fetching que o projeto instala** (ex.: TanStack Query) | Estava instalada e **nunca usada** — zero cache client-side, toda navegação refaz todas as queries |
| 5 | **`count com head:true`** quando só o número importa, nunca `count:'exact'` que também transfere os dados | Uma única query de contagem (sobre uma tabela de 8 linhas!) foi a mais cara do banco: 3.075 chamadas, 64s acumulados |
| 6 | **Filtrar no servidor**, não trazer tudo e filtrar no cliente (período, status, nível, publicado/rascunho) | Podia reduzir payload de megabytes para kilobytes em telas de listagem |
| 7 | **Lotear escritas em massa** (batch/transação), nunca linha a linha, em qualquer importação/sincronização | Importação de ~4.000 alunos linha a linha projetada em ~4.020 sub-requisições — em ambiente serverless (Cloudflare Workers) isso pode estourar o limite de subrequests por request de um plano gratuito/básico |
| 8 | **`Promise.all` para chamadas independentes**, nunca `await` em série quando não há dependência de dado | ~22 cadeias de `await` sequenciais encontradas onde as chamadas não dependiam umas das outras |
| 9 | **Virtualizar listas longas** desde que a lista puder crescer sem teto natural (alunos, notificações, posts) | Listas renderizadas por inteiro no DOM |
| 10 | **Import dinâmico (`lazy`) para bibliotecas pesadas fora do caminho crítico** (gerador de PDF, mapa, gráficos) | jsPDF/mapa/recharts no bundle inicial de rotas de uso diário — o padrão correto (import dinâmico) já existia em **uma** rota do próprio app, só não foi replicado |
| 11 | **Otimizar imagens no pipeline de build** (WebP, resize, `loading="lazy"`), nunca versionar PNG cru de design | 12 MB de PNG sem otimização nenhuma medidos no bundle atual |
| 12 | **Aproveitar SSR de verdade** (`loader` de rota com dado já resolvido no primeiro HTML) se o framework escolhido suportar | Framework com SSR (TanStack Start) instalado, mas **nenhuma** rota usa `loader` — paga o custo do SSR sem nenhum benefício |
| 13 | **Revisar policies `FOR ALL` sobrepostas a `FOR SELECT`** — cada sobreposição é uma subquery cara avaliada 2× por linha | 33 policies nesse padrão encontradas |
| 14 | **Memoizar componentes que não mudam a cada render** e usar debounce em campos de busca | Zero uso de `React.memo`; busca sem debounce medida |
| 15 | **Índice de texto (trigram/`pg_trgm`) para busca `ILIKE`** e índice funcional para lookup de e-mail | `ILIKE '%termo%'` sem índice de suporte |

## Ordem de ataque recomendada (se for reaproveitar código em vez de reescrever do zero)

Da mais barata/maior alcance para a mais estrutural — útil como checklist de code review para a v2:

1. **SQL trivial, risco baixo:** `STABLE` nas funções de RLS + índices nas colunas usadas por elas +
   `head:true` nas contagens. Compõe multiplicativamente (função içável + índice barato).
2. **Frontend sem mudar UX:** lazy-load de libs pesadas, otimização de imagem no build, mover
   sidebar/topbar para fora do ciclo de remontagem por navegação, agregação no banco em vez de contar
   array no cliente, filtro movido para o servidor.
3. **Estrutural, exige decisão de produto:** paginação de verdade nas telas de maior volume (isso muda a
   UX de busca — precisa migrar para busca no servidor), adoção efetiva do cache de dados, loaders de
   rota para aproveitar SSR, lote de escritas em importação/sincronização em massa.

## Acoplamento com o eixo de segurança (não tratar os dois eixos isoladamente)

- A mesma migration que marca uma função `STABLE` deveria fixar o `search_path` — os dois problemas se
  corrigem juntos, de graça.
- Revisar policies `FOR ALL` sobrepostas **muda a superfície de autorização** — não é uma otimização
  "neutra"; precisa da mesma revisão que uma mudança de regra de negócio teria.
- Onde a policy correta é cara computacionalmente, a saída é **indexar e içar a função para `STABLE`**,
  nunca afrouxar a policy para ganhar velocidade.

## O que está funcionando bem hoje (preservar no redesenho)

- Uma função de RLS já nasceu `STABLE` desde o início (`can_see_class_group`) — prova que o padrão
  certo já era conhecido pela equipe; as demais foram omissão pontual, não falta de know-how.
- O padrão de import dinâmico existe em pelo menos um ponto do código — é só replicar, não inventar.
- Autorização das server functions (`createServerFn`) é sólida do ponto de vista de segurança; o único
  problema nelas é de eficiência (loop em vez de lote), não de acesso indevido.
