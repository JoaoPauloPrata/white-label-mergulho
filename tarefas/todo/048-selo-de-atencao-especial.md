# 048 · Selo de atenção especial (aluno neurodivergente)

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 046, 041 |
| Ref. Azulia | `azulia:AGENTS.md` §4.8; `azulia:supabase/migrations/20260928000000_aluno_neurodivergente.sql`; `azulia:src/components/reino/SelosNeurodivergencia.tsx` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Sinalizar alunos que exigem atenção maior, visível a quem está na aula.

## O que fazer

- [ ] Campo booleano no aluno (nasce falso) + índice parcial por escola
- [ ] Toggle Sim/Não na ficha (gestor/coordenador alteram; professor só vê)
- [ ] Selo no card da turma quando houver ao menos um aluno sinalizado (agenda, turmas, navegação)
- [ ] Ícone na frente do nome nas listas de alunos da turma e na chamada
- [ ] Ícone neutro do produto (o personagem Speck é identidade Azulia e não entra)

## Critérios de aceite

- Selo legível no tamanho do card da agenda
- Professor vê o selo mesmo sem ver dados privados do aluno

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
