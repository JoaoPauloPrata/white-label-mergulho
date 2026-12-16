# 072 · Fluxo de status e aprovação da avaliação

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica) |
| Depende de | 071 |
| Ref. Azulia | `azulia:src/routes/_app.portal-de-nivel.tsx` (Portal de Nível); guia 03 §3.5; FUNC-09 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Avaliações passam por status com aprovação e rejeição com motivo.

## O que fazer

- [x] Status: não avaliado → rascunho → enviado → aguardando aprovação → aprovado/rejeitado → concluído
- [x] Rejeitar exige motivo e notifica o avaliador
- [x] Quem aprova: o próprio professor autor, coordenador ou gestor (decisão do Azulia, confirmar)
- [x] Tela de avaliações: filtros por turma, status e nome; ação contextual (Avaliar, Continuar, Aprovar, Ver, Refazer)
- [x] Painéis de fila: aguardando aprovação, aguardando promoção, rascunhos pendentes, enviados
- [x] Notificações de enviada, aprovada, rejeitada e atrasada (110, 111)

## Critérios de aceite

- Transição de status inválida é recusada pelo domínio
- Rejeição sem motivo é recusada

## Pontos em aberto

Nenhum.

## Notas de execução

- Fluxo: rascunho → enviada (aguardando aprovação) → aprovada (só quando a promoção fica pendente) / rejeitada →
  concluída. Simplifiquei "enviado" e "aguardando aprovação" do Azulia num status só.
- Só o autor edita/envia (R4). Aprovam coordenador, gestor e admin; o autor professor só com "professores podem
  aprovar" ligado na escola (padrão desligado). Rejeitar exige motivo (teste); transição inválida é recusada pelo domínio.
- Tela com filas (aguardando aprovação, aguardando promoção, rascunhos, para refazer, sem avaliação, concluídas), filtros
  por turma e nome e ação contextual (Avaliar, Continuar, Aprovar, Ver, Refazer).
- Notificações (enviada, aprovada, rejeitada, atrasada) ficam para 110/111.
