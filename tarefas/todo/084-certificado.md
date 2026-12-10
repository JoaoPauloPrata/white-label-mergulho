# 084 · Certificado de conclusão

| Campo | Valor |
|---|---|
| Área | Biblioteca |
| Escopo | Orçamento §2.6 (Biblioteca e trilha de certificação) |
| Depende de | 083, 024, 019 |
| Ref. Azulia | `azulia:src/lib/certificate-pdf.ts`, `azulia:src/lib/certificates.functions.ts` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Emitir certificado em PDF ao concluir a trilha.

## O que fazer

- [ ] Certificado PDF com nome, CPF, carga horária, data e código único, a partir do modelo do cliente (019): padrão do produto ou personalizado, com a marca e o vocabulário (018) do cliente
- [ ] Emissão só no servidor, só com a trilha concluída
- [ ] Storage privado com link temporário; baixar de novo sem reemitir
- [ ] Notificação de certificado emitido
- [ ] Contagem de "professores certificados" disponível para o painel (102)

## Critérios de aceite

- Código do certificado é único
- Membro sem trilha concluída não obtém certificado pela API

## Pontos em aberto

- Página pública de verificação do certificado pelo código: avaliar

## Notas de execução

_Preencher durante a execução._
