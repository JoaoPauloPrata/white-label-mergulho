# 110 · Notificações em tempo real

| Campo | Valor |
|---|---|
| Área | Notificações |
| Escopo | Orçamento §2.6 (Notificações em tempo real) |
| Depende de | 021, 026 |
| Ref. Azulia | `azulia:src/components/reino/ReinoTopbar.tsx` (sino); guia 03 §3.10 |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Notificações dentro da plataforma, entregues em tempo real.

## O que fazer

- [ ] Decidir a tecnologia de tempo real (SignalR, SSE ou outra) e registrar (escopo §6)
- [ ] Migration `notifications` (destinatário, tipo, dados, lida) com escrita só pelo servidor (R3)
- [ ] Catálogo de tipos com ícone e cor (do tema) por tipo
- [ ] Listar, marcar como lida e marcar todas
- [ ] Respeitar preferências de notificação da escola (030)

## Critérios de aceite

- Notificação criada aparece no sino de outro usuário sem recarregar a página
- Ninguém cria notificação para outro usuário pela API

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
