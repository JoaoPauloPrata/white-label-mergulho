# 041 · Turmas

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas); público e local: Além do orçamento (decisão 2026-12-05) |
| Depende de | 020, 040 |
| Ref. Azulia | `azulia:src/routes/_app.pequenos-azulianos.turmas.tsx`; guia 03 §3.3; `azulia:AGENTS.md` §3 e §4.8 (turma sem nível) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Cadastro de turmas com grade semanal, sem nível na turma (o nível é só do aluno).

## O que fazer

- [ ] Migration `class_groups`: nome, professor responsável, capacidade, local (antes "raia"), público, ativa
- [ ] Migration `class_schedules`: dia da semana 1–7 (domingo = 7), início e fim como hora de parede
- [ ] Coordenadores designados por turma
- [ ] Criar, editar e desativar turma: gestor e coordenador; professor não (FUNC-11)
- [ ] Indicador de ocupação (matrículas ativas × capacidade)
- [ ] Selo de atenção especial no card quando houver aluno sinalizado (048)

## Critérios de aceite

- Coordenador salva turma sem perder as designações de coordenadores (bug do Azulia no FUNC-11)
- Horário gravado e lido sem deslocamento de fuso

## Pontos em aberto

- Segmentos de público configuráveis por cliente (000)

## Notas de execução

_Preencher durante a execução._
