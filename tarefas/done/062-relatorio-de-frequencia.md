# 062 · Relatório de frequência e faltas consecutivas

| Campo | Valor |
|---|---|
| Área | Agenda |
| Escopo | Orçamento §2.6 (Agenda e chamada) |
| Depende de | 061 |
| Ref. Azulia | Maré do Dia (Presenças, Ausências, Consec.); guia 03 §3.4 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Relatório semanal/mensal de frequência com alerta de faltas consecutivas.

## O que fazer

- [x] Frequência por turma e por aluno, semanal e mensal
- [x] Indicador visual (semáforo) por faixa de presença
- [x] Contagem de faltas consecutivas com alerta
- [x] Exportação em PDF
- [x] Disparo das notificações de baixa frequência e sequência de faltas (111)

## Critérios de aceite

- Números batem com as chamadas registradas no período, incluindo as da catraca

## Pontos em aberto

Nenhum.

## Notas de execução

- `GET /api/reports/attendance?from&to&classGroupId`: por turma (aulas, taxa) e por aluno (aulas, presenças, faltas,
  taxa, faltas seguidas até a última aula do período), no escopo do papel. Teste confere os números com as chamadas.
- Tela `/schedule/report` com semáforo (≥ 80% boa, 60–79% atenção, < 60% baixa; rótulo junto da cor) e alerta a
  partir de 3 faltas seguidas. Faixas decididas por mim (registradas no doc de revisão).
- **Falta:** exportação em PDF (usa o mecanismo de PDF da 019) e disparo das notificações (111).
- PDF: `GET /api/reports/attendance.pdf` pelo modelo do cliente (019); botão "Exportar PDF" na tela. Notificações de
  faltas seguidas e frequência baixa pelo job da 111. Concluída.
