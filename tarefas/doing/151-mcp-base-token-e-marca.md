# 151 · MCP da plataforma: base, token pessoal e marca

| Campo | Valor |
|---|---|
| Área | Integração com assistentes de IA (MCP) |
| Escopo | Além do orçamento (pedido do usuário 2026-12-16) |
| Depende de | 005, 011, 021 |
| Ref. Azulia | — |
| Branch | `feat/151-mcp` |
| Início | 2026-12-16 |
| Conclusão | — |

## Objetivo

Um servidor MCP remoto, dentro da API, para que um assistente (Claude Code, Claude Desktop) faça pelo usuário o
que ele faz pela interface, com as mesmas permissões. Fase 1: base, autenticação por token pessoal e as
personalizações da marca.

## O que fazer

- [ ] Token pessoal de acesso: criar (mostrado uma vez), listar e revogar; só o hash fica no banco
- [ ] Esquema de autenticação por token pessoal, preso ao cliente (host) em que foi criado
- [ ] Endpoint MCP (Streamable HTTP, sem estado) em `/api/mcp` no host do cliente
- [ ] Tools chamam os endpoints da própria API com a identidade do usuário (mesma autorização da interface)
- [ ] Tools de marca: consultar, identidade e cores, nomes dos módulos, vocabulário, enviar/remover imagens
- [ ] Tools genéricas para o restante: listar as operações da API e chamar uma operação
- [ ] Tela para o usuário gerar e revogar tokens, com instrução de configuração do cliente MCP
- [ ] Testes de API (token, isolamento entre clientes, tools de marca)

## Critérios de aceite

- Token de um cliente não funciona no host de outro; token revogado ou vencido é recusado
- O MCP não permite nada que o usuário não poderia fazer pela interface
- Alterar uma cor pelo MCP não apaga nomes de módulos nem vocabulário já configurados
- Conectado no Claude Code, é possível mudar a marca da Escola Demo pelo chat

## Pontos em aberto

- OAuth (para conectores do claude.ai web): tarefa 153.
- Tools tipadas para os demais módulos: tarefa 152.

## Notas de execução
