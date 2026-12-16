# 049 · Importação de alunos por planilha com prévia

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas) |
| Depende de | 043, 042 |
| Ref. Azulia | `azulia:src/lib/students-bulk.functions.ts`; `azulia:src/components/reino/PactoReconcilePreview.tsx`; guia 03 §3.3 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Importar alunos em massa a partir do modelo próprio, com simulação antes de aplicar.

## O que fazer

- [x] Aceitar `.xlsx`, `.xls` e `.csv`; modelo próprio para download
- [x] Detecção do formato e validação linha a linha com erros legíveis
- [x] Prévia (dry-run) que classifica cada linha: criar / sem mudança / ignorar (com motivo)
- [x] Aplicação em lote e transacional (sem gravação linha a linha: DES-04)
- [x] Processamento no servidor, fora da thread da tela (DES-31)
- [x] Notificação "alunos importados" (110)

## Critérios de aceite

- Planilha com 1.000 linhas importa sem truncar e sem duplicar
- Aplicar a mesma planilha duas vezes não cria alunos repetidos

## Pontos em aberto

- Formatos aceitos além do modelo próprio (000)

## Notas de execução

- `/students/import` (quem gerencia alunos): modelo .xlsx para baixar, envio de .xlsx ou .csv (; ou , detectado), até
  5 MB e 5.000 linhas. Títulos de coluna sem diferença de acento/maiúscula.
- Prévia sempre antes: cada linha vira criar / sem mudança / ignorar (com motivo). Duplicidade = mesmo nome e mesma data
  de nascimento na escola; sem turma vai para "aguardando distribuição"; nível do aluno = nível da turma.
- Aplicação transacional em lote: um `insert ... select from unnest(...)` para alunos e outro para matrículas (DES-04).
- Notificação `studentsImported` para gestão e coordenação.
- **Decisões:** `.xls` (formato antigo) não é aceito, a mensagem pede para salvar como .xlsx; o processamento é no
  servidor dentro da requisição (1.000 linhas em ~1 s no teste), sem fila: anotado para rever se vierem planilhas muito
  maiores (DES-31).
- Teste: 1.000 linhas + 4 inválidas; prévia não grava; aplicar duas vezes deixa 1.000 alunos e 1.000 matrículas.
