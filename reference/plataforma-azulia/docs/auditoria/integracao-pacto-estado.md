# Integração Pacto — estado da branch `feat/integracao-pacto-telas`

Implementação do relatório `analise/02-funcionamento/relatorio-integracao-pacto.html`
(demo das dez telas, 2026-08-17). Branch aberta a partir de `main` em 2026-08-18.

**Atualizado em 2026-09-27.** As quatro migrations do banco já foram aplicadas em produção (pelo
MCP, a pedido do dono) — ver "Como aplicar", no fim deste documento. As duas Edge Functions estão
publicadas e o `pg_net` **está habilitado** (verificado por introspecção em 2026-09-27: `pg_net`
0.20.3 no schema `extensions`, `pg_cron` 1.6.4). O que falta para a reconciliação diária funcionar
de ponta a ponta é o segredo do vault e alguma academia com `reconciliation_active = true` — ver
seção 3. A exclusão automática de inativos já está rodando via `pg_cron`. Nesta
mesma aplicação foi achada e corrigida uma falha de segurança real (SEG-15 — chave da Pacto
exfiltrável sem login) — ver seção 4.

---

## O que já está na branch

| Cena | O que é | Onde |
|---|---|---|
| — | Fundação no banco (aplicada) | `supabase/migrations/20260818000000_pacto_integracao_por_academia.sql` |
| 01 | Escolha do sistema de gestão | `src/routes/_app.integracoes.tsx`, `src/lib/integracoes.ts`, `src/lib/integracoes.functions.ts` |
| 02–05, 07 | Credencial, webhook, eventos, pausa | `src/routes/_app.integracao-pacto.tsx`, `src/lib/pacto-credencial.functions.ts` |
| 06 | Carga inicial via API, filtrada por modalidade (`GET /psec/alunos` + `Gestão de Turmas`) | `src/routes/_app.integracao-pacto.tsx`, `src/lib/pacto-carga-inicial.functions.ts`, painel de prévia extraído em `src/components/reino/PactoReconcilePreview.tsx` |
| 05, 09 | Webhook e notificação agregada | `supabase/functions/pacto-webhook/index.ts` |
| 07 | Reconciliação diária: agendamento aplicado, Edge Function publicada (`version=2`) e `pg_net` habilitado. Falta o segredo do vault — ver seção 3 | `supabase/functions/pacto-reconciliacao/index.ts`, `supabase/migrations/20260824000000_pacto_reconciliacao_cron.sql` |
| — | Turma "Inativos" + expiração automática em 6 meses (aplicada, já rodando às 00:00) | `supabase/migrations/20260825000000_alunos_inativos.sql`, `src/lib/turmas-helpers.ts`, `src/routes/_app.pequenos-azulianos.turmas.tsx`, `src/routes/_app.pequenos-azulianos.$alunoId.tsx` |
| 10 | Cartão de integração no Núcleo do Reino | `src/routes/_app.nucleo-do-reino.tsx` |
| — | Filtro de idade máxima, opcional por academia — pedido do dono em 2026-08-25 (escrito nesta sessão, **migration ainda não aplicada**) | `supabase/migrations/20260825010000_pacto_filtro_idade.sql`, `src/lib/pacto-credencial.functions.ts` (`salvarFiltroIdadePacto`), `src/lib/students-bulk.functions.ts` (`reconcilePactoImport`), `supabase/functions/pacto-reconciliacao/index.ts`, `src/routes/_app.integracao-pacto.tsx` |

**Filtro de idade (2026-08-25).** Cartão novo na tela, entre "Modalidades" e "Sincronização":
liga/desliga um teto de idade (0–120 anos, calculada a partir de `birth_date`) e vale para os dois
caminhos que trazem aluno da Pacto — carga inicial e reconciliação diária. A regra central: **só
afeta matrícula NOVA**, no mesmo ponto onde o filtro de modalidade (`skipAudienceGate`) já decide
quem entra — nunca desativa quem já está no Azulia por ter passado da idade (evita que apertar o
filtro, ou a idade avançar sozinha, purgue aluno já matriculado). Sem data de nascimento e filtro
ligado → linha vai para "ignoradas" (motivo `idade_indefinida`), nunca criada às cegas. A
configuração fica em `school_pacto_sync.age_filter_active`/`age_filter_max_age`, lida no servidor
(nunca confiada ao cliente) tanto por `reconcilePactoImport` quanto pelo espelho em Deno da
reconciliação — **precisa ser mantido sincronizado manualmente**, mesmo aviso que já vale para o
resto daquele arquivo. `tsc --noEmit` e `eslint` passam limpos nos arquivos tocados.

A fila "Aguardando alocação" (cena 08, banner em `_app.pequenos-azulianos.turmas.tsx`) foi
**removida em 2026-08-25** a pedido do dono: duplicava o cartão "Aguardando distribuição" que já
existe na grade de turmas (botão "Alunos" abre o mesmo modal de alocação). Quem chegou sem turma
continua visível e alocável — só por lá agora, não em dois lugares.

Build e `tsc --noEmit` passam limpos. Os arquivos novos passam no `eslint` sem erro.

### O que mudou de fundo

- **`PACTO_INTEGRATION_ENABLED` não existe mais.** O gate era uma constante que ligava e
  desligava a integração para a plataforma inteira; virou `schools.integration_vendor`, por
  academia — que é o que a constante sempre quis dizer.
- **SEG-14 fica endereçado quando a migration for aplicada.** A chave da Pacto deixa de ser
  única para toda a plataforma (`process.env.PACTO_API_KEY_SANDBOX`) e passa a ser uma por
  academia, guardada em `vault.secrets`. O schema `public` fica só com o id do segredo e os
  quatro últimos dígitos.
- **Nenhuma tabela nova é escrita por `authenticated`.** `school_pacto_sync`,
  `pacto_webhook_tokens`, `pacto_webhook_events` e `pacto_sync_runs` só recebem escrita do
  `service_role`, por server function. `pacto_webhook_tokens` e
  `pacto_webhook_event_payloads` também não são **lidas** por `authenticated`.

---

## Decisões em aberto — precisam do dono antes de continuar

### 1. De onde vem a carga inicial (cena 06) — **decidido em 2026-08-21: API — implementado**

O relatório desenhou a carga inicial saindo da **planilha**, com a frase "como a API da Pacto
não lista alunos". O levantamento da API, escrito depois
(`analise/02-funcionamento/api-pacto-endpoints.md`, seção 3.2), mostra o contrário:
`GET /psec/alunos` tem listagem paginada com filtro de situação, e existem ainda
`/psec/alunos/all` e `/psec/alunos/lista/matriculas`.

O dono escolheu a **API** (`GET /psec/alunos`) como fonte da carga inicial — a planilha
continua existindo só como importador legado, não é mais o caminho para uma academia nova.
Implementado em `src/lib/pacto-carga-inicial.functions.ts`
(`buscarAlunosPacto` pagina a API e normaliza; `registrarCargaInicialPacto` grava a rodada em
`pacto_sync_runs` e notifica manager/coordinator). Nenhuma lógica de reconciliação foi
duplicada: as duas funções entregam `PactoImportRow[]` para o **mesmo**
`reconcilePactoImport` (`students-bulk.functions.ts`) que já roda em produção no importador de
planilha, e o painel de prévia foi extraído para `PactoReconcilePreview.tsx` e é usado nos dois
lugares.

**Filtro por modalidade (2026-08-22) — implementado.** `GET /psec/alunos` não devolve
modalidade do aluno, então `buscarAlunosPacto` cruza com uma segunda fonte, a tag "Gestão de
Turmas" achada na re-extração completa do OpenAPI da Pacto
(`referencia/pacto/paths-por-tag/gestao-de-turmas.json`): `GET /gestao-turma/modalidades` →
`/gestao-turma/turmas/{codModalidade}` → `/gestao-turma/horarios/{codTurma}` →
`/gestao-turmas/alunos` (filtro `turma`+`horario`) devolve as matrículas que pertencem às
modalidades marcadas no picker (`buscarMatriculasPorModalidade`). O picker
(`listarModalidadesPacto`) também passou a ler dessa mesma família de endpoint, para o nome
salvo bater exatamente com o que a busca de turmas reconhece depois. `reconcilePactoImport`
ganhou `skipAudienceGate` — o filtro por substring desenhado para a planilha (texto livre, sem
filtro prévio) não faz sentido quando a origem já filtrou por categoria antes de chegar ali.

Simplificações conscientes que continuam de pé, registradas em comentário no código:
- **`GET /gestao-turmas/alunos` não devolve nascimento/sexo/telefone/e-mail** — só
  `codigoCliente`, `matricula`, `dataInicio`/`dataFim`, `reposicao`. Por isso o cruzamento com
  `GET /psec/alunos` continua sendo a fonte dos dados ricos; o endpoint de turma só decide QUEM
  entra no escopo.
- ~~Casamento por `matricula` (string, `/gestao-turmas/alunos`) com `matriculaZW`/`codigoExterno`
  (`/psec/alunos`) não foi confirmado ao vivo contra os dois endpoints ao mesmo tempo~~ —
  **era o bug real, corrigido em 2026-08-26.** Era exatamente o sintoma descrito abaixo: "Trazer
  alunos da Pacto" batendo com a contagem de "alunos visíveis" (que só passa por
  `/gestao-turmas/alunos`) mas devolvendo a prévia vazia (o cruzamento com `/psec/alunos` nunca
  batia). O schema oficial da Pacto (`referencia/pacto/schemas.json`, `AlunoTurmaDTOzwBack` ×
  `AlunoResponseTOtreinoApi`) mostra que os dois endpoints trazem `codigoCliente` (integer) com o
  mesmo nome e a mesma descrição ("Código do cliente") — ao contrário de `matricula`/`matriculaZW`,
  que são de subsistemas diferentes e nunca tiveram garantia de bater. `buscarMatriculasPorModalidade`
  (`pacto-carga-inicial.functions.ts` e o espelho em `pacto-reconciliacao/index.ts`) agora casa
  primeiro por `codigoCliente`, com `matricula` como reforço — e a contagem "alunos visíveis" usa a
  mesma chave, para não voltar a divergir do que o clique realmente traz. **Ainda não confirmado ao
  vivo** (mesma ressalva de sempre — precisa de chamada autenticada real contra a academia piloto),
  mas `codigoCliente` é uma suposição bem mais forte que `matricula`↔`matriculaZW`.
- **Sempre público infantil.** A linha de adultos não foi lançada (FUNC-29) — quando for,
  `variant: "adult"` na chamada de `reconcilePactoImport` (hoje fixo em `"child"` na tela) precisa
  ser revisto junto com o toggle "Atende adultos".
- **Formato de `dataNascimento` não confirmado.** O mapeador tenta ISO e epoch-ms; só uma
  chamada real contra a academia piloto confirma qual é.

**Ainda em aberto antes de ligar de verdade — nenhuma delas é decisão de código:**
- As cinco perguntas da seção 6 de `api-pacto-endpoints.md` (escopo da credencial, chave por
  rede vs. por unidade, hosts intercambiáveis), a confirmação do formato de `dataNascimento` e o
  casamento `matricula`↔`matriculaZW` acima — só se resolvem com chamada autenticada real contra
  a academia piloto, o que é teste ativo e precisa da autorização da regra 2 do `AGENTS.md` do
  workspace.
- A migration `20260818000000_pacto_integracao_por_academia.sql` (que cria `pacto_sync_runs`,
  entre outras) ainda não foi aplicada em produção — ver seção "Como aplicar" ao final deste
  arquivo.

### 2. Corpo e eventos do webhook

A documentação da Pacto não diz quais eventos o `notificarWebhook` dispara nem qual é o corpo
enviado, e o escopo do recurso é de **CRM** — o que pode significar lead/contato, não "aluno
cadastrado". Se for só CRM, a entrada de aluno volta a depender da reconciliação.

A Edge Function foi escrita para a **fase de escuta**: grava todo evento recebido, inclusive os
que não entende, e registra "formato do evento ainda desconhecido" em vez de falhar. Ligá-la em
uma academia de teste e cadastrar um aluno é o que resolve a pergunta.

### 3. A reconciliação diária das 03h20 — **escrita em 2026-08-24, banco aplicado em 2026-08-25, falta a Edge Function**

Estava documentado aqui como "não existe ainda": a coluna `reconciliation_active` ligava e
desligava a intenção, `pacto_sync_runs` era onde a rodada seria registrada, mas nada chamava a
rotina. Agora existe `supabase/functions/pacto-reconciliacao/index.ts` — pedido do dono foi
explícito: "é nada mais nada menos que uma busca programada", então a função **é a mesma busca**
de `buscarAlunosPacto`/`buscarMatriculasPorModalidade`
(`src/lib/pacto-carga-inicial.functions.ts`): mesmos três endpoints
(`/psec/modalidades/all` → `/gestao-turma/turmas/{codModalidade}` → `/gestao-turmas/alunos`),
mesma paginação de `/psec/alunos`, mesmo casamento por `codigoCliente`/`matricula` (ver correção
2026-08-25/26 acima). A Edge Function reimplementa em
Deno em vez de importar — mesmo motivo por que `pacto-webhook` já não importa o código do Vite;
qualquer ajuste na busca da tela precisa ser espelhado manualmente lá.

As duas travas descritas no relatório e já com lugar no schema (`status = 'partial'` para a trava
A, `paused_at` + `deactivation_limit_pct` para a trava B) agora têm código:
- **Trava A** — catálogo de modalidade ou `/psec/alunos` incompleto (qualquer chamada falha):
  a rodada não aplica nada, `status='partial'`. Sem aviso — não houve risco.
- **Trava B** — desativações acima de `deactivation_limit_pct` do total de alunos
  ativos-com-`external_id`: a rodada não aplica nada, seta `paused_at`/`paused_reason`/
  `paused_run_id`, `status='paused'`, notifica todo `azulia_admin` (`type='integration_paused'`).
  Só "Retomar integração" (`/integracoes`) limpa.

**O que falta para ligar de verdade:**
1. ✅ **Feito em 2026-08-25** — `20260824000000_pacto_reconciliacao_cron.sql` aplicada via MCP
   (cria `pacto_reconciliacao_invocar()` e o job `pg_cron`, guard duplo de FUNC-28).
2. Publicar a Edge Function (`supabase functions deploy pacto-reconciliacao`). Ela usa
   `verify_jwt` padrão (true) — diferente de `pacto-webhook`, que desliga porque a Pacto chama de
   fora sem JWT do Supabase.
3. ✅ **Feito em 2026-08-27, via MCP** (pedido do dono: "faz via MCP aí pra nóis a parte que você
   pode") — `pg_net` habilitada (`create extension pg_net with schema extensions`) e o bloco
   `DO $$ ... $$` do agendamento reaplicado. Confirmado por introspecção: job
   `pacto-reconciliacao-diaria` existe em `cron.job` (`jobid=3`, `schedule='20 3 * * *'`,
   `active=true`). Advisor de segurança checado depois — nada novo, `pacto_reconciliacao_invocar()`
   não ficou executável por `anon`/`authenticated` (mesmo cuidado do SEG-15). Antes de habilitar,
   confirmado que **nenhuma escola** tinha `reconciliation_active=true` — ou seja, o job passou a
   existir mas não dispara chamada nenhuma até uma academia real ligar a reconciliação em
   `/integracoes`.
4. **Ainda falta — só o dono pode fazer isto, não é tarefa para IA.** Gravar o segredo que
   autoriza o cron a chamar a função — **não é a chave da Pacto**, é a `service_role` do projeto,
   e por regra 3 do `AGENTS.md` do workspace não pode entrar em arquivo nenhum, nem em log de
   agente algum. Rodar direto no SQL Editor do Supabase:
   ```sql
   select vault.create_secret(
     'Bearer <chave service_role do projeto>',
     'pacto_reconciliacao_auth_header',
     'Authorization usado pelo cron da reconciliacao diaria da Pacto'
   );
   ```
   Sem isso, `pacto_reconciliacao_invocar()` grava um `WARNING` e volta sem chamar nada — não
   derruba o cron, só não faz nada até o segredo existir. **Mesmo depois de gravado, nenhuma
   academia real está com `reconciliation_active=true`** — a reconciliação diária só passa a
   rodar de fato quando alguém ligar isso numa escola em `/integracoes`, o que continua exigindo o
   teste ao vivo pendente (FUNC-33/FUNC-34) antes de virar rotina de produção sem supervisão.

**Correção 2026-08-27 (FUNC-34) — o espelhamento manual tinha ficado atrasado.** A correção do
FUNC-33 (2026-08-26: `/gestao-turmas/alunos` devolve `codigo`/`reposicao` string/`fimMatri`, não
`codigoCliente`/`reposicao` boolean/`dataFim`) só tinha sido aplicada em
`pacto-carga-inicial.functions.ts` — o clique "Trazer alunos da Pacto". A Edge Function ficou com os
três campos errados (o índice `porCodigoCliente` nunca populava, o filtro de reposição e o de
matrícula encerrada nunca disparavam) e, além disso, nunca chegou a implementar o casamento por
`pacto_codigo_cliente` que a migration `20260826010000` introduziu — casava aluno existente só por
matrícula. Os dois caminhos que "trazem aluno da Pacto" **não estavam seguindo o mesmo fluxo**,
apesar do comentário no topo do arquivo dizer que sim. Corrigido campo a campo em
`pacto-reconciliacao/index.ts` — ver `achados/20260827-funcionamento-pacto-reconciliacao-nao-espelhava-clique.md`
(FUNC-34). `npx eslint` limpo no arquivo depois da correção.

**Publicado em produção em 2026-08-27, via MCP** (pedido do dono: "aplique o método novo de
reconciliação via MCP") — `pacto-reconciliacao` foi de `version=1` (código com o bug do FUNC-34) para
`version=2` (código corrigido), `verify_jwt=true` mantido. Antes de publicar, confirmado por
introspecção que as colunas que o código novo lê já existem em produção: `school_pacto_sync.age_filter_active`/
`age_filter_max_age` (migration `20260825010000`) e `pacto_student_map.pacto_codigo_cliente`
(migration `20260826010000`) — sem isso o `SELECT` da função falharia com `42703`. Advisor de
segurança checado depois do deploy: só os alertas já esperados (0028/0029 das cinco funções de
policy, senha vazada desligada), nenhuma regressão nova. **Ainda não testado ao vivo** — mas a
razão não é mais o `pg_net`: esta frase dizia "falta `pg_net`" e **contradizia o item 3 logo acima**,
escrito no mesmo dia. O `pg_net` foi habilitado em 2026-08-27; quem segura é o segredo do vault e a
ausência de academia com `reconciliation_active = true`. Até lá, só uma invocação manual
(`supabase functions invoke` ou uma chamada HTTP autenticada) exercitaria o código novo de fato.

**Verificado por introspecção em 2026-09-27 — o relógio está de pé, mas nunca fez nada.** Como as
frases acima se contradiziam sobre o `pg_net`, o estado foi conferido direto no banco:

| O que | Resultado |
|---|---|
| Extensões | `pg_cron` 1.6.4 (`pg_catalog`) e `pg_net` 0.20.3 (`extensions`) — **as duas instaladas** |
| Job | `pacto-reconciliacao-diaria`, `jobid=3`, `20 3 * * *`, `active=true` |
| Execuções | **31**, de 2026-08-28 a 2026-09-27, **todas `succeeded`**, nenhuma falha, ~25 ms cada |
| `pacto_sync_runs` | **0 linhas** — a reconciliação **nunca** executou uma rodada |
| Academias com `reconciliation_active` | **nenhuma**. Das 30 escolas, só 2 usam `vendor='pacto'`, ambas de teste, e as duas com `false` |

Duas coisas para tirar daqui.

**A primeira é que o painel mente por desenho.** Um mês de `succeeded` em fila sobre zero trabalho.
`pacto_reconciliacao_invocar()` sai por `RAISE WARNING` + `RETURN` quando o segredo do vault não
existe, e `RAISE WARNING` não reprova a execução: o `cron.job_run_details` grava `succeeded` do
mesmo jeito. A duração de ~25 ms também não distingue nada, porque `net.http_post` é assíncrono e
retorna na hora em qualquer cenário. Enquanto isso não virar `RAISE EXCEPTION` — ou uma linha de
status gravada em `pacto_sync_runs` — **verde aqui não significa que rodou**.

**A segunda é que o plano free não pausou o projeto.** O `CONF-01` levanta a pausa por inatividade
como risco; na prática são 31 dias corridos de execução diária, mais 48 rodadas de
`close-expired-periods` desde 2026-08-11. A pausa não aconteceu.

Ainda em aberto, e não verificado aqui: se `pacto_reconciliacao_auth_header` existe no vault. O
`net._http_response` estava vazio, mas ele expira em ~6 h e a consulta foi 10 h depois da última
rodada — inconclusivo. Para fechar, `select name, created_at from vault.secrets where name =
'pacto_reconciliacao_auth_header';` (metadado apenas; **nunca** `vault.decrypted_secrets`, que
devolve a `service_role` em texto puro).

**Não testado ao vivo.** Mesma ressalva de `buscarAlunosPacto`: os três endpoints da cascata
`Gestão de Turmas` seguem sem confirmação simultânea contra a academia piloto (ver
`analise/02-funcionamento/api-pacto-endpoints.md` §7.6). Rodar a reconciliação pela primeira vez
numa academia de teste, com pouca gente, antes de ligar em produção.

**Atualização 2026-08-25 — o destino de quem é desativado mudou de "Excluídos" para "Inativos".**
Ver seção 4. `montarPlano`/`aplicarPlano` (e o espelho em `students-bulk.functions.ts`) agora
procuram `holding_kind='inactive'`, não `'excluded'` — e também gravam `students.inactive_since`.
"Excluídos" continua existindo, mas só para a remoção manual de uma turma pelo ícone de lixeira.

### 4. Turma "Inativos" e expiração automática em 6 meses — **escrita e aplicada em 2026-08-25**

Pedido do dono: um aluno desativado (pela reconciliação, ou manualmente pelo toggle "Ativo" na
ficha do aluno) passa a ir para uma turma "Inativos" (uma por público, igual às demais turmas de
retenção) em vez de ficar só com `is_active=false` solto. Ele fica lá até ser realocado — em
Turmas, "Adicionar aluno à turma" agora lista alunos inativos também (badge "Inativo"), e
alocá-lo em qualquer turma normal (`reallocateStudentToClassGroup`) o reativa sozinho. Se ninguém
mexer, uma rotina diária às 00:00 (`public.apagar_alunos_inativos()`, `pg_cron`, sem depender de
`pg_net` — é SQL puro, sem chamada HTTP) **apaga de verdade** (`DELETE`, não soft-delete) quem
está inativo há mais de 6 meses. `students` tem `ON DELETE CASCADE` para `enrollments`,
`attendances`, `student_evaluations`, `student_class_history`, `student_level_history`,
`session_highlights` e `pacto_student_map` — apagar um aluno apaga todo o histórico dele. É o
comportamento pedido, não um archive; se isso for reconsiderado depois, é decisão do dono, não algo
para "corrigir" sozinho.

A fonte de verdade do prazo de 6 meses é `students.inactive_since` (carimbo gravado no exato
momento da desativação), não a turma — a turma é só a vitrine. Todo caminho que desativa um aluno
grava as duas coisas juntas: `deactivateStudent()` (`src/lib/turmas-helpers.ts`, usada pela ficha
do aluno) e as duas reconciliações (`reconcilePactoImport`, `pacto-reconciliacao/index.ts`).

**"Excluídos" não foi tocado.** Continua existindo, com o mesmo comportamento de sempre (remoção
manual de UMA turma pelo ícone de lixeira em `AlunosDaTurmaModal.removeStudent`, sem mexer em
`is_active`). Só os caminhos que já desativavam o aluno (reconciliação, ficha) passaram a apontar
para "Inativos".

**Aplicado em produção em 2026-08-25 via MCP** (`20260825000000_alunos_inativos.sql`): terceira
opção de `holding_kind` (`'inactive'`), coluna `students.inactive_since`, turmas "Inativos"/
"Inativos (Adultos)" criadas para as 8 escolas já existentes (copiadas de "Excluídos"), função
`apagar_alunos_inativos()` e job `pg_cron` **já agendado e ativo** (`alunos-inativos-expirar-diaria`,
`0 0 * * *` — `pg_cron` já estava habilitado; o `pg_net`, de que a reconciliação depende, só veio
em 2026-08-27). Como
`inactive_since` nasce nulo para todo mundo (coluna nova), a rodada de hoje à noite não apaga
nenhum aluno existente — só passa a contar a partir do primeiro aluno desativado depois da migration.

**Bug pego e corrigido na hora:** o `INSERT` das turmas "Inativos" decidia o nome pelo
`holding_audience` da turma "Excluídos" correspondente; em 3 escolas (Teste 2, Teste Licenciado,
Teste Reunião) essa coluna já vinha nula em ambos os públicos, então as duas turmas (criança e
adulto) saíram com o mesmo nome "Inativos". Corrigido com um `UPDATE` pontual usando
`academic_levels.is_adult` (fonte confiável, nunca nula) — as 3 escolas já estão com "Inativos" /
"Inativos (Adultos)" certos.

**Achado de segurança na mesma sessão — ver `achados/20260825-seg-pacto-functions-anon-executable.md`
(SEG-15).** Ao aplicar esta migration e a `20260824000000`, o advisor de segurança apontou que
`apagar_alunos_inativos()`, `pacto_reconciliacao_invocar()` e (pré-existentes) `pacto_get_credential`/
`pacto_set_credential` estavam executáveis por `anon`/`authenticated` via RPC — o `REVOKE EXECUTE
... FROM PUBLIC` de cada uma não bastava, porque o projeto concede `EXECUTE` direto a essas duas
roles (não via `PUBLIC`) em toda função nova. Mais grave: `pacto_get_credential` devolvia a chave
da Pacto em claro para qualquer chamada sem login. Corrigido na mesma sessão (`REVOKE EXECUTE ...
FROM anon, authenticated` explícito) — detalhe completo no achado.

**Não testado ao vivo** — nem a exclusão automática, nem a realocação de um aluno inativo pela
tela.

---

## Presença automática pela catraca (2026-09-27)

A especificação **"Payloads Webhook"** da Pacto chegou e fechou a fase de escuta: a URL genérica
entrega várias operações no mesmo endereço, distinguidas por `payload.operacao`. A spec listava
cinco (`CADASTRO`, `CONTRATO`, `CANCELAMENTO`, `VENDA_AVULSA`, `PAGAMENTO`) mais `ACESSO`; o tráfego
real trouxe uma sexta não documentada, **`BOLETIM_VISITA`**.

Desde 2026-09-30 a Azulia consome **uma**: `ACESSO`, a passagem do aluno na catraca, disparada em
tempo real. **O webhook não cria aluno** — ver "O que o tráfego real mostrou".

| Peça | Onde |
|---|---|
| Colunas de origem, toggle por academia e a RPC de casamento | `supabase/migrations/20260927000000_presenca_automatica_catraca.sql` |
| Roteamento por `operacao` e o handler de ACESSO | `supabase/functions/pacto-webhook/index.ts` |
| Liga/desliga na tela | `src/routes/_app.integracao-pacto.tsx`, `src/lib/pacto-credencial.functions.ts` (`setPresencaAutomatica`) |
| Faixa de aviso, selo da catraca e estado indeciso na chamada | `src/routes/_app.mare-do-dia.tsx` |

### O corpo real desmentiu dois palpites da fase de escuta

(O terceiro apareceu três dias depois, com tráfego real — "O que o tráfego real mostrou".)

Os dois estavam em `pacto-webhook/index.ts` desde que ele foi escrito, e os dois são **defeito
silencioso** — nenhum dos dois derrubava nada, por isso nunca apareceram:

1. **O código da unidade vem em `empresa.codigo`**, não em `empresaId`. A defesa contra vazamento
   entre academias (`empresaId` do corpo ≠ credencial do token → ignora) procurava um campo que o
   corpo real não tem: `extrairAluno` devolvia sempre `empresaId: null` e a comparação **nunca
   disparava**. Na prática o token da URL continuava sendo a única fronteira — que é a fronteira
   forte, então não houve vazamento; mas a segunda barreira estava desligada sem ninguém saber.
2. **As datas vêm em `dd/MM/yyyy`.** `new Date("10/05/1990")` lê isso como **5 de outubro** (formato
   americano). Todo aluno criado pelo webhook de cadastro teria nascimento trocado sempre que dia e
   mês fossem ambos ≤ 12. O parse agora é manual (`parsePactoDateTime`).

### O que o tráfego real mostrou (2026-09-30)

A escuta passou a valer: entre 2026-09-15 e 2026-09-30 a Pacto entregou **2.741 eventos** na *Escola
de Testes - Joao Paulo* (`17f302b5-7b68-4daf-beea-42305e498a42`, `empresa.codigo` 1), todos de
`Apache-HttpClient/4.5.12 (Java/1.8.0_351)` — o backend da Pacto, não teste nosso. O webhook está
registrado no painel e recebendo passagem de verdade. Duas descobertas, as duas graves.

**1. `situacao: "Liberado"` não existe.** A catraca manda:

| `acesso.situacao` real | passagens (28–30/09) |
|---|---|
| `Acesso autorizado` | 695 |
| `Aluno não possui autorização de acesso.` | 32 |
| `O plano do aluno não permite acesso a essa unidade.` | 4 |
| `Por favor, compareça à Recepção` | 3 |

O código comparava `situacao.toLowerCase() !== "liberado"`, então **toda passagem autorizada virava
`acesso nao liberado`**: o filtro não separava liberado de bloqueado, recusava tudo. As 32 bloqueadas
eram recusadas por acidente. Isso ficou escondido porque `auto_attendance_active` estava `false` e as
734 passagens pararam no gate anterior, com `presença automática desligada`. Corrigido por
`SITUACOES_LIBERADAS`, que é **allowlist** justamente para que situação nova apareça no log em vez de
virar presença — ou recusa — em silêncio.

**2. O webhook havia criado 451 alunos.** É a população inteira da escola de testes. Por origem:

| origem | alunos | `cliente.situacao` na época |
|---|---|---|
| `ACESSO` | 401 | 362 AT, 37 IN, 2 VI |
| `CONTRATO` | 29 | AT |
| `BOLETIM_VISITA` | 10 | 9 IN, 1 VI |
| `CADASTRO` | 9 | **9 VI** |
| `VENDA_AVULSA` / `PAGAMENTO` | 2 | AT |

Os 401 do `ACESSO` são de 15 a 25/09, antes de existir o roteamento por `operacao`: **cada passagem
na catraca de quem a Azulia não conhecia virava aluno novo**. O resto é a mesma causa estrutural — a
lista de operações ignoradas era *blocklist*, e tudo que não estivesse nela caía no fluxo de
cadastro. `BOLETIM_VISITA`, que a spec não documenta, caiu ali e criou gente até 30/09 21:57.

E `CADASTRO` não salvava a situação: **os 9 que chegaram eram todos `"VI"`** (visitante), com
`dataMatricula` vazia — a Pacto dispara cadastro quando a pessoa entra na ficha dela, não quando ela
vira aluno. Dos 451, **58 nunca foram aluno ativo**; 20 desses já estavam alocados em turma real pela
equipe pedagógica.

**Decisão do dono (2026-09-30): o webhook não cria aluno, em nenhuma hipótese.** Nem passagem na
catraca, nem aviso de cadastro. Quem cria é a **rotina diária** (`pacto-reconciliacao`, cron
`pacto-reconciliacao-diaria` às 03:20), que olha a Pacto inteira, identifica quem já é aluno da
natação, escreve `pacto_student_map` e notifica a fila de alocação. O fluxo de cadastro foi
**removido** do webhook — não apertado: não é allowlist melhor que resolve, é não ter o caminho.
Saíram com ele `notificarFilaDeAlocacao` (a rotina diária emite a mesma notificação,
`students_pending_allocation`), `get_holding_class_group_id` e `create_student_with_enrollment`.

Edge Function republicada em **versão 3**, `verify_jwt=false` preservado. Verificado contra payload
real reprocessado:

| envio | resposta | efeito |
|---|---|---|
| `ACESSO` + `Acesso autorizado`, aluno com aula na janela | `presenca registrada` | presença em Adulto 1 - Manha (06:30) |
| `ACESSO` + `Aluno não possui autorização de acesso.` | `acesso nao liberado` | nada |
| `BOLETIM_VISITA`, matrícula nova | `evento nao usado` | **nenhum aluno criado** |
| `CADASTRO`, matrícula nova | `evento nao usado` | **nenhum aluno criado** |

Contagem de `students` da escola antes e depois dos quatro envios: 451 → 451.

**O que ainda não está resolvido:**

- **Os 451 já criados.** Nada foi apagado nem desativado. Os 58 que nunca foram ativos são
  candidatos óbvios, mas 20 estão em turma real — apagar joga fora trabalho da equipe pedagógica.
- **Volume de presença.** Reprocessando as 695 passagens autorizadas contra o estado atual de turmas
  e horários, só **3** (2 alunos) virariam presença: 431 dão `sem_turma`, 125 `turma_sem_aula`, 116
  `fora_da_janela`, 20 não casam por `external_id`. As três primeiras são recusa correta — a cascata
  da RPC garante que `fora_da_janela` só aparece para quem tinha aula no dia. O gargalo é turma e
  grade, não o código.
- **`codigoCliente` vs `codigoPessoa`.** O corpo real traz os dois (`19504` e `52795` para a mesma
  pessoa) e `acharAluno` lê `codigoCliente`. `pacto_student_map` está vazio nessa escola (ela
  sincronizou antes do mapa existir), então o passo 1 do casamento nunca foi exercitado e não há dado
  para confirmar qual dos dois a rotina diária grava.
- **`sentido: "S"` nunca chegou** — 734 eventos, todos `"E"`. O filtro de saída existe e não tem um
  caso real que o exercite. Irrelevante para a presença: só a entrada interessa.

### As regras da presença, decididas pelo dono em 2026-09-27

- **Janela:** a passagem vale de **30 minutos antes do início até o fim da aula**. O trecho antes do
  início pega quem chega adiantado; o resto pega quem chega atrasado.
- **Desempate:** entre aulas cuja janela contém a passagem, ganha a de **início mais próximo** —
  quem chega 40 minutos depois do início de uma aula de 45 está chegando para a seguinte. Em
  2026-09-27 **nenhum aluno está matriculado em duas turmas**, então o desempate ainda não é
  exercido em produção. (Existem duas turmas chamadas "Infantil 1" com aulas coladas na terça,
  08:30–09:15 e 09:15–10:00, mas são grupos distintos com alunos distintos — não é o caso de
  sobreposição.) Ele passa a valer quando alguém for matriculado em duas turmas com janelas que
  se cruzam.
- **Humano sempre vence:** o webhook insere com `ON CONFLICT DO NOTHING`. Linha que já existe — de
  professor ou de passagem anterior — nunca é reescrita. A passagem recusada fica no log de eventos.
- **Só os presentes:** ninguém é marcado ausente por automação. A sessão fica parcial até alguém
  fechar a chamada. O relatório de frequência agrega por aluno sobre as linhas que existem, então
  sessão parcial **não** derruba o percentual de quem não passou — ele só não conta ainda.
- Só `sentido: "E"` (entrada) conta, e só as situações de `SITUACOES_LIBERADAS` — hoje
  **`"Acesso autorizado"`** (o que a catraca manda de verdade) e `"Liberado"` (o que a spec dizia,
  mantido por compatibilidade). Saída e acesso bloqueado viram `ignored` com o motivo. Ver
  "O que o tráfego real mostrou" abaixo: a regra `situacao === "Liberado"` da spec recusava
  **todas** as passagens autorizadas.

**Fuso horário — não converta nada neste caminho.** A Pacto manda hora local da academia sem
timezone (`"16/09/2026 07:45:12"`), `class_schedules.start_time` é `time without time zone`, e a
comparação é hora de parede contra hora de parede. A hora da passagem viaja como **texto** até
`attendances.source_detail->>'hora'`, justamente para não passar por `timestamptz` — o servidor do
Supabase está em UTC e a conversão deslocaria a aula em 3 horas.

### Efeito na tela de chamada

`class_sessions` passou a poder nascer da catraca. Por isso **"existe sessão" deixou de significar
"chamada feita"**: o drawer da Maré do Dia lia só a existência da sessão e diria "Chamada já
registrada"/"Refazer chamada" antes de qualquer pessoa ter aberto a chamada. O que marca chamada
feita agora é existir marcação com `source = 'manual'`; enquanto só houver linha da catraca, o
botão diz "Conferir e completar".

E o padrão "todos marcados como presentes" foi suspenso **quando a catraca já trouxe parte da
turma**: em cima de dados parciais ele viraria carimbo. Nesse caso os alunos sem passagem começam
indecisos e o salvar só libera quando todos tiverem decisão. Sem dados da catraca, a chamada
continua exatamente como era.

### Um efeito de borda na avaliação, deliberadamente não "corrigido"

`_app.avaliacao.$alunoId.tsx:150-165` sugere a frequência do aluno como **presenças ÷ número de
`class_sessions` da turma** — não exige uma linha de `attendances` por aluno por sessão. Até agora
uma sessão só existia depois que alguém fez a chamada; com a catraca, ela passa a existir na
primeira passagem.

Consequência: assim que o primeiro aluno passa na catraca, aquela aula já conta como realizada no
denominador de **todos** os colegas, e quem ainda não foi marcado aparece com frequência menor até
o professor fechar a chamada. A janela de imprecisão é de horas (a chamada fecha no mesmo dia) e a
avaliação é preenchida no fim do período, então o impacto prático é pequeno — mas é real e é o tipo
de coisa que depois se diagnostica errado.

**Não foi alterado de propósito:** mudar o denominador (por exemplo, ignorar sessões sem nenhuma
marcação manual) muda a semântica da frequência da avaliação, que é decisão de produto e está fora
do que foi pedido. Fica registrado para o dono decidir.

### Estado: aplicado e verificado em 2026-09-27

**Migration aplicada** (`presenca_automatica_catraca`, via MCP, a pedido do dono) e **Edge Function
`pacto-webhook` republicada** (versão 2, `ACTIVE`, `verify_jwt=false` preservado — a Pacto não manda
JWT; quem autentica é o token na URL).

Era bloqueante e por isso foi aplicada antes de qualquer deploy do front: `montarConfig`
(`pacto-credencial.functions.ts`) passou a incluir `auto_attendance_active` no `SELECT` que roda a
cada carga de `/integracao-pacto`, e sem a coluna o Postgres devolve `42703` e a tela inteira para
de carregar — o mesmo que já aconteceu com `age_filter_active`. A Maré do Dia, ao contrário,
degrada de propósito: sem `attendances.source` a chamada volta ao comportamento antigo.

**Verificação feita depois de aplicar** — as chamadas de teste rodaram dentro de
`BEGIN … ROLLBACK`, e as contagens confirmaram que nada foi gravado em produção (8 `class_sessions`
e 17 `attendances` antes e depois; as 17 linhas antigas receberam `source='manual'` pelo DEFAULT):

| Cenário (turma Capitão Mergulho, seg 10:00–10:45) | Resultado |
|---|---|
| seg 09:45 — 15 min antes do início | `registrada`, turma certa, início 10:00 |
| seg 10:44 — quase no fim | `registrada` |
| seg 09:29 — 31 min antes | `fora_da_janela` |
| seg 10:46 — 1 min depois do fim | `fora_da_janela` |
| ter 10:00 — turma só tem seg/qua | `turma_sem_aula` |
| aluno em turma de espera | `sem_turma` |
| **professor marcou `absent`, depois a catraca dispara** | **`ja_marcado`; status segue `absent`, `source` segue `manual`, 1 linha só** |

As 7 consultas de auditoria do `criterios-seguranca.md` deram **idênticas ao baseline** antes e
depois, e o advisor não ganhou alerta novo — `register_turnstile_attendance` não aparece nos lints
0028/0029 porque é `SECURITY INVOKER` com `EXECUTE` revogado de `anon`/`authenticated`
(confirmado por `has_function_privilege`).

Duas divergências do baseline documentado em `criterios-seguranca.md` são **anteriores a esta
mudança**: `pacto_webhook_tokens` e `pacto_webhook_event_payloads` com RLS e sem policy (deliberado
— nega tudo ao navegador, só `service_role` toca; entraram em 2026-08-18, depois do baseline de
2026-08-11), e `create_default_class_groups` como `SECURITY DEFINER` sem `search_path` fixo (R7 —
divergência real, em aberto).

### Grants: o que eu achei que era, e o que é

Escrevi este bloco antes de aplicar a migration dizendo que `attendances` e `school_pacto_sync`
tinham grant por coluna e que a coluna nova nasceria sem privilégio. **Estava errado**, e a
verificação pós-aplicação mostrou por quê: `information_schema.column_privileges` lista uma linha
por coluna mesmo quando o privilégio veio da **tabela**. Olhando só para ela, qualquer tabela
parece ter grant por coluna.

Quem decide é `table_privileges`. Conferido em 2026-09-27, as tabelas com grant realmente por
coluna são **três** — `school_members`, `school_settings`, `certification_quiz_options`. As
envolvidas aqui (`attendances`, `class_sessions`, `school_pacto_sync`, `students`) têm grant de
tabela, então as colunas novas já nasceram acessíveis. Os dois `GRANT SELECT (coluna)` da migration
são **redundantes**; ficaram como rede para uma conversão futura.

**A consequência prática importa:** `authenticated` tem INSERT/UPDATE em `attendances.source`,
herdado do grant de tabela. Um membro da academia pode, pela API, gravar presença com
`source='pacto_turnstile'` como se tivesse vindo da catraca. Isso **não é escalada de privilégio** —
a policy `attendances_manage` já o autoriza a criar e alterar qualquer presença da escola dele; o
que ele ganha é mentir sobre a origem de algo que já podia criar. O código da tela nunca envia
`source`. Se um dia o selo precisar ser à prova de adulteração, o caminho é um **trigger** que
recuse `pacto_turnstile` fora de `service_role` — não mexer no grant de tabela, que quebraria a
chamada inteira.

O que preserva o selo "chegou às 08:12" é outra coisa, e essa funciona: o `upsert` da chamada
manual não menciona `source`/`source_detail`, e o PostgREST só atualiza as colunas presentes no
corpo. A linha da catraca sobrevive à confirmação do professor.

`register_turnstile_attendance()` tem `EXECUTE` **revogado** de `anon`/`authenticated` e concedido
só a `service_role`: ela escreve presença sem passar pelo RLS de quem chama. Isso não contraria a
armadilha 2.1 — aquela vale para as cinco funções usadas **dentro de policy**, e esta não é usada
em policy nenhuma.

### O que esperar quando ligar: quase nada, no começo

Na produção de 2026-09-27, das **834 matrículas ativas, 812 estão em turma de espera** e só **6
turmas têm horário** em `class_schedules` — sobram 22 matrículas elegíveis. Enquanto as turmas não
forem montadas, a presença automática vai produzir muito mais `ignored` que `processed`, e isso é
o comportamento correto, não defeito. Por isso cada recusa tem motivo próprio no log de eventos
(`sem_turma`, `turma_sem_aula`, `fora_da_janela`, aluno não casado, sentido/situação) — é o que o
suporte lê quando a academia perguntar "por que fulano não ganhou presença?".

`tsc --noEmit` passa limpo. O `eslint` nos arquivos tocados não ganhou categoria de erro nova (o
que aparece é `prettier` sobre o estilo denso de `style` inline que já domina esses arquivos, e
dois `no-explicit-any` pré-existentes em `mare-do-dia`).

---

## Pontas soltas conhecidas

- **`src/lib/pacto-sync.functions.ts` continua órfão — apagar manualmente.** Ninguém mais o
  importa desde que o `PactoSyncCard` saiu do Núcleo do Reino, e ele ainda usa a chave global
  `process.env.PACTO_API_KEY_SANDBOX` (o próprio SEG-14). A reconciliação nova
  (`supabase/functions/pacto-reconciliacao/index.ts`) já o substitui — ele deveria ter sido
  apagado nesta mesma rodada, mas a exclusão de arquivo ficou fora do que a sessão que escreveu
  a reconciliação conseguiu fazer sozinha. Apagar com `git rm src/lib/pacto-sync.functions.ts`.
- **`school_settings.pacto_api_key` continua existindo e continua protegida por grant de
  coluna.** A credencial nova não a usa. Só remover depois de conferir que ela está vazia em
  todas as escolas.
- **`.env` está rastreado pelo git e tem uma linha `API_KEY=` não commitada.** Não faz parte
  desta branch e nenhum commit daqui a inclui, mas é um problema real: `.gitignore` não cobre
  `.env`, então um `git add -A` distraído publicaria a chave.

---

## Como aplicar — estado em 2026-08-25

As quatro migrations desta branch (`20260818000000`, `20260822000000`, `20260824000000`,
`20260825000000`) **já estão aplicadas em produção**, todas via MCP. As duas primeiras já vinham
aplicadas de uma sessão anterior (confirmado por introspecção — colunas/tabelas/funções da
`20260818000000` já existiam quando esta sessão foi checar, mesmo sem aparecer com esse nome em
`supabase_migrations.schema_migrations`, reforçando o aviso do AGENTS.md §1 de que os nomes de
arquivo não batem com as versões registradas). As duas últimas foram aplicadas nesta sessão
(2026-08-25), a pedido do dono, junto com a correção de segurança SEG-15 (ver seção 4) e um bug de
nomenclatura em 3 escolas (também seção 4).

**As duas Edge Functions já estão publicadas (2026-08-25, via MCP)** — `pacto-webhook`
(`verify_jwt=false`) e `pacto-reconciliacao` (`verify_jwt=true`), as duas `ACTIVE`.

**Uma quinta migration entrou depois dessa rodada e ainda não foi aplicada — BLOQUEANTE, não
opcional:** `20260825010000_pacto_filtro_idade.sql` (filtro de idade máxima, ver seção "O que já
está na branch" acima). As colunas novas (`age_filter_active`, `age_filter_max_age`) são lidas por
`SELECT` em três lugares que já estão em produção — `montarConfig`
(`pacto-credencial.functions.ts`, toda carga da tela `/integracao-pacto`), `reconcilePactoImport`
(`students-bulk.functions.ts`, usado também pelo importador de planilha em Pequenos Azulianos) e a
Edge Function de reconciliação. Sem a coluna, o Postgres devolve `42703 column does not exist` e o
`SELECT` inteiro falha — **não é só o filtro de idade que quebra: a tela de integração para de
carregar, "Trazer alunos da Pacto" para de funcionar, e o importador de planilha também**, até a
migration ser aplicada. Aplicar antes de fazer deploy deste código, não depois.

**Falta só:**
1. Aplicar `20260825010000_pacto_filtro_idade.sql` (SQL Editor ou MCP, a pedido do dono).
2. Escolher "Pacto" para uma academia de teste em `/integracoes` e testar o fluxo de credencial/
   webhook de ponta a ponta.
3. Para a reconciliação diária rodar de fato (seção 3): gravar `pacto_reconciliacao_auth_header`
   no vault (comando na seção 3) e ligar `reconciliation_active` em alguma academia por
   `/integracoes`. O `pg_net` **já está habilitado** e o job **já está agendado e ativo**
   (`pacto-reconciliacao-diaria`, `jobid=3`, `20 3 * * *`) — ver a verificação de 2026-09-27 na
   seção 3.

A exclusão automática de alunos inativos (seção 4) **não depende de nada disso** — já está rodando
via `pg_cron` desde a aplicação da migration, sem precisar de Edge Function nenhuma.
