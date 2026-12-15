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

## Migrations

| Arquivo | Situação |
|---|---|
| `0005_create_schools_and_memberships` | Aplicada em 2026-12-15 |
| `0006_create_tenant_branding` | **Pendente** |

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

## A decidir / revisar

| Ponto | Onde |
|---|---|
| Caminho do código do Azulia citado em `tarefas/README.md` está desatualizado (o certo é `projetos/REINO_DE_AZULIA/REINO_DE_AZULIA/codigo-fonte/plataformaazulia`) | `tarefas/README.md` |
| Lista de fontes permitidas, valores do tema padrão e modo escuro (identidade visual do produto) | Guia 08 §11 |
| Quem edita a marca: hoje administrador do cliente e da plataforma | Guia 08 §11 |
