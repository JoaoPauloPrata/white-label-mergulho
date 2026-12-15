# Autorização

Toda regra de acesso vale na API. A tela só esconde o que a API recusaria (guia 06, regra-mestra).

## Papéis

| Papel | Onde fica | Alcance |
|---|---|---|
| Administrador da plataforma | `platform_admins` | Todos os clientes, sem vínculo; entra até em escola pausada |
| Administrador do cliente | `tenant_members.role = 'admin'` | Todas as escolas do cliente |
| Gestor | `school_members.role = 'manager'` | Uma escola (um vínculo por escola) |
| Coordenador | `school_members.role = 'coordinator'` | Turmas que supervisiona, ou todas com `sees_all_classes` |
| Professor | `school_members.role = 'teacher'` | As próprias turmas |
| Licenciado | `school_members.role = 'licensee'` | Só o conteúdo para famílias (086) |

Um usuário pode ter papéis diferentes em escolas diferentes do mesmo cliente.

## Como a API decide

Ordem do pipeline: autenticação (JWT do Supabase) → resolução do tenant pelo host → membro do tenant
(`TenantMemberRequirement`) → **política de acesso do endpoint** (`AccessMiddleware`).

Cada endpoint declara uma política (`Api/Access/AccessPolicies.cs`); endpoint sem política e sem
`AllowAnonymous` quebra o teste `Every_endpoint_is_anonymous_or_declares_an_access_policy`.

| Política | Quem passa | Erro |
|---|---|---|
| `RequireMember()` | Qualquer membro do tenant | — |
| `RequireSchool(permissão?)` | Quem tem vínculo ativo na escola do cabeçalho `X-School-Id`, escola ativa e papel com a permissão | `Access.SchoolRequired` (400), `Access.SchoolForbidden`, `Access.SchoolPaused`, `Access.PermissionDenied` (403) |
| `RequireTenantAdmin()` | Administrador do cliente ou da plataforma | `Access.TenantAdminRequired` (403) |
| `RequirePlatformAdmin()` | Administrador da plataforma | `Access.PlatformAdminRequired` (403) |

- A escola ativa vem do cabeçalho, mas é sempre conferida contra os vínculos lidos do banco a cada
  requisição. Escola de outro tenant, sem vínculo ou inexistente dão o mesmo `Access.SchoolForbidden`.
- Handlers e consultas leem a escola de `ISchoolScope`, nunca do corpo da requisição.
- Escopo de linha (professor só vê as próprias turmas e alunos; coordenador só as supervisionadas):
  `ISchoolScope.SeesEveryClass` é falso para eles e as consultas filtram pelas turmas do usuário.
- Pausar uma escola limpa o cache de vínculos: o bloqueio vale na requisição seguinte.

## Matriz de permissões

Fonte única: `src/AzuliaWhiteLabel.Domain/Access/RolePermissions.cs`. O frontend recebe a lista de
permissões por escola em `GET /api/me/schools` e só a usa para esconder botões e menus.

| Permissão | Admin (cliente/plataforma) | Gestor | Coordenador | Professor | Licenciado |
|---|:--:|:--:|:--:|:--:|:--:|
| Ver painel | ✅ | ✅ | ✅ | ✅ | — |
| Ver alunos | ✅ | ✅ | ✅ | ✅ (os seus) | — |
| Gerir alunos | ✅ | ✅ | ✅ | — | — |
| Ver dados do responsável | ✅ | ✅ | ✅ | — | — |
| Ver turmas | ✅ | ✅ | ✅ | ✅ (as suas) | — |
| Gerir turmas | ✅ | ✅ | ✅ | — | — |
| Ver agenda | ✅ | ✅ | ✅ | ✅ | — |
| Fazer chamada | — | — | ✅ | ✅ | — |
| Ver avaliações | ✅ | ✅ | ✅ | ✅ | — |
| Avaliar alunos | ✅ | ✅ | ✅ | ✅ | — |
| Aprovar avaliações | ✅ | ✅ | ✅ | — (configurável, 030) | — |
| Ver biblioteca / trilha | ✅ | ✅ | ✅ | ✅ | — |
| Gerir biblioteca | ✅ | — | — | — | — |
| Ver conteúdo para famílias | ✅ | ✅ | ✅ | ✅ | ✅ |
| Gerir conteúdo para famílias | ✅ | — | — | — | — |
| Ver equipe | ✅ | ✅ | ✅ | ✅ | — |
| Gerir equipe (convites) | ✅ | ✅ | — | — | — |
| Ver mural | ✅ | ✅ | ✅ | ✅ | — |
| Publicar no mural | ✅ | ✅ | ✅ | — | — |
| Configurações da escola | ✅ | ✅ | — | — | — |
| Integrações | ✅ | ✅ | — | — | — |
| Relatórios | ✅ | ✅ | ✅ | — | — |

## Testes

`tests/AzuliaWhiteLabel.Api.Tests/Access/AuthorizationTests.cs` lê as políticas dos endpoints mapeados e
chama cada um com cada papel (gestor, coordenador, professor, licenciado, administrador do cliente),
esperando `Access.PermissionDenied` exatamente quando a matriz nega. Endpoint novo entra na suíte sozinho.
