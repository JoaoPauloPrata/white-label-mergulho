# Revisão da execução autônoma (2026-12-15)

Registro do que foi feito sem o usuário presente: ações pendentes dele, decisões tomadas por conta
própria e pontos a decidir. Base do artifact de revisão entregue ao final.

## Ações pendentes do usuário

| # | Ação | Origem |
|---|---|---|
| P1 | Testar o login real com um usuário do Supabase (não digito credenciais na nuvem) | 005 |
| P2 | Desligar o cadastro público (`disable_signup`) no dashboard do Supabase | 005 |
| ~~P3~~ | Feito em 2026-12-15: `get_advisors` só aponta "RLS sem policy" (proposital: a API usa `azulia_api` com BYPASSRLS) e a função `public.rls_auto_enable()` (ver P14) | 020 em diante |
| ~~P4~~ | Feito em 2026-12-15: migrations 0006–0021 aplicadas | todas |
| ~~P5~~ | Feito em 2026-12-15: R2 na conta pessoal joao@prata.dev, bucket `azulia-whitelabel-files`, chaves no Fly (tarefas 132, 133) | 011, 132 |
| P6 | Conferir no navegador, logado, a moldura (menu, seletor de escola, menu da conta) em desktop e 360 px | 026 |
| P7 | CI nos PRs: rodar `dotnet test` e `npm run lint/typecheck/build` a cada PR. Já existe o deploy da API (`.github/workflows/deploy-api.yml`), que roda `dotnet test` só no push na `main` | 021, 140 |
| ~~P8~~ | Feito em 2026-12-15: `Auth__ServiceKey` nos segredos do Fly | 022, 023 |
| ~~P9~~ | Feito em 2026-12-15: `Jobs__Enabled=true` no `fly.toml` (máquina única, sempre ligada) | 033 |
| ~~P11~~ | Feito em 2026-12-15: `Files__SigningKey` nos segredos do Fly | 091, 074 |
| P12 | Confirmar a licença do QuestPDF (Community, gratuita para receita anual abaixo de US$ 1 milhão; acima disso, licença paga) | 019 |
| P13 | Cadastrar o primeiro administrador da plataforma: `insert into platform_admins (user_id, created_at) values ('<id do usuário no Supabase Auth>', now());` | 016, 017 |
| P14 | Decidir sobre `public.rls_auto_enable()` (SECURITY DEFINER, dono `postgres`, não criada pelas nossas migrations; provavelmente da opção do Supabase de ligar RLS automaticamente): hoje `anon` e `authenticated` podem chamá-la via `/rest/v1/rpc`. Sugestão: `revoke execute on function public.rls_auto_enable() from anon, authenticated, public;` | advisors |
| P10 | Testar no navegador os fluxos de convite (`/signup`), redefinição (`/reset-password`) e "Minha conta" com contas reais | 022–024 |
| ~~P15~~ | Feito em 2026-12-16: migration `0022_create_school_integrations` aplicada com autorização do usuário (RLS ligado, `azulia_api` com acesso, nada exposto a `anon`/`authenticated`) | 120, 121 |
| P16 | Definir no Fly o segredo que cifra as credenciais das integrações: `flyctl secrets set -a azulia-whitelabel-api "Integrations__CredentialKey=<texto longo aleatório>"`. Sem ele, salvar credencial responde "cofre não configurado". Não trocar depois: as credenciais salvas deixam de abrir | 120 |

## Migrations

| Arquivo | Situação |
|---|---|
| `0005_create_schools_and_memberships` | Aplicada em 2026-12-15 |
| `0006_create_tenant_branding` | Aplicada em 2026-12-15 |
| `0007_create_invitations_and_password_resets` | Aplicada em 2026-12-15 |
| `0008_create_academic_structure` | Aplicada em 2026-12-15 |
| `0009_create_students_and_enrollments` | Aplicada em 2026-12-15 |
| `0010_create_job_runs` | Aplicada em 2026-12-15 |
| `0011_create_class_sessions_and_attendances` | Aplicada em 2026-12-15 |
| `0012_create_evaluations` | Aplicada em 2026-12-15 |
| `0013_create_notifications` | Aplicada em 2026-12-15 |
| `0014_create_wall` | Aplicada em 2026-12-15 |
| `0015_create_document_templates` | Aplicada em 2026-12-15 |
| `0016_create_content_library` | Aplicada em 2026-12-15 |
| `0017_create_certification` | Aplicada em 2026-12-15 |
| `0018_create_student_notes` | Aplicada em 2026-12-15 |
| `0019_add_member_audiences` | Aplicada em 2026-12-15 |
| `0020_add_renewal_warning_days` | Aplicada em 2026-12-15 |
| `0021_create_tenant_settings_and_student_retention` | Aplicada em 2026-12-15 |
| `0022_create_school_integrations` | Aplicada em 2026-12-16 |

Todas aplicadas em ordem (0006 → 0021) pelo MCP em 2026-12-15, com autorização do usuário. Conferido depois: RLS ligado nas 42 tabelas, `azulia_api` com acesso a todas, nenhuma exposta a `anon`/`authenticated`.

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
| 080 | Biblioteca, ferramentas, atualizações e conteúdo para famílias num modelo só (seções), da rede e não por escola | Como no Azulia; um código para quatro telas |
| 080 | Material em PDF enviado fica privado e abre por link de 10 min; rascunho só para quem gerencia | SEG-01 do Azulia |
| 081 | Calendário mensal, checklists e modelo de plano de aula são pastas da seção Ferramentas (mês/ano e nível da pasta) | Evita telas específicas |
| 082 | Aulas da trilha entram por link (pode ser o de um material da biblioteca); quiz com 2 a 6 opções; gabarito só no servidor | Critério da 082 |
| 083 | Tentativas ilimitadas; notificação de módulo concluído e certificado emitido vai para os administradores do cliente | O sistema não notifica o autor da própria ação |
| 084 | Certificado exige CPF no perfil; código de 12 caracteres único; baixar de novo não reemite | Critérios da 084 |
| 046 | Observações internas: quem vê o aluno escreve; remove o autor ou quem gerencia alunos | Recorte da ficha |
| 090 | "Públicos atendidos" do membro é informativo (não filtra turmas) | Sem regra no escopo |
| 047 | Prazo de aviso de rematrícula por escola (padrão 10 dias, como no Azulia) | Critério "prazo configurável" |
| 052 | Retenção por cliente, desligada por padrão; log de exclusão sem dados pessoais | LGPD |
| 051 | "Ano letivo" do filtro = 1º de janeiro até hoje; Excel com ClosedXML (MIT) | Não havia calendário letivo definido |
| 049 | Duplicidade = mesmo nome + mesma data de nascimento na escola; sem turma vai para "aguardando distribuição" | Reenviar a planilha não duplica |
| 049 | `.xls` antigo não é aceito (pede para salvar como .xlsx); processamento dentro da requisição, sem fila | 1.000 linhas em ~1 s; fila só se vierem planilhas muito maiores |

## A decidir / revisar

| Ponto | Onde |
|---|---|
| Caminho do código do Azulia citado em `tarefas/README.md` está desatualizado (o certo é `projetos/REINO_DE_AZULIA/REINO_DE_AZULIA/codigo-fonte/plataformaazulia`) | `tarefas/README.md` |
| Lista de fontes permitidas, valores do tema padrão e modo escuro (identidade visual do produto) | Guia 08 §11 |
| Quem edita a marca: hoje administrador do cliente e da plataforma | Guia 08 §11 |
| Funcionalidades do §8 do escopo entram no preço atual? (feitas: perfil, turmas de espera, selo de atenção especial, públicos/local) | 000 |
| Formatos de planilha aceitos na importação além do modelo próprio | 000, 049 |
| Modelo de pontuação da avaliação: fixo ou configurável por cliente (hoje configurável, padrão Azulia) | 000, 070 |
| Capa das pastas da biblioteca não foi feita (só título, descrição, categoria etc.) | 080 |
| "Sem download" no conteúdo para famílias só esconde o botão: PDF aberto no navegador sempre pode ser salvo | 085 |
| Página pública para terceiros validarem o código do certificado (não feita) | 084 |
| PDFs de avaliação/certificado no storage não são apagados quando o aluno é excluído pela retenção | 052 |
| ~~MFA para administradores~~ Decidido em 2026-12-15: fica de fora por ora (027 segue em `todo`, sem execução) | 027 |
| Domínio próprio do cliente depende de acesso à Vercel e ao DNS de teste (tarefa 014 não iniciada) | 014 |
| Integrações Pacto/EVO/Tecnofit/Next Fit (120–126): decidido em 2026-12-15 que cada escola gera a própria credencial no painel do sistema dela e a cadastra na central de integrações (120). Não há credencial central de homologação: a 120 e a 121 podem ser feitas com fornecedor simulado; cada integração real (122–126) só é testada com a credencial de uma escola piloto | 120–126 |
| PWA por cliente (015) e mapa das escolas (105) não iniciados | 015, 105 |

## Situação ao final da execução autônoma

- Concluídas (em `tarefas/done/`): 001–005, 010–013, 016–026, 030–033, 040–052, 060–062, 070–074, 080–086, 090, 091,
  100–104, 110, 111.
- Não iniciadas, por dependerem de decisão, acesso ou credencial externos: 000 (validação com o cliente), 014 (domínio
  próprio), 015 (PWA), 027 (MFA), 105 (mapa), 120–126 (integrações), 130–131 (verificações), 140 (produção), 141
  (repasse).
- Testes: 192 verdes (Domain 89, Application 6, Api 97). Frontend: lint, typecheck e build verdes.
- Branch `feat/005-auth-session`, sem push nem merge.
