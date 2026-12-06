# 05 · Integrações externas

> Fonte: `docs/auditoria/integracao-pacto-estado.md`, `analise/02-funcionamento/api-pacto-endpoints.md`,
> `src/lib/pacto-*.functions.ts`, `supabase/functions/pacto-*`.

## 1. Integração com ERP de academia (Pacto Soluções)

É a única integração de terceiro madura da plataforma hoje, e o **padrão arquitetural dela é o modelo a
copiar** para qualquer integração futura de um white label (cada cliente natural do produto — escola,
academia, franquia — tende a já ter um ERP/CRM que a plataforma precisa complementar, não substituir).

### 1.1 Arquitetura por academia (multi-tenant de verdade)
- Cada escola escolhe seu `integration_vendor` em `schools` (hoje só "Pacto" implementado, mas o campo
  já é pensado para múltiplos ERPs).
- A **credencial de API é por escola**, guardada em `vault.secrets` do Supabase — o schema `public` só
  guarda o `secret_id` e os 4 últimos dígitos para exibição. Nenhuma linha de `authenticated` lê o
  segredo; só `service_role`, via as funções `pacto_get_credential`/`pacto_set_credential` (com
  `EXECUTE` revogado de `anon`/`authenticated`).
- Isso substituiu um modelo anterior mais frágil (uma única chave de API global, em variável de
  ambiente, compartilhada por toda a plataforma) — o histórico dessa migração está documentado e vale
  como referência de "como sair de uma integração de MVP para uma integração white-label-ready".

### 1.2 Três caminhos de entrada de dados do ERP externo
1. **Carga inicial via API** (`buscarAlunosPacto`, `src/lib/pacto-carga-inicial.functions.ts`): pagina o
   endpoint de listagem de alunos do ERP, cruza com um segundo endpoint (que devolve turma/modalidade)
   para filtrar só o público desejado, e entrega ao mesmo reconciliador usado pela importação em
   planilha.
2. **Webhook** (`supabase/functions/pacto-webhook/index.ts`, Edge Function): recebe eventos do ERP em
   tempo real. Implementado no modo "fase de escuta" — grava todo evento recebido, mesmo os que ainda
   não entende, em vez de falhar, exatamente porque o formato do payload de terceiro nunca é 100%
   confiável na primeira integração.
3. **Reconciliação diária agendada** (`supabase/functions/pacto-reconciliacao/index.ts`, `pg_cron` +
   `pg_net`, 03h20): repete a mesma busca da carga inicial automaticamente, com duas travas de segurança
   operacional que valem a pena copiar para qualquer sync automático:
   - **Trava A (dados incompletos):** se qualquer chamada da cascata de endpoints falhar, a rodada não
     aplica nada (`status='partial'`) — nunca aplica uma reconciliação parcial que possa desativar gente
     por engano.
   - **Trava B (círculo de segurança contra desativação em massa):** se a rodada for desativar mais que
     um percentual configurável (`deactivation_limit_pct`) do total de alunos ativos vindos do ERP, ela
     **não aplica nada**, pausa a integração (`paused_at`/`paused_reason`), e notifica todo admin. Só
     uma ação manual explícita ("Retomar integração") destrava.
- **Reconciliação = classificação, nunca escrita cega.** Toda entrada de dado externo passa por um
  motor único (`reconcilePactoImport`) que classifica cada linha em criar / atualizar / desativar / sem
  mudança / ignorar, com **modo simulação (dry-run)** antes de aplicar — o mesmo motor serve a importação
  manual por planilha e as duas vias automáticas do ERP. **Não duplicar essa lógica em dois lugares** —
  foi exatamente essa duplicação (a Edge Function reimplementando a lógica em Deno, sem importar o
  código do app) que causou divergência real entre "o que o clique na tela faz" e "o que a rotina
  automática faz" (achado FUNC-33/34 do histórico desta integração).
- **Casamento de identidade entre sistemas:** usar sempre o identificador mais estável que os dois
  sistemas compartilham com a mesma semântica (aqui, `codigoCliente`), não um campo que parece
  equivalente mas vem de subsistemas diferentes (aqui, `matricula` local vs. `matriculaZW` do ERP —
  pareciam a mesma coisa e não eram, causando reconciliações silenciosamente vazias).

### 1.3 Regras de negócio específicas que valem a pena generalizar
- **Filtro de idade opcional por cliente**, aplicado só a matrícula **nova** — nunca desativa quem já
  está na base por ter passado da idade (evita que apertar um filtro purgue gente já matriculada).
- **Sem data de nascimento e filtro de idade ligado → linha vai para "ignoradas"**, nunca é criada às
  cegas.
- **Turma de destino da carga inicial é configurável por escola** (`dourinho_import_class_group_id`
  etc.) — cada cliente pode escolher para onde a base importada cai antes de ser triada por um humano.

### 1.4 Lição de segurança da própria integração (SEG-15)
Ao instrumentar a integração, o próprio processo de auditoria encontrou e corrigiu: `EXECUTE` de duas
funções (`pacto_get_credential`, `apagar_alunos_inativos`/`pacto_reconciliacao_invocar`) estava
concedido a `anon`/`authenticated` **diretamente** (não via `PUBLIC`), então o `REVOKE ... FROM PUBLIC`
padrão não bastava — `pacto_get_credential` chegou a devolver a chave do ERP em claro para qualquer
chamada sem login. **Checklist para toda função nova que toque segredo:** confira o `GRANT` efetivo
(`information_schema.role_routine_grants`), não assuma que "não conceder explicitamente" é suficiente —
o Supabase concede `EXECUTE` a `anon`/`authenticated` por padrão em função nova.

## 2. Geocoding

`src/lib/geocode.server.ts` — resolve endereço a partir de CEP para posicionar a escola no mapa do
Brasil do dashboard de admin. Roda **no servidor** (correto — evita expor a chave/serviço de geocoding
no cliente e mitiga risco de SSRF sendo controlado). Rotulado no inventário original como "a revisar"
— vale reconfirmar o provedor usado e se há rate limit antes de escalar para muitos clientes/CEPs
simultâneos.

## 3. Integrações que um white label tipicamente precisa e a plataforma ainda não tem

Útil como checklist de roadmap (ver `11-roadmap-de-construcao.md`):
- **Gateway de pagamento/billing** (assinatura por tenant, cobrança de plano) — inexistente hoje.
- **E-mail transacional** (confirmação de conta, redefinição de senha, resumo de notificações) — hoje
  tudo é feito por código gerado manualmente pelo gestor, sem e-mail automático.
- **Domínio customizado por cliente** — ver `09-multi-tenancy-e-whitelabel-gaps.md`.
- **Single Sign-On (SSO)** para clientes corporativos maiores — inexistente; hoje é só e-mail/senha do
  GoTrue.
