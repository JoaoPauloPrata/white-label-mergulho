# 014 · Domínio próprio do cliente (CNAME)

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.4 |
| Depende de | 010 |
| Ref. Azulia | Guia 09 §3.3 |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Além do subdomínio da plataforma, o cliente aponta um domínio próprio por CNAME.

## O que fazer

- [ ] Cadastro de domínio próprio pelo administrador da plataforma
- [ ] Instruções de CNAME exibidas ao cadastrar; verificação de DNS
- [ ] Registro do domínio na Vercel (TLS automático) e em `tenant_hosts` (CORS não é necessário: o navegador chama `/api` na própria origem, ver 010)
- [ ] Redirecionamento do subdomínio para o domínio próprio, se configurado

## Critérios de aceite

- Um domínio de teste com CNAME abre a plataforma com a marca certa e HTTPS válido

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
