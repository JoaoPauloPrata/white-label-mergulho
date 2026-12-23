# 131 · Verificação de desempenho

| Campo | Valor |
|---|---|
| Área | Qualidade |
| Escopo | Orçamento §2.1 |
| Depende de | 045, 060, 100 |
| Ref. Azulia | Guia 07 (15 práticas); pendências DES-* do Azulia |
| Branch | `feat/131-performance-review` |
| Início | 2026-12-23 |
| Conclusão | 2026-12-23 |

## Objetivo

Garantir que as práticas de desempenho foram seguidas antes da entrega.

## O que fazer

- [x] Paginação em todas as listagens
- [x] Busca com índice de texto
- [x] Sem N+1 nas telas de lista e no painel
- [x] Bundle: bibliotecas pesadas (gráficos, mapa, PDF, planilha) carregadas sob demanda
- [x] Carga de teste com volume de um cliente grande (ex.: 20 escolas, 5.000 alunos)

## Critérios de aceite

- Telas principais respondem em menos de 1 s com o volume de teste

## Pontos em aberto

Nenhum.

## Notas de execução

Relatório (2026-12-23):

- **Carga:** `tests/AzuliaWhiteLabel.Api.Tests/Performance/LoadTests.cs` monta um cliente com 20 escolas, 5.000
  alunos, 300 turmas (2 aulas por semana), um semestre de aulas com chamada (15.600 aulas, 260.000 presenças),
  3.034 avaliações no período ativo e 800 posts, e mede 14 telas pela API (mediana de 5 chamadas aquecidas, Postgres
  local em container). Todas bem abaixo de 1 s:

  | Tela | Mediana |
  |---|---|
  | Alunos (gestor / professor / busca) | 8 / 8 / 9 ms |
  | Perfil e histórico do aluno | 10 / 5 ms |
  | Turmas | 5 ms |
  | Agenda da semana (gestor / professor) | 10 / 6 ms |
  | Chamada | 8 ms |
  | Relatório de frequência (semestre) | 67 ms |
  | Avaliações do período | 11 ms |
  | Painel da escola / da rede | 34 / 23 ms |
  | Mural | 5 ms |

  Fica fora do CI (`--filter "Category!=Load"` no `deploy-api.yml`): tempo em runner compartilhado é ruído. Rodar
  com `dotnet test --filter Category=Load`. Em produção soma-se a latência Fly (sjc) → Supabase (us-west-2) por
  consulta; com a margem medida (a pior tela usa 7% do orçamento), isso não ameaça o critério.
- **Paginação:** alunos é a única lista que cresce sem teto natural e já é paginada no servidor (`limit/offset`,
  25 por página). As outras têm teto pelo próprio escopo: notificações e execuções de integração com `limit`,
  mural por mês, convites só pendentes, avaliações e relatório presos a escola e período, turmas, equipe e níveis
  pequenos por natureza.
- **Busca:** a busca de alunos e de avaliações usa `ilike` depois do filtro pelo índice `(tenant_id, school_id, ...)`,
  então varre só os alunos da escola (9 ms com 250; algumas centenas de microssegundos por mil linhas). Um índice
  trigram (`pg_trgm`) só compensaria com dezenas de milhares de alunos numa escola: não foi criado, para não
  pôr extensão e migration sem ganho medido. A busca de conteúdo é por cliente e com poucos registros.
- **N+1:** varredura de laços com acesso ao banco no Application e no Infrastructure. Só há laços curtos e de
  tamanho fixo (três turmas de espera ao criar escola, matrículas de um aluno, escolas de um convite, tipos de alerta).
  Telas de lista e painel são uma consulta (ou um `QueryMultiple`) cada; importação e sincronização gravam em lote.
  Corrigido: a agenda da semana trazia os horários de todas as escolas do cliente (`class_schedules` só por
  `tenant_id`); agora filtra pela escola.
- **Bundle:** o frontend não tem biblioteca pesada: PDF e planilha são gerados na API, os gráficos do painel são
  CSS, não há mapa (tarefa 105 fora do escopo). Nada a carregar sob demanda.
