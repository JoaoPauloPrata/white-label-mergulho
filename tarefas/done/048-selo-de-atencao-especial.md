# 048 · Selo de atenção especial (aluno neurodivergente)

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 046, 041 |
| Ref. Azulia | `azulia:AGENTS.md` §4.8; `azulia:supabase/migrations/20260928000000_aluno_neurodivergente.sql`; `azulia:src/components/reino/SelosNeurodivergencia.tsx` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Sinalizar alunos que exigem atenção maior, visível a quem está na aula.

## O que fazer

- [x] Campo booleano no aluno (nasce falso) + índice parcial por escola
- [x] Toggle Sim/Não na ficha (gestor/coordenador alteram; professor só vê)
- [x] Selo no card da turma quando houver ao menos um aluno sinalizado (agenda, turmas, navegação)
- [x] Ícone na frente do nome nas listas de alunos da turma e na chamada
- [x] Ícone neutro do produto (o personagem Speck é identidade Azulia e não entra)

## Critérios de aceite

- Selo legível no tamanho do card da agenda
- Professor vê o selo mesmo sem ver dados privados do aluno

## Pontos em aberto

Nenhum.

## Notas de execução

- Campo `special_attention` (nasce falso), índice parcial por escola (migration `0010`), marcado no cadastro/edição do
  aluno (gestão; professor só vê). Ícone neutro (lucide `HeartHandshake`) no card da turma, na lista e na ficha; o
  professor vê o selo sem ver dados privados. Na chamada (061) e na agenda (060) entra com essas telas.
