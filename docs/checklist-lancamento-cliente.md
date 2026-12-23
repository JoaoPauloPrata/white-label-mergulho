# Checklist de lançamento de cliente

Conferir antes de um cliente (tenant) novo entrar em produção. Derivado do guia 06 (checklist de lançamento de
tenant) e da verificação de segurança da tarefa 130. O que é garantido pelo código, e coberto por teste
automatizado, está marcado como **automático**: não precisa ser refeito a cada cliente, só não pode regredir (CI).

## Plataforma (uma vez, e a cada deploy)

- [ ] **Automático.** Testes da API verdes (`dotnet test`). Entre eles: matriz de papéis × endpoints
      (`AuthorizationTests`), ids de outra escola e de outro cliente (`ForeignResourceTests`), nenhum endpoint lê o
      tenant da requisição (`EndpointTenantConventionTests`), headers de segurança e CORS (`SecurityHeadersTests`).
- [ ] Toda migration aplicada no Supabase (`list_migrations` igual a `db/migrations/`).
- [ ] Advisor de segurança do Supabase (`get_advisors`, tipo `security`) sem alerta novo.
- [ ] Supabase Auth com proteção contra senha vazada ligada no dashboard do Supabase
      (https://supabase.com/docs/guides/auth/password-security).
      Aparece como alerta no advisor enquanto estiver desligada.
- [ ] Toda tabela do `public` com RLS habilitado e sem policy para `anon`/`authenticated` (consulta abaixo).
- [ ] A API conecta com o papel `azulia_api`, nunca `postgres` ou `service_role`.
- [ ] Segredos só em `fly secrets` (API) e nas variáveis da Vercel (frontend), nunca no repositório:
      connection string, `Auth__ServiceKey`, chave do R2, `Integrations__CredentialKey`, chave de assinatura de
      arquivos, token da Vercel. No frontend, só `NEXT_PUBLIC_SUPABASE_URL` e a chave publicável são públicas.
- [ ] `Cors__AllowedOrigins` vazio em produção: o navegador fala só com o próprio host do cliente, e o Next.js
      encaminha `/api` para a API.
- [ ] Bucket do R2 privado: arquivos só saem por link assinado e temporário (`/api/files/{token}`), presos ao
      cliente dono do arquivo.

```sql
-- Tabelas sem RLS ou com policy (esperado: nenhuma linha)
select c.relname, c.relrowsecurity,
       (select count(*) from pg_policies p where p.schemaname = 'public' and p.tablename = c.relname) as policies
from pg_class c join pg_namespace n on n.oid = c.relnamespace
where n.nspname = 'public' and c.relkind = 'r'
  and (not c.relrowsecurity
       or exists (select 1 from pg_policies p where p.schemaname = 'public' and p.tablename = c.relname));
```

## Por cliente

- [ ] Cliente criado pelo console da plataforma, com slug e nome corretos.
- [ ] Domínio próprio adicionado, DNS verificado (`check`) e marcado como principal; o domínio provisório continua
      redirecionando para ele.
- [ ] Marca conferida no domínio do cliente: nome, cor primária, logo, favicon e imagem de login (o ícone do app
      instalado sai do logo).
- [ ] Primeiro administrador entrou por convite e trocou a senha inicial.
- [ ] Não existe cadastro aberto: a conta só nasce por convite ou código do administrador.
- [ ] Integração (Pacto, EVO, Tecnofit, Next Fit), se houver: credencial gravada pela tela de integrações (fica
      cifrada no banco com `Integrations__CredentialKey`) e uma sincronização de teste concluída.
- [ ] Teste manual de fumaça no domínio do cliente, com um usuário de cada papel (administrador, gestor,
      coordenador e professor): cada um vê só as próprias escolas e turmas.
- [ ] MFA para administradores: ainda não existe (tarefa 027, a confirmar com o cliente). Registrar com o cliente
      se é pré-requisito.
