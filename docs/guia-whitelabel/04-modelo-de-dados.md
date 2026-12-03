# 04 · Modelo de dados

> Fonte: `backups/azulia_schema_20260730_171855.sql` (dump de schema, 45 tabelas `public`) +
> `codigo-fonte/plataformaazulia/supabase/migrations/*.sql` (deltas aplicados depois do dump) +
> `codigo-fonte/plataformaazulia/AGENTS.md` §3 (regras de negócio impostas pelo banco).
>
> Isto é o **estado atual do schema de produção** da Azulia — a base de partida para desenhar o schema
> do white label (herdar, generalizar ou redesenhar tabela por tabela).

## 1. Visão geral

- **45 tabelas** no schema `public` (87 no total contando `auth`, `storage`, `realtime` do próprio
  Supabase), **116 policies RLS**, **70 tabelas com RLS habilitado**.
- Multi-tenant por **`school_id`** — quase toda tabela de domínio carrega essa coluna (direta ou
  indiretamente via join), e o isolamento é feito por RLS usando as funções auxiliares
  `get_my_school_ids()` / `get_my_membership_school_ids()` / `can_see_student()` / `can_see_class_group()`.
- Hierarquia de tenant: `organizations` (rede) → `schools` (unidade/cliente) → `school_members`
  (usuário × escola × papel).

## 2. Tabelas por domínio

### 2.1 Identidade, rede e acesso
| Tabela | Papel | Colunas-chave / regras |
|---|---|---|
| `organizations` | Rede que agrupa escolas | `type` ∈ {`single`,`network`}, `slug`, `logo_url` |
| `schools` | Unidade/escola-cliente (= "tenant operacional") | `organization_id`, `school_type` ∈ {`standard`,`licenciado`}, `is_active` (pausar), `pool_lanes`, `pool_length_m`, `cep`/`latitude`/`longitude` (geocoding), `integration_vendor` (ERP externo ligado) |
| `azulia_admins` | Lista de usuários com papel global de admin | `id` = `auth.users.id` |
| `profiles` | Dados pessoais do usuário (1:1 com `auth.users`) | `cpf`, `phone`, `birth_date`, `must_change_password`; **PII sensível sem separação de coluna** — ver `06-seguranca-licoes-aprendidas.md` R-PII |
| `school_members` | Vínculo usuário × escola × papel | `role` ∈ {`manager`,`coordinator`,`teacher`,`licenciado`} (admin não aparece aqui), `is_active`, `sees_all_classes`, `attends_adults`, `reset_token`/`reset_token_expires_at` (protegidos por `REVOKE` de coluna — nunca legíveis por `anon`/`authenticated`) |
| `pending_invites` | Convite pendente de conclusão de cadastro | `role` ∈ {`manager`,`coordinator`,`teacher`,`licenciado`}, `status` ∈ {`pending`,`completed`} (⚠️ **não existe** `accepted` — ver nota abaixo), `invite_token`, `expires_at` (14 dias) |

> **Nota de correção ao reconstruir:** no fluxo atual, o código tenta setar `status='accepted'`, que
> **viola** o `CHECK` (só aceita `pending`/`completed`) — o convite nunca é consumido de fato. Ao
> desenhar a v2, garanta que o enum do código e o `CHECK` do banco sejam a mesma fonte (gerar o tipo
> TypeScript a partir do schema, não escrever os dois à mão).

### 2.2 Estrutura pedagógica (currículo)
| Tabela | Papel |
|---|---|
| `academic_levels` | Nível/etapa (ex.: Golfinho, Tubarão…) — `block` ∈ {`bebes`,`infantil_1`,`infantil_2`,`adultos`}, `age_min`/`age_max`, `order_index`, `is_adult`, `is_system` (nível padrão da plataforma vs. customizado) |
| `level_mascots` | Mascote/imagem por faixa de pontuação dentro do nível (`mascot_order` 1–3, `min_score`/`max_score`) — é o motor de gamificação visual |
| `competencies` | Competência avaliável de um nível (nome, categoria, ordem) |

### 2.3 Turmas, matrícula e frequência
| Tabela | Papel / regras de negócio |
|---|---|
| `class_groups` | Turma: `school_id`, `academic_level_id`, `teacher_id`, `capacity`, `pool_lane` (**integer** — não aceita texto livre), `is_holding_class` + `holding_kind` ∈ {`pending_distribution`,`excluded`,`inactive`} + `holding_audience` ∈ {`child`,`adult`} para as turmas especiais |
| `class_group_coordinators` | Coordenadores designados a uma turma (N:N) |
| `class_schedules` | Horário semanal da turma — `weekday` **0 a 6** no schema atual (⚠️ há um mapeamento paralelo 1–7 com domingo=7 em outra parte do código — **unificar a convenção na v2**, é uma causa real de bug), `duration_min` calculada (`GENERATED ALWAYS`) |
| `class_sessions` | Uma aula/chamada específica (`session_date`, `start_time`, `status` ∈ {`scheduled`,`in_progress`,`done`,`cancelled`}) |
| `attendances` | Presença de um aluno numa sessão (`status` ∈ {`present`,`absent`,`justified`}) |
| `session_highlights` | Destaque pontual de um aluno numa aula (`highlight_type` ∈ {`positive`,`needs_attention`}) |
| `enrollments` | Matrícula aluno × turma (`status` ∈ {`active`,`inactive`,`transferred`}, `renewal_date`, `renewal_alert_sent`); **`UNIQUE(class_group_id, student_id)`** — decisão de design a revisitar (impede reativar um aluno na mesma turma em que já esteve) |
| `student_class_history` | Histórico de passagem do aluno por turmas (`started_at`/`ended_at`) |

### 2.4 Alunos
| Tabela | Colunas-chave |
|---|---|
| `students` | `school_id`, dados pessoais, `guardian_name`/`guardian_phone`/`guardian_email` (obrigatórios), `current_level_id`, `is_active`, `inactive_since` (marca quando foi desativado — base do prazo de expiração automática), `external_id` (chave de casamento com sistemas externos), `gender` ∈ {`M`,`F`,`other`}. **`ON DELETE CASCADE`** a partir daqui para `enrollments`, `attendances`, `student_evaluations`, `student_class_history`, `student_level_history`, `session_highlights`, `pacto_student_map` — apagar um aluno apaga todo o histórico ligado. |
| `level_progressions` | Solicitação de mudança de nível (`status` ∈ {`pending`,`approved`,`rejected`}, `requested_by`, `approved_by`) |
| `student_level_history` | Histórico definitivo de mudanças de nível já efetivadas |

### 2.5 Avaliação pedagógica
| Tabela | Colunas-chave / constraints |
|---|---|
| `evaluation_periods` | `school_id`, `start_date`/`end_date` (`CHECK end_date > start_date`), `is_active` — um período ativo por escola por vez (por convenção de aplicação, não por `UNIQUE` no schema atual — risco de dois períodos ativos simultâneos, ver `06-seguranca-licoes-aprendidas.md`) |
| `student_evaluations` | Ficha de avaliação: `frequency_score` ∈ {10,15,20} (⚠️ **0 não está na lista** — turma sem chamadas registradas trava o salvamento, corrigir no schema da v2 incluindo 0), `attitude_1_score`/`attitude_2_score` ∈ {0,1,5,10,20}, `status` ∈ {`draft`,`submitted`,`pending_approval`,`approved`,`rejected`,`completed`}, `mascot_level` ∈ {1,2,3} (fase de evolução), `reviewer_id`/`reviewer_notes`/`reviewed_at`, `pending_level_promotion`, `pdf_url` |
| `student_evaluation_competencies` | Nota por competência avaliada: `status` ∈ {`ED`,`DB`,`DMB`}, `score` ∈ {1,2,4} |

### 2.6 Conteúdo — Câmara dos Desafios
| Tabela | Papel |
|---|---|
| `challenge_plans` | Pasta de conteúdo (`month` 1–12, `year`, `age_group`, `is_published`) |
| `challenge_materials` | Item dentro da pasta (`type` ∈ {`video`,`pdf`}, `allow_download`) |

### 2.7 Conteúdo — Biblioteca Encantada (4 abas)
Seis tabelas compartilham o padrão `audience` ∈ {`children`,`adults`} para a segmentação de público:

| Tabela | Aba |
|---|---|
| `methodology_materials` | Biblioteca & Videoteca (`category` ∈ {`lesson_plan`,`pedagogical_agenda`}) |
| `library_tools` | Ferramentas (`category` ∈ {`calendar`,`checklist`,`lesson_plan_template`,`download`}) |
| `library_updates` | Item de atualização (`type` ∈ {`estrategia`,`minicurso`}) |
| `library_update_plans` / `library_update_materials` | Pasta e materiais de atualização |
| `certification_modules` / `certification_lessons` | Trilha de certificação e suas aulas |
| `certification_quizzes` / `certification_quiz_questions` / `certification_quiz_options` | Quiz por módulo — `is_correct` **não deveria ser legível pelo cliente** (ver lição de segurança) |
| `certification_progress` | Progresso do usuário por módulo (`quiz_score`, `is_completed`, `certificate_issued_at`, `certificate_url`) |
| `certificates` | Registro de certificado emitido (tabela adicionada em migration posterior ao dump — `func_hardening`) |

### 2.8 Social / comunicação
| Tabela | Papel |
|---|---|
| `school_posts` | Post do Mural (`content`, `image_url`) |
| `post_comments` / `post_reactions` | Comentário e curtida (curtida com `UNIQUE(post_id, user_id)`) |
| `notifications` | Notificação in-app — `type` é um `CHECK` fechado com **27 valores** (ver `03-modulos-e-funcionalidades.md` §3.10 para a lista funcional); `data` (jsonb) carrega contexto extra |
| `events` | Log de eventos de domínio (`type`, `actor_id`, `entity_type`/`entity_id`, `payload` jsonb) — auditoria/analytics interno |

### 2.9 Configuração da escola
| Tabela | Papel |
|---|---|
| `school_settings` | 1:1 com `schools` — `teacher_can_approve_progression`, `notification_preferences` (jsonb, hoje **gravado mas não lido** em nenhum ponto do código — corrigir na v2 ou remover o toggle), colunas legadas da integração Pacto (`pacto_api_key`, ver nota de segurança abaixo) |

### 2.10 Integração com ERP externo (Pacto Soluções) — modelo evoluído por migration
| Tabela | Papel |
|---|---|
| `school_pacto_sync` | Configuração de integração **por escola**: `empresa_id`, `secret_id` (aponta para `vault.secrets` — a chave de API nunca fica em coluna legível), `dourinho_import_class_group_id`/`adult_import_class_group_id` (turma de destino da carga inicial), `modalidades_selecionadas`, `age_filter_active`/`age_filter_max_age`, `reconciliation_active`, `deactivation_limit_pct`, `paused_at`/`paused_reason`/`paused_run_id` |
| `pacto_student_map` | De-para aluno Azulia ↔ aluno Pacto (`pacto_matricula_zw`, e depois `pacto_codigo_cliente` — chave de casamento mais confiável, adicionada em migration posterior) |
| `pacto_sync_log` / `pacto_sync_runs` | Histórico de rodadas de sincronização (contagens de importados/atualizados/desativados/erros, status `running`/`success`/`error`/`partial`/`paused`) |
| `pacto_webhook_tokens` | Token de autenticação do webhook recebido da Pacto (só `service_role` lê) |
| `pacto_webhook_events` / `pacto_webhook_event_payloads` | Evento recebido e o payload bruto (para descobrir o formato real do webhook — nunca lido por `authenticated`) |

**Padrão a copiar para o white label:** a evolução desta integração (de "uma chave global no `.env`
para toda a plataforma" para "uma credencial no Supabase Vault por escola/cliente") é **exatamente** o
padrão de isolamento de segredo que um SaaS multi-cliente precisa — ver `05-integracoes-externas.md` e
`09-multi-tenancy-e-whitelabel-gaps.md`.

## 3. Funções RPC transacionais (não reimplementar client-side)

| Função | Propósito |
|---|---|
| `create_student_with_enrollment(...)` | Cria aluno + matrícula numa transação — evita "aluno órfão" quando a segunda escrita falhar |
| `rotate_evaluation_period(...)` | Encerra o período ativo e cria o novo, atomicamente |
| `close_expired_evaluation_periods(...)` | Encerra automaticamente períodos vencidos (hoje disparada pelo client ao abrir uma tela; **na v2, agendar via `pg_cron`**) |
| `get_my_school_ids()` / `get_my_membership_school_ids()` | Função-base de quase todo RLS de escopo por escola — **precisa ser `STABLE`** (ver lição de desempenho DES-01) e considerar `schools.is_active` (ver lição de segurança FUNC-06) |
| `can_see_student(_user_id, _student_id, _school_id)` | Define "meu aluno" para o papel `teacher` (só alunos de turmas onde ele é `teacher_id`) |
| `can_see_class_group(...)` | Escopo de turma para coordenador (`sees_all_classes` / `class_group_coordinators`) |
| `is_azulia_admin()` / `get_my_role()` | Helpers de papel usados dentro de policy |
| `pacto_get_credential(school_id)` / `pacto_set_credential(...)` | Leitura/escrita da credencial de integração via Vault — **nunca** conceder `EXECUTE` a `anon`/`authenticated` (foi um achado de segurança real, SEG-15) |
| `apagar_alunos_inativos()` | Job diário que apaga alunos inativos há mais de 6 meses |
| `pacto_reconciliacao_invocar()` | Chamada da Edge Function de reconciliação via `pg_cron` + `pg_net` |

## 4. Storage (buckets)

| Bucket | Conteúdo | Visibilidade recomendada/atual |
|---|---|---|
| `certificados` | PDF de certificado de certificação | Privado, RLS por pasta = `auth.uid()` |
| `avaliacoes` | PDF de avaliação do aluno | Privado, policies escopadas pela escola do aluno, leitura por URL assinada |
| `biblioteca`, `desafios`, `school-posts` | Capas, materiais, imagens de post | **Público hoje** (decisão de negócio mantida — trocar quebraria URLs já persistidas no banco); teto de tamanho (10–20MB) e MIME já aplicado. **Na v2, desenhar desde o início com `createSignedUrl` e gravar o caminho (não a URL pública) no banco**, para permitir tornar privado sem quebrar nada depois. |

## 5. Regras de negócio impostas pelo banco (checklist ao migrar/redesenhar)

Da seção 3 do `AGENTS.md` do código-fonte — sete categorias de bug já nasceram de código que não
conferiu essas constraints antes de gravar:

| Regra | Tabela |
|---|---|
| `frequency_score` deveria aceitar 0 (turma sem chamadas) — hoje só aceita {10,15,20} | `student_evaluations` |
| `weekday` — **definir uma única convenção** (0–6 vs. 1–7 com domingo=7) e usá-la em todo o código | `class_schedules` |
| Uma avaliação por aluno por período — hoje **não há** `UNIQUE`, é um gap real | `student_evaluations` |
| Um período ativo por escola — hoje **não há** índice único parcial garantindo isso | `evaluation_periods` |
| Convite: `status` só tem `pending`/`completed` — nunca `accepted` | `pending_invites` |
| `pool_lane` é `integer` — validar no formulário antes de enviar | `class_groups` |
| Uma chamada por turma/data/horário (não só por turma/data) | `class_sessions` |

## 6. Recomendações para o schema da v2 white label

1. **Adicionar `tenant_id`/`brand_id` acima de `organizations`** se o modelo for "uma instância
   compartilhada, várias marcas" (ver opção A em `09-multi-tenancy-e-whitelabel-gaps.md`), ou manter
   `organizations` como o próprio tenant se cada cliente for uma instância dedicada (opção B).
2. **Fechar os `UNIQUE`/`CHECK` que faltam** listados acima antes de replicar o schema — são bugs
   conhecidos, não decisões a preservar.
3. **Gerar os tipos TypeScript a partir do schema** (`supabase gen types typescript`) e usá-los nos
   `enum`/`CHECK` do formulário, para as duas camadas nunca divergirem de novo (causa raiz de pelo menos
   3 achados de funcionamento).
4. **Padronizar o padrão Vault-por-tenant** (já usado para a credencial Pacto) para **qualquer** segredo
   de cliente que o white label precisar guardar (gateway de pagamento, outro ERP, chave de WhatsApp
   Business etc.).
