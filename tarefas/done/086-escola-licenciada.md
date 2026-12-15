# 086 · Escola licenciada e papel licenciado

| Campo | Valor |
|---|---|
| Área | Conteúdo para famílias |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 085, 021 |
| Ref. Azulia | Guia 02 §1 e §5 (redirecionamento do licenciado); guardioes-do-reino (criar licenciado); FUNC-07 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Parceiros licenciados acessam só o conteúdo para famílias.

## O que fazer

- [x] Tipo de escola "licenciada" e papel licenciado
- [x] Criação do licenciado pelo administrador do cliente (032)
- [x] Login do licenciado leva direto ao conteúdo para famílias; demais módulos recusados na API

## Critérios de aceite

- Licenciado chamando qualquer outro endpoint recebe recusa

## Pontos em aberto

Nenhum.

## Notas de execução

- Tipo de escola `licensed` e papel `licensee` já existiam (021/032); convite do licenciado pelo administrador.
- Licenciado só tem `ViewFamilyContent`; o `AccessMiddleware` recusa os demais endpoints (teste: `/api/students` e
  `/api/content/library` dão 403). A home redireciona o licenciado para `/family-content`.
