# 153 · MCP: login por OAuth

| Campo | Valor |
|---|---|
| Área | Integração com assistentes de IA (MCP) |
| Escopo | Além do orçamento (pedido do usuário 2026-12-16) |
| Depende de | 151 |
| Ref. Azulia | — |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Conectar o MCP pelo navegador (OAuth 2.1, como os conectores oficiais), para funcionar nos conectores do
claude.ai web, onde não dá para colar um token.

## O que fazer

- [ ] Avaliar o servidor OAuth do Supabase Auth versus um próprio
- [ ] Metadados de recurso protegido (RFC 9728) e descoberta pelo cliente MCP
- [ ] Tela de consentimento no host do cliente

## Critérios de aceite

- O conector é adicionado no claude.ai com a URL do cliente e o login pelo navegador

## Pontos em aberto

Nenhum.

## Notas de execução
