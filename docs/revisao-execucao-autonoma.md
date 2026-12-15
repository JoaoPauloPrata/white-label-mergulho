# Revisão da execução autônoma (2026-12-15)

Registro do que foi feito sem o usuário presente: ações pendentes dele, decisões tomadas por conta
própria e pontos a decidir. Base do artifact de revisão entregue ao final.

## Ações pendentes do usuário

| # | Ação | Origem |
|---|---|---|
| P1 | Testar o login real com um usuário do Supabase (não digito credenciais na nuvem) | 005 |
| P2 | Desligar o cadastro público (`disable_signup`) no dashboard do Supabase | 005 |
| P3 | Rodar `get_advisors` (security) depois das migrations aplicadas | 020 em diante |
| P4 | Aplicar no Supabase as migrations ainda não aplicadas (lista na seção "Migrations") | todas |
| P5 | Criar no Supabase Storage o bucket **privado** `tenant-files` e configurar na API de produção `Storage__Provider=Supabase`, `Storage__SupabaseUrl=https://fpptkkgnqfosfyjhxjdl.supabase.co`, `Storage__ServiceKey=<service_role>` | 011 |
| P6 | Conferir no navegador, logado, a moldura (menu, seletor de escola, menu da conta) em desktop e 360 px | 026 |
| P7 | Configurar CI (GitHub Actions ou outro) rodando `dotnet test` e `npm run lint/typecheck/build` | 021, 140 |
| P8 | Configurar na API de produção `Auth__ServiceKey` (service_role do Supabase): sem ela, convites e redefinição de senha respondem "indisponível" | 022, 023 |
| P9 | Ligar as rotinas em uma instância de produção: `Jobs__Enabled=true` | 033 |
| P11 | Configurar `Files__SigningKey` (segredo longo, igual em todas as instâncias da API): assina os links temporários de imagens do mural e PDFs | 091, 074 |
| P12 | Confirmar a licença do QuestPDF (Community, gratuita para receita anual abaixo de US$ 1 milhão; acima disso, licença paga) | 019 |
| P13 | Cadastrar o primeiro administrador da plataforma: `insert into platform_admins (user_id, created_at) values ('<id do usuário no Supabase Auth>', now());` | 016, 017 |
| P10 | Testar no navegador os fluxos de convite (`/signup`), redefinição (`/reset-password`) e "Minha conta" com contas reais | 022–024 |

## Migrations

| Arquivo | Situação |
|---|---|
| `0005_create_schools_and_memberships` | Aplicada em 2026-12-15 |
| `0006_create_tenant_branding` | **Pendente** |
| `0007_create_invitations_and_password_resets` | **Pendente** |
| `0008_create_academic_structure` | **Pendente** |
| `0009_create_students_and_enrollments` | **Pendente** |
| `0010_create_job_runs` | **Pendente** |
| `0011_create_class_sessions_and_attendances` | **Pendente** |
| `0012_create_evaluations` | **Pendente** |
| `0013_create_notifications` | **Pendente** |
| `0014_create_wall` | **Pendente** |
| `0015_create_document_templates` | **Pendente** |

## Decisões tomadas por conta própria

| Tarefa | Decisão | Motivo |
|---|---|---|
| 005 | Fixado `Microsoft.Bcl.Cryptography` 10.0.16 | `restore` falhava com NU1903 (vulnerabilidade alta no transitivo do JwtBearer) |
| 020 | Administrador do cliente = `tenant_members.role = 'admin'`; administrador da plataforma = tabela `platform_admins` (entra em qualquer tenant sem vínculo) | Guia 02 §1 recomenda separar `platform_admin` e `tenant_admin`; nenhum dos dois tem vínculo por escola |
| 020 | Perfil (`profiles`) é por conta de usuário, não por tenant | A conta do Supabase Auth é global; CPF/telefone são da pessoa |
| 020 | FKs compostas `(tenant_id, school_id)` e `(tenant_id, user_id)` | O banco impede um vínculo apontar para escola ou membro de outro tenant |
| 020 | "Públicos atendidos" do membro ficou para a 041 | Os públicos configuráveis nascem na 041 |
| 020 | Matriz de permissões única em `Domain/Access/RolePermissions.cs`, devolvida ao frontend em `/api/me/schools` | Guia 02 §3: regra em um só lugar |
| 020 | Admin (cliente e plataforma) tem todas as permissões menos "fazer chamada" | Guia 02 §2: admin/gestor sem chamada |
| 021 | Escola ativa vai no cabeçalho `X-School-Id`, revalidada a cada requisição contra os vínculos do banco | Escopo explícito sem colocar o id em toda URL; o cabeçalho é só preferência |
| 021 | Administrador da plataforma entra em escola pausada (para inspecionar/reativar); demais papéis não | Operação da plataforma |
| 021 | Teste de matriz lê as políticas dos endpoints e testa cada papel automaticamente | Endpoint novo entra na suíte sem teste escrito à mão |
| 011 | `TenantBranding` é agregado próprio (tabela 1:1), não value object do `Tenant` | Resolução por host fica leve; o guia 08 sugeria value object |
| 011 | Regra de contraste real: primária com 3:1 contra o fundo branco | Com texto preto/branco, 4,5:1 sempre é atingido; sem essa regra nada seria recusado |
| 011 | Fonte: só `system` na lista fechada; SVG recusado no upload | Identidade não definida; SVG pode conter script |
| 011 | Arquivos em bucket privado, servidos pela API com URL versionada | Guia 06 R2: bucket nasce privado |
| 013 | Módulo "Integrações" incluído nos rótulos editáveis | Está no menu do gestor |
| 018 | Termos editáveis: aluno, turma, nível, aula, professor, coordenador, gestor, escola, local, público, avaliação, competência, responsável | Lista final era ponto em aberto |
| 026 | Itens de menu só aparecem quando a página existe (`AVAILABLE_HREFS`) | Evita links quebrados durante a construção |
| 022 | Cadastro por convite pede e-mail **e código** antes dos dados pessoais (no Azulia: e-mail → dados → código) | Evita descobrir e-mails da equipe pelo formulário |
| 022 | Código de convite guardado só como hash; "copiar código" virou "gerar novo código" | Guia 06 R1 (segredo nunca legível) |
| 022 | E-mail que já tem conta (outro cliente) aceita o convite com a senha da conta existente | Conta do Supabase é global |
| 023 | Sem senha temporária: o código de redefinição leva direto à definição da nova senha | Elimina a senha fixa do Azulia (SEG-08) e responde ao ponto "política de senha inicial" da 000 |
| 023 | `must_change_password` bloqueia a API inteira, menos os endpoints da própria conta | Regra exigida no servidor (guia 06) |
| 024 | Bloqueio por perfil incompleto é só de tela; o da troca de senha é na API | Perfil incompleto é qualidade de dado, não segurança |
| 040 | Níveis por cliente (padrão da rede), não por escola | Progressão igual em todas as unidades; ponto em aberto da 040 |
| 041 | Públicos configuráveis por cliente, sem padrão criança/adulto | Ponto em aberto da 000 |
| 041 | Local da turma é texto livre (até 60) | Generaliza a "raia" numérica do Azulia |
| 042 | Turmas de espera por escola, não por público | Simplifica; público pode ser filtrado depois |
| 044 | Histórico de turmas = as próprias matrículas (início/fim), sem tabela extra | Uma fonte só |
| 044 | Desmatricular da última turma leva para "Aguardando distribuição"; desativar leva para "Inativos" | Aluno ativo nunca fica sem turma |
| 045 | Sem `pg_trgm` na busca por nome | Extensão em schema diferente no Supabase e no Postgres dos testes; volume por escola é pequeno |
| 070 | Modelo de avaliação configurável por cliente, padrão = Azulia (ED 1/DB 2/DMB 4; frequência 0/10/15/20 em ≤50%, ≤70%, >70%; atitudes 1/5/10; fases ≥60% e ≥80%) | Ponto em aberto do escopo §6; números tirados do código do Azulia |
| 072 | Fluxo com um status só para "enviada/aguardando aprovação"; autoaprovação do professor só com a configuração da escola (padrão desligado) | Simplifica o fluxo do Azulia; R4 |
| 073 | Promoção ao atingir a fase máxima: imediata se a gestão aprova, pendente se o professor autoaprova | Guia 03 §3.5 |
| 110 | Notificações por consulta a cada 30 s e ao focar a aba (sem SignalR/SSE) | Proxy do Next na Vercel corta conexões longas; ponto em aberto do escopo §6 |
| 111 | Alertas diários em lote, para gestão e coordenação, com deduplicação diária | Critérios da 111 |
| 062 | Semáforo: ≥80% boa, 60–79% atenção, <60% baixa; alerta com 3 faltas seguidas | Não havia faixa definida |
| 091 | Mural por escola; imagens privadas por link assinado de 10 min, só no host do cliente | Ponto em aberto; SEG-01 do Azulia |
| 019 | Cliente personaliza só blocos de texto do PDF (título, cabeçalho, rodapé, assinatura, logo), não o layout | Ponto em aberto da 019 |
| 016 | Provisionar com identificador repetido é recusado (não duplica) | Idempotência pedida |
| 100 | Painéis sem biblioteca de gráficos (barras em CSS com tabela ao lado) | Leve, acessível, segue a marca |
| 033 | Rotinas desligadas por padrão, cron em horário de Brasília, trava por advisory lock e log em `job_runs` | Critérios da 033 |

## A decidir / revisar

| Ponto | Onde |
|---|---|
| Caminho do código do Azulia citado em `tarefas/README.md` está desatualizado (o certo é `projetos/REINO_DE_AZULIA/REINO_DE_AZULIA/codigo-fonte/plataformaazulia`) | `tarefas/README.md` |
| Lista de fontes permitidas, valores do tema padrão e modo escuro (identidade visual do produto) | Guia 08 §11 |
| Quem edita a marca: hoje administrador do cliente e da plataforma | Guia 08 §11 |
| Funcionalidades do §8 do escopo entram no preço atual? (feitas: perfil, turmas de espera, selo de atenção especial, públicos/local) | 000 |
| Formatos de planilha aceitos na importação além do modelo próprio | 000, 049 |
| Modelo de pontuação da avaliação: fixo ou configurável por cliente | 000, 070 |

## Onde parei na primeira rodada (limite de uso em 2026-12-15, já superado)

- Concluídas: 005, 011, 012, 013, 018, 020–026, 031, 033, 040–045, 048, 060, 061.
- Em andamento (`tarefas/doing/`): 030 (falta ligar preferências de notificação à 110), 046 (falta histórico de
  avaliações/frequência), 062 (falta PDF e notificações), 070 (domínio e testes prontos), 090 (falta "públicos atendidos").
- Avaliação (070–073): domínio `Evaluation`/`EvaluationModel` com testes e migration `0012` prontos. Casos de uso
  escritos mas **sem persistência**, guardados em `docs/wip/*.cs.txt` (fora do build). Próximo passo: repositórios Dapper,
  endpoints, testes de integração e telas.
- Decisões da avaliação: modelo configurável por cliente com o do Azulia como padrão (ED 1/DB 2/DMB 4; frequência
  0/10/15/20 com faixas ≤50%, ≤70%, >70%; atitudes 1/5/10; fases ≥60% e ≥80%); cópia do modelo em cada avaliação;
  fluxo rascunho → enviada → aprovada/rejeitada → concluída; autoaprovação do professor só com a configuração da escola
  ligada (padrão desligado) e deixa a promoção pendente da gestão.
- Faixas do semáforo de frequência (062): ≥80% boa, 60–79% atenção, <60% baixa; alerta com 3 faltas seguidas.
- Não iniciadas: 014–017, 019, 027, 032 (núcleo feito), 047, 049–052, 071–074, 080–086, 091, 100–105, 110–111,
  120–126, 130–141.
