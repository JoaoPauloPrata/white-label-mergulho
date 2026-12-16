# 151 · MCP da plataforma: base, token pessoal e marca

| Campo | Valor |
|---|---|
| Área | Integração com assistentes de IA (MCP) |
| Escopo | Além do orçamento (pedido do usuário 2026-12-16) |
| Depende de | 005, 011, 021 |
| Ref. Azulia | — |
| Branch | `feat/151-mcp` |
| Início | 2026-12-16 |
| Conclusão | 2026-12-16 |

## Objetivo

Um servidor MCP remoto, dentro da API, para que um assistente (Claude Code, Claude Desktop) faça pelo usuário o
que ele faz pela interface, com as mesmas permissões. Fase 1: base, autenticação por token pessoal e as
personalizações da marca.

## O que fazer

- [x] Token pessoal de acesso: criar (mostrado uma vez), listar e revogar; só o hash fica no banco
- [x] Esquema de autenticação por token pessoal, preso ao cliente (host) em que foi criado
- [x] Endpoint MCP (Streamable HTTP, sem estado) em `/api/mcp` no host do cliente
- [x] Tools chamam os endpoints da própria API com a identidade do usuário (mesma autorização da interface)
- [x] Tools de marca: consultar, identidade e cores, nomes dos módulos, vocabulário, enviar/remover imagens
- [x] Tools genéricas para o restante: listar as operações da API e chamar uma operação
- [x] Tela para o usuário gerar e revogar tokens, com instrução de configuração do cliente MCP
- [x] Testes de API (token, isolamento entre clientes, tools de marca)

## Critérios de aceite

- Token de um cliente não funciona no host de outro; token revogado ou vencido é recusado
- O MCP não permite nada que o usuário não poderia fazer pela interface
- Alterar uma cor pelo MCP não apaga nomes de módulos nem vocabulário já configurados
- Conectado no Claude Code, é possível mudar a marca da Escola Demo pelo chat

## Pontos em aberto

- OAuth (para conectores do claude.ai web): tarefa 153.
- Tools tipadas para os demais módulos: tarefa 152.

## Notas de execução

- Arquitetura: as tools não chamam o Mediator; chamam os endpoints HTTP da própria API por loopback
  (`Mcp/ApiLoopback.cs`), com o mesmo `Authorization` e o host do cliente. Assim valem a mesma autenticação,
  resolução de tenant, políticas de acesso (papel, escola, permissão, escola pausada), validação e mensagens da
  interface, sem duplicar regra. Em produção o loopback vai para `127.0.0.1:8080` (ou `Mcp:LoopbackUrl`).
- MCP: SDK oficial `ModelContextProtocol.AspNetCore` 2.4.1, Streamable HTTP sem estado em `/api/mcp`, com a
  política de membro do tenant. Chega pelo host do cliente via o rewrite `/api/*` do Next.
- Token pessoal (`azwl_` + 256 bits): só o SHA-256 no banco (migration `0024_create_personal_access_tokens`),
  validade de 7, 30, 90 ou 365 dias, até 10 ativos por usuário, último uso registrado a cada 5 min. Esquema de
  autenticação próprio escolhido pelo prefixo do bearer; claim `tenant_id` conferida em `TenantMemberHandler`
  (token de um cliente não vale em outro). Tokens só são geridos com sessão (endpoint filter), e `call_api` não
  alcança `/api/me/tokens` nem `/api/mcp`.
- Tools: `get_my_context`, `get_branding`, `update_brand_identity`, `set_module_labels`, `set_terms`,
  `upload_brand_asset` (URL https ou base64; download com bloqueio de IP privado/loopback/link-local na conexão,
  contra SSRF), `remove_brand_asset`, `list_api_operations` (catálogo lido do ApiExplorer: rotas, query, corpo e
  acesso) e `call_api`. As tools de marca leem a marca e regravam tudo, porque o PUT trata campo ausente como
  "volta ao padrão".
- Tela: seção "Assistentes de IA (MCP)" em Minha conta (`app/account/mcp-tokens.tsx`), com o comando do
  Claude Code e o JSON para outros clientes.
- Correção paralela: `NpgsqlDataSource` passou a ser criado pelo contêiner (antes era instância e nunca era
  descartado); com mais testes de API o Postgres de teste estourava o limite de conexões.
- Testado: suíte completa (245 testes; 9 novos de MCP/token) e ponta a ponta local (Next → `/api/mcp` → loopback
  no Kestrel → Postgres) com cada tool, inclusive o bloqueio de SSRF e de `/api/me/tokens`.
- Migration 0024 aplicada no Supabase em 2026-12-16 (tabela com acesso da API, RLS e FK para `auth.users`).
- Em produção (merge `31391c6`): `/api/mcp` recusa sem token ou com token inválido (401). Testado pelo usuário no
  Claude Code, mudando a marca da Escola Demo pelo chat.

