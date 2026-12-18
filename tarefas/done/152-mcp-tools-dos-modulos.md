# 152 · MCP: tools tipadas de leitura dos módulos

| Campo | Valor |
|---|---|
| Área | Integração com assistentes de IA (MCP) |
| Escopo | Além do orçamento (pedido do usuário 2026-12-16) |
| Depende de | 151 |
| Ref. Azulia | — |
| Branch | `feat/152-mcp-read-tools` |
| Início | 2026-12-18 |
| Conclusão | 2026-12-18 |

## Objetivo

Além das tools genéricas da 151, tools de leitura com nome e parâmetros próprios para cada módulo, para o assistente
responder de primeira perguntas como "quantos alunos temos", "como está a frequência da turma X" ou "quem está
faltando": painel, escolas, alunos e turmas, agenda e chamada, avaliações, equipe, mural, biblioteca e notificações.
As tools de escrita tipadas ficaram para a tarefa 154.

## O que fazer

- [x] Tools de leitura por módulo, marcadas como somente leitura (`readOnlyHint`)
- [x] Escola implícita quando o usuário tem uma só; com várias, o erro lista as escolas para o assistente escolher
- [x] Instruções do servidor MCP apontando para as tools tipadas
- [x] Testes de API pelas tools: dados, escopo do professor, admin com várias escolas, anotação de leitura

## Critérios de aceite

- O usuário pergunta número de alunos, frequência e dados de turmas pelo chat e a resposta vem de uma tool tipada
- As tools não mostram nada que o usuário não veria na interface (professor só vê as próprias turmas)

## Pontos em aberto

Nenhum.

## Notas de execução

- Tools (todas `ReadOnly`, pelo loopback da 151, então valem as mesmas políticas da interface):
  - `AcademicTools`: `list_students` (o `total` responde "quantos alunos"; status active/inactive/all),
    `get_student` (perfil, histórico, notas e, se o usuário puder ver, avaliações), `list_classes`, `get_class`
    (turma + alunos matriculados), `list_levels`.
  - `ScheduleTools`: `get_week_schedule`, `get_attendance_report` (por turma e por aluno, com faltas seguidas),
    `get_attendance_sheet`.
  - `OverviewTools`: `get_school_dashboard`, `get_network_dashboard`, `list_schools`, `list_evaluation_periods`,
    `list_evaluations`, `get_evaluation`, `list_team`, `list_wall_posts`, `list_library`, `list_notifications`.
- `schoolId` é opcional: sem ele, usa a única escola do usuário (`/api/me/schools`). Períodos sem data usam os
  últimos 30 dias até hoje no horário de Brasília.
- Testes: `McpReadToolsTests` (4 testes); helpers de JSON-RPC extraídos para `McpTestClient`. Suíte completa: 249.

