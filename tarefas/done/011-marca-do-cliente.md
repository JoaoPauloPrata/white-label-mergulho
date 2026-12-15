# 011 · Marca do cliente (paleta, tipografia, logo, favicon, imagem de login)

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.2 |
| Depende de | 010 |
| Ref. Azulia | Guia 08 (mecanismo de marca por tenant) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Cada cliente tem identidade própria guardada como dado, editável pelo administrador.

## O que fazer

- [x] Migration `tenant_branding`: nome do produto, paleta (tokens), tipografia (fonte da allowlist), logo, favicon, imagem de login
- [x] Upload de imagens em storage com validação de tipo e tamanho
- [x] Endpoint público (sem login) que devolve a marca do tenant do host
- [x] Tela de edição da marca para administrador da plataforma e do cliente, com pré-visualização
- [x] Marca padrão neutra usada quando o cliente não definiu a sua

## Critérios de aceite

- Trocar a cor primária de um cliente muda só as telas daquele cliente
- Contraste mínimo validado ao salvar a paleta (texto sobre primária)

## Pontos em aberto

- Identidade visual do produto-base ainda não definida (não inventar)

## Notas de execução

- Agregado `TenantBranding` (1:1 com o tenant, separado do `Tenant` para a resolução por host continuar leve;
  o guia 08 sugeria value object do `Tenant`). Migration `0006_create_tenant_branding` (**não aplicada no Supabase**).
- Contraste: com texto branco ou preto, toda cor atinge 4,5:1 com um dos dois, então essa regra sozinha nunca
  recusa. Acrescentada a que protege de fato: primária com 3:1 contra o fundo branco (WCAG 1.4.11). O texto sobre
  a primária/destaque é derivado e gravado no salvamento.
- Fontes: lista fechada só com `system` até a identidade do produto definir a lista (guia 08 §7). Tokens de estado
  fixos do produto. Modo escuro fora (Sonner fixado em claro).
- Imagens: `IFileStorage` como plugin (disco local em dev/testes; bucket **privado** do Supabase Storage em
  produção, servido pela API em `/api/tenant/assets/{asset}?v=versão`). Tipo detectado pelo conteúdo (PNG, JPEG,
  WebP; ICO só no favicon); SVG recusado (pode carregar script). 2 MB (login: 5 MB).
- Edição só para administrador do cliente/plataforma (`/branding`), com pré-visualização.
- Pendências do usuário: criar o bucket privado `tenant-files` e configurar `Storage__Provider=Supabase`,
  `Storage__SupabaseUrl`, `Storage__ServiceKey` na API de produção.
- **Resumo:** API `PUT /api/tenant/branding`, `PUT|DELETE /api/tenant/branding/assets/{asset}`, marca em
  `GET /api/tenant`; tela `/branding`; testes de domínio e integração (isolamento entre tenants, contraste, upload).
