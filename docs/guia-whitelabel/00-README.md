# Guia de construção — White Label baseado no Reino de Azulia

> **Status no AzuliaWhiteLabel (2026-12-03):** guia trazido de
> `REINO_DE_AZULIA/guia-whitelabel/` e **em revisão** para as regras deste repositório (backend .NET
> com Clean Architecture + Dapper, frontend Next.js, sem Edge Functions nem server functions do
> Supabase, produto para escolas e operadoras de mergulho). Até ser revisado, cada documento descreve
> a plataforma Azulia (TanStack Start + Supabase) e os caminhos citados apontam para aquele workspace.
>
> | Documento | Situação |
> |---|---|
> | 08 | Adaptado: só o mecanismo de marca por tenant, sem identidade visual definida |
> | 00–07, 09–11 | A revisar |
>
> O código de integração citado no doc 05 (Pacto, EVO, Tecnofit, Next Fit) está congelado como
> referência em [`reference/`](../../reference/README.md).

Este é o guia de referência para desenhar e construir uma **versão white label** (multi-marca,
multi-cliente-de-negócio) da plataforma atual, o **Reino de Azulia** — um SaaS de gestão de escolas de
natação (Supabase + TanStack Start, gerado inicialmente pela Lovable).

## De onde este guia vem

Todo o conteúdo foi extraído e sintetizado de duas fontes dentro deste mesmo repositório de trabalho:

1. **O código-fonte da plataforma**, em `REINO_DE_AZULIA/codigo-fonte/plataformaazulia/` — rotas, schema
   de banco, migrations, regras de negócio, integrações.
2. **A auditoria já realizada da plataforma**, em `REINO_DE_AZULIA/analise/` — que mapeou por escrito
   (com introspecção real do banco de produção via MCP do Supabase) o inventário de tabelas/papéis/fluxos,
   a matriz de acesso por papel, os 30+ achados de funcionamento, os 13 achados de segurança (vários
   confirmados dinamicamente) e os 25 achados de desempenho, além das decisões de produto já tomadas pelo
   dono da plataforma.

Nenhuma informação aqui é especulativa: cada afirmação é rastreável a um arquivo do código, uma
consulta ao schema, ou um documento da auditoria. Onde uma lacuna exigiu confirmação futura, isso está
marcado explicitamente no texto.

## Como usar este guia

**Se você vai desenhar a arquitetura do white label**, comece por `09-multi-tenancy-e-whitelabel-gaps.md`
(a decisão central) e depois `11-roadmap-de-construcao.md` (a sequência de fases).

**Se você vai construir uma feature específica**, vá direto ao documento de domínio (`03`, `04`, `05`) e
confira as lições de segurança/desempenho relacionadas antes de implementar.

**Se você vai herdar/fazer fork do código atual**, leia `01`, `06` e `07` primeiro — eles listam
exatamente o que preservar e o que corrigir antes de multiplicar por mais clientes.

## Índice

| # | Documento | Conteúdo |
|---|---|---|
| 01 | [Visão geral e stack técnica](01-visao-geral-e-stack.md) | O que é o produto, stack completa, por que cada peça importa para o white label |
| 02 | [Papéis e permissões](02-papeis-e-permissoes.md) | Os 5 papéis, matriz de acesso por tela, fluxos de autenticação/convite, onde a autorização é (e não é) real |
| 03 | [Módulos e funcionalidades](03-modulos-e-funcionalidades.md) | Catálogo completo de telas e funcionalidades, módulo por módulo |
| 04 | [Modelo de dados](04-modelo-de-dados.md) | As 45+ tabelas, relacionamentos, constraints de negócio, funções RPC, buckets de Storage |
| 05 | [Integrações externas](05-integracoes-externas.md) | Padrão de integração multi-tenant com ERP externo (Pacto), geocoding, o que falta para um white label completo |
| 06 | [Lições de segurança](06-seguranca-licoes-aprendidas.md) | 10 regras derivadas de incidentes reais + 2 armadilhas específicas de Postgres/Supabase |
| 07 | [Lições de desempenho](07-desempenho-licoes-aprendidas.md) | 15 práticas a adotar desde o início, derivadas de gargalos medidos em produção |
| 08 | [Marca por tenant e design tokens](08-identidade-visual-design-tokens.md) | Mecanismo de controle da marca por tenant (sem definir identidade visual) |
| 09 | [Multi-tenancy e lacunas para white label](09-multi-tenancy-e-whitelabel-gaps.md) | **O documento central** — o que já existe vs. o que falta, com opções de arquitetura |
| 10 | [Infraestrutura e variáveis de ambiente](10-infraestrutura-e-variaveis-de-ambiente.md) | Deploy, segredos, cron jobs — inclui um achado de higiene de segredo encontrado ao montar este guia |
| 11 | [Roadmap de construção](11-roadmap-de-construcao.md) | Fases sugeridas, do fechamento de segurança até billing/self-service |

## Aviso importante encontrado durante o levantamento

Ao montar este guia (`10-infraestrutura-e-variaveis-de-ambiente.md`, seção 3), foi identificado que o
arquivo `.env` do código-fonte está **rastreado pelo Git** e a cópia de trabalho local tem uma chave de
`service_role` do Supabase preenchida (não commitada ainda, mas um `.gitignore` incompleto deixa isso a
um `git add` de distância de virar um vazamento real). Recomenda-se tratar isso **antes** de qualquer
outro trabalho no projeto, independente do white label — detalhe e correção sugerida no documento 10.
