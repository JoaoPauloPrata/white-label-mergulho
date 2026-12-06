# 02 · Papéis e permissões

> Fonte: `src/lib/role-context.tsx`, `src/lib/scoped-queries.ts`, `src/routes/_app.tsx`,
> `analise/02-funcionamento/funcionamento.md` (matriz de acesso e achados de segurança).

## 1. Os 5 papéis

Definidos em `role-context.tsx:11` como um único enum global (não por escola isoladamente, mas cada
vínculo escola↔usuário carrega seu próprio papel):

| Papel | Escopo | Quem é |
|---|---|---|
| `azulia_admin` | **Global** — todas as escolas/clientes da rede | Dono/operador da plataforma (equivalente ao "super admin" de um SaaS white label) |
| `manager` | Uma ou mais escolas (via vínculo) | Gestor/dono da escola-cliente |
| `coordinator` | Uma ou mais escolas | Coordenador pedagógico — gerencia turmas e aprova avaliações |
| `teacher` | Uma ou mais escolas, mas só enxerga **seus próprios alunos** (desde SEG-04) | Professor — dá aula, faz chamada, avalia |
| `licenciado` | Um tipo especial de "escola" (`schools.school_type='licenciado'`) | Parceiro/revendedor; acesso restrito a uma única tela |

Um usuário pode ter **múltiplos vínculos** (`school_members`) em escolas diferentes, cada um com seu
próprio papel; a tela troca de "escola ativa" num seletor na topbar. `azulia_admin` não tem vínculo em
`school_members` — está listado à parte em `azulia_admins` e escolhe qualquer escola para "entrar".

**Recomendação para o white label:** ao introduzir o conceito de "cliente/tenant" (dono do White Label,
distinto do dono da instância Azulia), este papel de admin global precisa virar dois níveis:
`platform_admin` (dono do software) e `tenant_admin` (dono de uma instância/marca white label, que por
sua vez tem suas próprias escolas). Ver `09-multi-tenancy-e-whitelabel-gaps.md`.

## 2. Matriz de acesso por tela (estado atual)

| Tela / rota | admin | manager | coordinator | teacher | licenciado |
|---|:--:|:--:|:--:|:--:|:--:|
| `/reino-central` (dashboard) | ✅ visão de rede | ✅ visão da escola | ✅ turmas sob supervisão | ✅ minhas turmas | ⛔ |
| `/pequenos-azulianos` (alunos) | ✅ + toggle Crianças/Adultos | ✅ | ✅ | 👁 leitura | ⛔ |
| `/pequenos-azulianos/turmas` (turmas) | ✅ | ✅ | ✅ | 👁 leitura | ⛔ |
| `/pequenos-azulianos/$alunoId` (ficha do aluno) | ✅ | ✅ | ✅ | 👁 sem dados do responsável | ⛔ |
| `/mare-do-dia` (agenda/chamada) | ✅ sem chamada | ✅ sem chamada | ✅ + chamada | ✅ + chamada | ⛔ |
| `/portal-de-nivel` + `/avaliacao/*` (avaliação) | ✅ | ✅ aprova | ✅ aprova | ✅ avalia (e aprova a própria) | ⛔ |
| `/desafios` (Câmara dos Desafios) | ✅ CRUD | 👁 | 👁 | 👁 | ✅ **única tela liberada** |
| `/biblioteca` (Biblioteca Encantada, 4 abas) | ✅ CRUD + aba Adultos | 👁 | 👁 | 👁 | ⛔ |
| `/guardioes-do-reino` (equipe/escolas/mural) | ✅ escolas + equipe | ✅ equipe + Mural | 👁 só Mural | 👁 só Mural | ⛔ |
| `/nucleo-do-reino` (configurações da escola) | ✅ | ✅ | ⛔ | ⛔ | ⛔ |
| `/integracoes`, `/integracao-pacto` | ✅ | ✅ | ⛔ | ⛔ | ⛔ |

Legenda: ✅ pode agir · 👁 só leitura · ⛔ bloqueado (redirect).

## 3. Helpers de permissão (client-side)

Declarados em `role-context.tsx:224-239` — usados para esconder/mostrar UI, **não** são a fronteira de
segurança real:

```
isAzuliaAdmin / isManager / isCoordinator / isTeacher / isLicenciado   → checagem direta de papel
canSeeCadastroMaterial(r)        → admin
canManageStudents(r)             → admin, manager, coordinator
canSeeStudentPrivateData(r)      → admin, manager, coordinator (esconde dados do responsável do professor)
canPublishPost(r)                → admin, manager, coordinator
canInviteMembers(r)              → admin, manager
canApproveProgression(r)         → admin, manager, coordinator
canRequestProgression(r)         → teacher, admin (hoje não usado em lugar nenhum)
canAccessNucleo(r)               → manager, admin
canDeactivateSchool(r)           → admin
```

**Lição importante (achado da auditoria):** hoje existem **três definições divergentes da mesma regra**
em pontos diferentes — o helper `canPublishPost` diz uma coisa, o componente do Mural checa outra
condição direto (`role === manager || azulia_admin`), e a policy RLS `posts_insert` permite uma terceira
combinação. Ao reconstruir: **cada regra de negócio deve existir em UM único lugar** (idealmente uma
função SQL usada tanto pela policy quanto — via RPC ou introspecção — pela UI), nunca replicada em três
camadas que podem divergir silenciosamente.

## 4. Onde a autorização É de fato aplicada hoje

| Camada | O que garante | Confiável? |
|---|---|---|
| Componente React (esconder botão, redirect de rota) | Só experiência de uso | ❌ Não é segurança — qualquer chamada direta à API contorna |
| `src/lib/scoped-queries.ts` (`applySchoolScope`/`applyTeacherScope`) | Filtro de conveniência (`.eq("school_id", …)`) adicionado no client | ❌ Mesma ressalva — e nem é usado de forma consistente em todas as telas |
| **RLS no Postgres** (`get_my_school_ids()`, `can_see_student()`, etc.) | Isolamento real por escola; desde SEG-04, professor só vê alunos das próprias turmas | ✅ Esta é a fronteira real, mas **incompleta** hoje (ver abaixo) |
| `createServerFn` do TanStack Start (`signup.functions.ts`, `students-bulk.functions.ts`, `pacto-*.functions.ts`, `certificates.functions.ts`) | Revalida identidade (`admin.auth.getUser`) e checa papel no banco antes de usar a `service_role` key | ✅ Bom padrão — é o único lugar hoje com autorização server-side robusta |

**Lacunas conhecidas na fronteira RLS (não repetir na v2):**
- Escola pausada (`schools.is_active=false`) só bloqueia no front — `get_my_school_ids()` não filtra por
  isso, então a API continua liberada para membros de uma escola suspensa.
- O papel `licenciado` é tratado como membro comum de escola pelo RLS — a restrição a uma única tela é
  só do lado do cliente.
- Várias tabelas de escrita (avaliações, notificações) tinham policies amplas demais (`qualquer membro
  da escola pode alterar`), sendo corrigidas incrementalmente — ver `06-seguranca-licoes-aprendidas.md`.

**Regra de ouro para a v2:** *"o que a tela esconde, o banco também tem que recusar."* Trate toda regra
de acesso por papel como uma regra de RLS/policy em primeiro lugar; o componente React só reflete o que
o banco permite, nunca decide sozinho.

## 5. Fluxos de autenticação e onboarding

- **Login** (`/login`): e-mail + senha via GoTrue. Depois do login, consulta `school_members` e roteia:
  `licenciado` → `/desafios`; demais papéis → `/reino-central`.
- **Cadastro é só por convite** (`disable_signup=true` no painel do Supabase — self-signup público fica
  **fechado**; é uma decisão de segurança, não só de produto).
  - Gestor/admin **pré-cadastra** um membro (`pending_invites`: e-mail, nome, papel, escola, token,
    validade de 14 dias).
  - O convidado completa o cadastro em 3 passos (`/completar-cadastro`): localizar convite pelo e-mail →
    dados pessoais (nome, CPF com validação de dígito verificador, nascimento, confirmação de e-mail,
    senha ≥ 8 caracteres) → código do convite → `completeSignup` (server function) cria usuário +
    `profiles` + `school_members` e consome o convite.
- **Esqueci minha senha:** não é self-service por e-mail — o gestor gera um **código de redefinição**
  (24h, uso único) e o repassa ao usuário; `resetPasswordToDefault` reseta para uma senha padrão fixa e
  ativa `must_change_password`.
  - ⚠️ **Decisão de negócio conhecida e mantida pelo dono:** a senha padrão é a mesma string fixa para
    toda conta nova/resetada. Isso é aceitável **somente** porque a leitura do `reset_token` está
    travada por `REVOKE` de coluna (só `service_role` lê). Num white label, **decidir isso por tenant**
    (permitir tenant optar por senha aleatória enviada por e-mail) é mais seguro por padrão.
- **Troca de senha obrigatória:** modal bloqueante controlado por `profiles.must_change_password` — hoje
  é checagem **client-side** (não impede o uso da sessão via API direta).
- **Completar perfil** (`/completar-perfil`): nome, CPF, telefone, nascimento — para contas que entraram
  sem esses dados.
- **Gates de acesso:**
  - `/acesso-negado` — usuário autenticado sem nenhum vínculo ativo.
  - `/escola-pausada` — escola com `is_active=false` (hoje só client-side, ver lacuna acima).
  - Redirect automático do `licenciado` para `/desafios`.

## 6. Estrutura "rede" já existente (base para multi-cliente)

- `organizations` (`type`: `single` | `network`) → `schools` → `school_members` (usuário + papel + escola).
- `schools.school_type` (`standard` | `licenciado`) e `schools.is_active` (pausar cliente sem excluir).
- Isso já modela "uma rede com várias unidades" — é o esqueleto certo para "um tenant com várias
  unidades/filiais" no white label. O que falta é a camada **acima** de `organizations`: hoje há
  implicitamente **uma única marca** para todas as organizations. Ver `09-multi-tenancy-e-whitelabel-gaps.md`.
