# 019 · Modelos de PDF personalizáveis por cliente

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.2 e §2.6 (decisão 2026-12-08, escopo §6) |
| Depende de | 011, 018 |
| Ref. Azulia | `azulia:src/lib/certificate-pdf.ts`; guia 03 §3.5 (PDF da avaliação em jsPDF paisagem) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Os PDFs da plataforma (avaliação e certificado) saem de um modelo padrão do produto, e cada cliente pode
personalizar o seu. Sem personalização, vale o padrão.

## O que fazer

- [ ] Mecanismo de modelo de PDF no servidor (geração no Infrastructure, como plugin)
- [ ] Modelo padrão para cada tipo de documento: avaliação (074) e certificado (084)
- [ ] Sobrescrita por tenant, guardada por tipo de documento; ausência volta ao padrão
- [ ] Marca (logo, cores, fontes da 011) e vocabulário (018) aplicados em qualquer modelo
- [ ] Tela de edição com pré-visualização junto da marca do cliente

## Critérios de aceite

- Cliente sem personalização gera o PDF pelo modelo padrão, já com marca e vocabulário próprios
- Personalizar o modelo de um cliente não altera o PDF de outro
- Voltar ao padrão é possível a qualquer momento

## Pontos em aberto

- O que o cliente pode personalizar: blocos de texto, campos exibidos, assinatura e imagem de fundo,
  ou o layout inteiro
- Quem edita: administrador da plataforma (provisionamento, 016) ou o próprio cliente

## Notas de execução

_Preencher durante a execução._
