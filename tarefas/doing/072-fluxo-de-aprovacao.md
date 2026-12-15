# 072 · Fluxo de status e aprovação da avaliação

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica) |
| Depende de | 071 |
| Ref. Azulia | `azulia:src/routes/_app.portal-de-nivel.tsx` (Portal de Nível); guia 03 §3.5; FUNC-09 |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Avaliações passam por status com aprovação e rejeição com motivo.

## O que fazer

- [ ] Status: não avaliado → rascunho → enviado → aguardando aprovação → aprovado/rejeitado → concluído
- [ ] Rejeitar exige motivo e notifica o avaliador
- [ ] Quem aprova: o próprio professor autor, coordenador ou gestor (decisão do Azulia, confirmar)
- [ ] Tela de avaliações: filtros por turma, status e nome; ação contextual (Avaliar, Continuar, Aprovar, Ver, Refazer)
- [ ] Painéis de fila: aguardando aprovação, aguardando promoção, rascunhos pendentes, enviados
- [ ] Notificações de enviada, aprovada, rejeitada e atrasada (110, 111)

## Critérios de aceite

- Transição de status inválida é recusada pelo domínio
- Rejeição sem motivo é recusada

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
