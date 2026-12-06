# 049 · Importação de alunos por planilha com prévia

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Alunos e turmas) |
| Depende de | 043, 042 |
| Ref. Azulia | `azulia:src/lib/students-bulk.functions.ts`; `azulia:src/components/reino/PactoReconcilePreview.tsx`; guia 03 §3.3 |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Importar alunos em massa a partir do modelo próprio, com simulação antes de aplicar.

## O que fazer

- [ ] Aceitar `.xlsx`, `.xls` e `.csv`; modelo próprio para download
- [ ] Detecção do formato e validação linha a linha com erros legíveis
- [ ] Prévia (dry-run) que classifica cada linha: criar / sem mudança / ignorar (com motivo)
- [ ] Aplicação em lote e transacional (sem gravação linha a linha: DES-04)
- [ ] Processamento no servidor, fora da thread da tela (DES-31)
- [ ] Notificação "alunos importados" (110)

## Critérios de aceite

- Planilha com 1.000 linhas importa sem truncar e sem duplicar
- Aplicar a mesma planilha duas vezes não cria alunos repetidos

## Pontos em aberto

- Formatos aceitos além do modelo próprio (000)

## Notas de execução

_Preencher durante a execução._
