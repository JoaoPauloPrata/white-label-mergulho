# 084 · Certificado de conclusão

| Campo | Valor |
|---|---|
| Área | Biblioteca |
| Escopo | Orçamento §2.6 (Biblioteca e trilha de certificação) |
| Depende de | 083, 024, 019 |
| Ref. Azulia | `azulia:src/lib/certificate-pdf.ts`, `azulia:src/lib/certificates.functions.ts` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Emitir certificado em PDF ao concluir a trilha.

## O que fazer

- [x] Certificado PDF com nome, CPF, carga horária, data e código único, a partir do modelo do cliente (019): padrão do produto ou personalizado, com a marca e o vocabulário (018) do cliente
- [x] Emissão só no servidor, só com a trilha concluída
- [x] Storage privado com link temporário; baixar de novo sem reemitir
- [x] Notificação de certificado emitido
- [x] Contagem de "professores certificados" disponível para o painel (102)

## Critérios de aceite

- Código do certificado é único
- Membro sem trilha concluída não obtém certificado pela API

## Pontos em aberto

- Página pública de verificação do certificado pelo código: avaliar

## Notas de execução

- `POST /api/certification/certificate`: só com todos os módulos publicados aprovados e CPF no perfil. PDF pelo modelo
  "certificado" do cliente (019): nome, CPF, carga horária, data, código e módulos. Código de 12 caracteres único na
  plataforma (índice único).
- Storage privado `{tenant}/certificates/{id}.pdf`; pedir de novo devolve outro link do mesmo arquivo, sem reemitir.
- Notificação de certificado emitido para os administradores do cliente.
- Painel da rede (102) mostra "Certificados na trilha".
- **Ponto aberto anotado:** validação pública do código (página para terceiros conferirem) não foi feita.
