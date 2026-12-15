# 021 · Autorização por papel e escopo no servidor

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.1, §2.5 |
| Depende de | 020, 002 |
| Ref. Azulia | Guia 02 §2–4 (matriz de acesso); guia 06 (R4, R5, R6); `azulia:src/lib/role-context.tsx` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Toda regra de acesso vale na API; a tela só esconde. O que a tela oferece, a API aceita.

## O que fazer

- [x] Políticas por papel: plataforma (tudo), cliente (todas as escolas do tenant), gestor (uma escola), coordenador (turmas supervisionadas ou todas, se `vê todas as turmas`), professor (as próprias turmas)
- [x] Escopo de escola ativa validado contra os vínculos do usuário em toda requisição
- [x] Professor vê só os próprios alunos e não vê dados do responsável (SEG-04 e `canSeeStudentPrivateData` do Azulia)
- [x] Escrita escopada por autoria ou papel, não só por escola (R4)
- [x] Matriz de acesso documentada em `docs/` e espelhada no frontend (só para esconder)
- [x] Testes de impersonação: cada papel × cada endpoint, entre escolas e entre tenants

## Critérios de aceite

- Suíte de testes de autorização verde e rodando no CI
- Nenhum endpoint de dados sem política explícita

## Pontos em aberto

Nenhum.

## Notas de execução

- Políticas por endpoint (`RequireMember`, `RequireSchool(permissão)`, `RequireTenantAdmin`, `RequirePlatformAdmin`)
  aplicadas pelo `AccessMiddleware`, depois da checagem de membro do tenant. Escola ativa no cabeçalho
  `X-School-Id`, conferida contra os vínculos do banco em toda requisição; `ISchoolScope` para os handlers.
- Matriz única em `Domain/Access/RolePermissions.cs`, documentada em `docs/autorizacao.md` e devolvida ao
  frontend em `/api/me/schools` (o menu da 026 usa para esconder).
- Escopo de linha do professor/coordenador: `ISchoolScope.SeesEveryClass`; as consultas de turmas e alunos
  (041, 043) filtram por ele e têm os testes de "professor só vê os próprios alunos".
- Testes: convenção (endpoint sem política quebra a suíte), matriz papel × endpoint gerada dos metadados,
  escola de outro tenant/sem vínculo/pausada, administrador do cliente restrito ao próprio tenant.
- Não há CI no repositório: a suíte roda em `dotnet test`. Configurar CI fica como pendência (140).
- Junto vieram os endpoints de escolas do cliente (listar, criar, editar, pausar, reativar) da 032, que
  continua em `todo/` para convite do gestor, turmas de espera e geocodificação.
- **Resumo:** sem migration; 114 testes verdes.
