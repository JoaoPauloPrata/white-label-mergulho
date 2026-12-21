# 014 · Domínio próprio do cliente (CNAME)

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.4 |
| Depende de | 010 |
| Ref. Azulia | Guia 09 §3.3 |
| Branch | `feat/014-custom-domain` |
| Início | 2026-12-21 |
| Conclusão | 2026-12-21 |

## Objetivo

Além do subdomínio da plataforma, o cliente aponta um domínio próprio por CNAME.

## O que fazer

- [x] Cadastro de domínio próprio pelo administrador da plataforma
- [x] Instruções de CNAME exibidas ao cadastrar; verificação de DNS
- [x] Registro do domínio na Vercel (TLS automático) e em `tenant_hosts` (CORS não é necessário: o navegador chama `/api` na própria origem, ver 010)
- [x] Redirecionamento do subdomínio para o domínio próprio, se configurado
- [ ] Teste ponta a ponta com domínio real (depende do token da Vercel e de um DNS de teste)

## Critérios de aceite

- Um domínio de teste com CNAME abre a plataforma com a marca certa e HTTPS válido

## Pontos em aberto

Nenhum.

## Notas de execução

- **Modelo (`0026_add_custom_domains`):** `tenant_hosts` ganhou `is_custom`, `verified_at` e `is_primary` (um
  principal por cliente, índice único parcial). Subdomínio da plataforma nasce verificado; domínio próprio nasce
  pendente e só fica verificado quando a Vercel confirma o DNS. Hosts existentes viram verificados e o mais antigo de
  cada cliente vira principal. Checks: host da plataforma sempre verificado; principal sempre verificado.
- **Domínio:** `TenantHost` (filho do agregado `Tenant`) e `Tenant.PrimaryHost`. Comportamentos: `AddCustomDomain`,
  `MarkHostVerified` (verificado uma vez fica verificado: DNS que quebra depois é problema do cliente, e o principal
  não oscila), `SetPrimaryHost` (só host verificado), `RemoveHost` (nunca o principal, então o cliente sempre tem um
  endereço). O repositório agora apaga hosts removidos e grava verificação e principal.
- **Hospedagem:** porta `IDomainHosting` no Application; `VercelDomainHosting` no Infrastructure usa a REST API
  (`POST /v10/projects/{id}/domains`, `GET /v9/.../domains/{d}`, `POST .../verify`, `GET /v6/domains/{d}/config`,
  `DELETE /v9/.../domains/{d}`). "Pronto" = `verified` e não `misconfigured` (a Vercel emite o TLS sozinha). Registros
  mostrados: CNAME (subdomínio) ou A (apex) com o valor recomendado de rank 1, mais o TXT de posse quando a Vercel pede.
  409 ao adicionar: se o domínio já está no projeto, sucesso (repetição depois de falha); senão, "em uso em outro
  projeto". Domínio sumido do projeto é registrado de novo na verificação. Sem `Vercel:Token`/`Vercel:ProjectId`
  (desenvolvimento), domínio próprio é recusado com mensagem clara.
- **Ordem ao adicionar:** a Vercel vem antes do banco. Se ela recusar, nada é gravado; se o banco falhar depois, repetir
  funciona porque a Vercel aceita o domínio que já tem.
- **API (console, só administrador da plataforma):** `GET/POST /api/platform/tenants/{id}/domains`,
  `POST .../{host}/check`, `POST .../{host}/primary`, `DELETE .../{host}`. Remover limpa o cache de resolução: o host
  para de responder na hora. `GET /api/tenant` passou a devolver `primaryHost`; a listagem do console também.
- **Redirecionamento:** no `TenantBoundary`, não no `proxy` (a doc do Next 16 diz que o proxy não deve buscar dados).
  Host diferente do principal → `redirect` para `https://<principal><caminho>`. O caminho vem do `proxy` no cabeçalho
  `x-request-path`; como o navegador pode forjá-lo, só caminho local é aceito (`/x`, nunca `//outro`), e o destino é
  sempre o host principal. Como o boundary está dentro de `<Suspense>`, o redirecionamento é feito pelo Next no cliente
  (não é um 308 HTTP); serve ao usuário, mas não é redirecionamento "de SEO". Sessão é por host, então isso também
  evita dois logins.
- **Provisionamento (016):** o texto de ajuda passou a pedir o subdomínio da plataforma; o domínio próprio entra depois,
  em "Domínios", para passar pela Vercel e pela verificação.
- **Frontend:** botão "Domínios" em cada cliente do console abre o diálogo com a lista (selos com ícone e texto:
  Principal, No ar, Aguardando DNS), formulário de domínio novo, registros DNS com botão de copiar, e ações Verificar
  DNS, Tornar principal e Remover (com confirmação na própria linha). O atalho "Marca" abre no host principal.
- **Testado:** `dotnet test` com 268 verdes (Domain 119, Application 6, Api 143). Novos: domínio (6), fluxo no console
  com hospedagem simulada (5: verificado vira principal e `/api/tenant` dos dois hosts devolve o principal; remover
  desregistra e o host para de resolver na hora; domínio de outro cliente dá 409; recusa da Vercel não grava nada;
  administrador do cliente não gerencia domínios) e adaptador da Vercel contra API simulada (8). Frontend: `lint`,
  `typecheck` e `build` verdes. **Não testado:** tela no navegador (o login local usa o Supabase Auth real e o console
  exige administrador da plataforma) e o critério de aceite com domínio real.
- **Pendente para concluir:** criar o token da Vercel e definir `Vercel__Token` (segredo) e `Vercel__ProjectId`/
  `Vercel__TeamId` no Fly; apontar um domínio de teste por CNAME e conferir HTTPS e marca.
- **2026-12-21:** `0026` aplicada no Supabase (os 3 hosts existentes ficaram verificados e principais) e código
  enviado para produção. A tarefa fica em `doing/` até o teste ponta a ponta com domínio real.
- **Conclusão (2026-12-21):** encerrada a pedido do usuário com o código em produção. Fica em aberto o teste ponta a
  ponta com domínio real (token da Vercel no Fly e um DNS de teste); o item correspondente segue desmarcado.

## Resumo

Cliente pode ter domínio próprio: o administrador da plataforma cadastra o domínio no console, a API registra na Vercel
(TLS automático), mostra os registros DNS e verifica; o domínio verificado pode virar o endereço principal, e os outros
hosts redirecionam para ele. Falta só a validação com um domínio real.
