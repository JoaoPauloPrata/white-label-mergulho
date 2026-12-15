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

## Migrations

| Arquivo | Situação |
|---|---|
| `0005_create_schools_and_memberships` | Aplicada em 2026-12-15 |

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

## A decidir / revisar

| Ponto | Onde |
|---|---|
| Caminho do código do Azulia citado em `tarefas/README.md` está desatualizado (o certo é `projetos/REINO_DE_AZULIA/REINO_DE_AZULIA/codigo-fonte/plataformaazulia`) | `tarefas/README.md` |
