# 020 · Escolas e vínculos de membros

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.5 |
| Depende de | 010 |
| Ref. Azulia | Guia 02 §1 e §6; guia 04 §2.1 (`organizations`, `schools`, `school_members`) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Modelar escolas do cliente e o vínculo usuário × escola × papel.

## O que fazer

- [x] Migration `schools` (tenant, nome, cidade, UF, CEP, tipo: padrão/licenciada, ativa/pausada)
- [x] Migration `school_members` (usuário, escola, papel, vê todas as turmas, públicos atendidos, ativo)
- [x] Papéis: administrador da plataforma, administrador do cliente, gestor, coordenador, professor (+ licenciado, 086)
- [x] Perfil do usuário (`profiles`): nome, CPF, telefone, nascimento, troca de senha obrigatória
- [x] Endpoint "meus vínculos" para o seletor de escola ativa (026)

## Critérios de aceite

- Um usuário pode ter vínculo em várias escolas do mesmo cliente com papéis diferentes
- Escola pausada some dos vínculos ativos

## Pontos em aberto

Nenhum.

## Notas de execução

- Papéis: administrador da plataforma em `platform_admins` (entra em qualquer tenant sem vínculo; a checagem de
  membro do tenant passou a aceitá-lo); administrador do cliente em `tenant_members.role = 'admin'`; gestor,
  coordenador, professor e licenciado em `school_members.role`. Enum de domínio `Role`/`SchoolRole`.
- `schools` e `school_members` com FKs compostas por `tenant_id` (um vínculo não aponta para escola de outro
  tenant). `tenant_members` ganhou `updated_at`.
- `profiles` é por conta (a conta do Supabase Auth é global). CPF e telefone como value objects (`Cpf` com dígito
  verificador, `PhoneNumber`).
- Matriz de permissões em `Domain/Access/RolePermissions.cs` (fonte única, base da 021).
- `GET /api/me/schools`: escolas ativas com papel e permissões, `hasPausedSchools` para a tela de bloqueio (025).
- "Públicos atendidos" do membro fica para a 041, onde os públicos nascem.
- Enum ↔ coluna `text` por `DbEnum` (snake_case do nome do membro).
- **Resumo:** migration `0005_create_schools_and_memberships` (aplicada no Supabase em 2026-12-15); agregados
  `School`, `TenantMember`, `Profile`; repositórios Dapper; `AccessQueries`; 107 testes verdes.
