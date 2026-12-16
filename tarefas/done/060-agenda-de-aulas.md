# 060 · Agenda de aulas e ocupação

| Campo | Valor |
|---|---|
| Área | Agenda |
| Escopo | Orçamento §2.6 (Agenda e chamada) |
| Depende de | 041, 044 |
| Ref. Azulia | `azulia:src/routes/_app.mare-do-dia.tsx` (Maré do Dia); guia 03 §3.4 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Agenda semanal e diária das turmas com ocupação e vagas.

## O que fazer

- [x] Grade semanal e diária em blocos de 30 minutos, navegação entre semanas
- [x] Filtro por período do dia e busca por turma ou professor
- [x] Mapa de ocupação: turmas cheias, com vagas, vagas em aberto, agregado por nível dos alunos
- [x] Painel lateral da turma: capacidade, vagas, horários, alunos matriculados (com nível e selo de atenção especial)
- [x] Escopo por papel (professor vê as próprias turmas; coordenador as supervisionadas)
- [x] Semana com piso de largura por coluna e rolagem horizontal no celular

## Critérios de aceite

- Aula às 19h aparece às 19h (sem deslocamento de fuso)
- Turmas de espera não aparecem na agenda

## Pontos em aberto

Nenhum.

## Notas de execução

- `GET /api/schedule?week=` devolve as turmas regulares ativas visíveis ao papel (professor: as suas; coordenador: as
  supervisionadas), com horários de parede, ocupação, alunos por nível e as aulas com chamada feita. Turmas de espera
  ficam fora (teste). Aula às 19h volta 19:00 (teste).
- Tela `/schedule`: semana e dia em blocos de 30 min, navegação entre semanas/dias, filtro por período do dia e busca
  por turma/professor, mapa de ocupação (cheias, com vagas, sem limite e por nível), painel lateral da turma (capacidade,
  vagas, horários, alunos com nível e selo de atenção especial) e atalho para a chamada. Coluna com largura mínima e
  rolagem horizontal no celular.
- Datas da agenda calculadas como data de calendário (sem fuso).
