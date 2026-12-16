# 041 · Turmas

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas); público e local: Além do orçamento (decisão 2026-12-05) |
| Depende de | 020, 040 |
| Ref. Azulia | `azulia:src/routes/_app.pequenos-azulianos.turmas.tsx`; guia 03 §3.3; `azulia:AGENTS.md` §3 e §4.8 (turma sem nível) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Cadastro de turmas com grade semanal, sem nível na turma (o nível é só do aluno).

## O que fazer

- [x] Migration `class_groups`: nome, professor responsável, capacidade, local (antes "raia"), público, ativa
- [x] Migration `class_schedules`: dia da semana 1–7 (domingo = 7), início e fim como hora de parede
- [x] Coordenadores designados por turma
- [x] Criar, editar e desativar turma: gestor e coordenador; professor não (FUNC-11)
- [x] Indicador de ocupação (matrículas ativas × capacidade)
- [x] Selo de atenção especial no card quando houver aluno sinalizado (048)

## Critérios de aceite

- Coordenador salva turma sem perder as designações de coordenadores (bug do Azulia no FUNC-11)
- Horário gravado e lido sem deslocamento de fuso

## Pontos em aberto

- Segmentos de público configuráveis por cliente (000)

## Notas de execução

- `class_groups`, `class_schedules` (dia ISO 1–7, domingo = 7, `time` sem fuso) e `class_group_coordinators`.
  Salvar a turma grava horários e coordenadores juntos (FUNC-11); teste confere coordenadores e 08:00 preservados.
- Professor não cria/edita (matriz: `ManageClasses`); coordenador edita as turmas que vê. Visibilidade por papel em SQL
  (`ClassScopeSql`): professor vê as que dá aula; coordenador as que supervisiona, ou todas com "vê todas as turmas".
- Ocupação (matrículas ativas × capacidade) e selo de atenção especial no card. Local é texto livre (até 60).
- Tela: aba Turmas em `/students?tab=classes`.
