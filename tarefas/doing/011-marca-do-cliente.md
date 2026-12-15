# 011 · Marca do cliente (paleta, tipografia, logo, favicon, imagem de login)

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.2 |
| Depende de | 010 |
| Ref. Azulia | Guia 08 (mecanismo de marca por tenant) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | — |

## Objetivo

Cada cliente tem identidade própria guardada como dado, editável pelo administrador.

## O que fazer

- [ ] Migration `tenant_branding`: nome do produto, paleta (tokens), tipografia (fonte da allowlist), logo, favicon, imagem de login
- [ ] Upload de imagens em storage com validação de tipo e tamanho
- [ ] Endpoint público (sem login) que devolve a marca do tenant do host
- [ ] Tela de edição da marca para administrador da plataforma e do cliente, com pré-visualização
- [ ] Marca padrão neutra usada quando o cliente não definiu a sua

## Critérios de aceite

- Trocar a cor primária de um cliente muda só as telas daquele cliente
- Contraste mínimo validado ao salvar a paleta (texto sobre primária)

## Pontos em aberto

- Identidade visual do produto-base ainda não definida (não inventar)

## Notas de execução

_Preencher durante a execução._
