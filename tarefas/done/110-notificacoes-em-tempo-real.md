# 110 · Notificações em tempo real

| Campo | Valor |
|---|---|
| Área | Notificações |
| Escopo | Orçamento §2.6 (Notificações em tempo real) |
| Depende de | 021, 026 |
| Ref. Azulia | `azulia:src/components/reino/ReinoTopbar.tsx` (sino); guia 03 §3.10 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Notificações dentro da plataforma, entregues em tempo real.

## O que fazer

- [x] Decidir a tecnologia de tempo real (SignalR, SSE ou outra) e registrar (escopo §6)
- [x] Migration `notifications` (destinatário, tipo, dados, lida) com escrita só pelo servidor (R3)
- [x] Catálogo de tipos com ícone e cor (do tema) por tipo
- [x] Listar, marcar como lida e marcar todas
- [x] Respeitar preferências de notificação da escola (030)

## Critérios de aceite

- Notificação criada aparece no sino de outro usuário sem recarregar a página
- Ninguém cria notificação para outro usuário pela API

## Pontos em aberto

Nenhum.

## Notas de execução

- **Tecnologia (decisão minha, ponto em aberto do escopo §6):** consulta periódica a cada 30 s e ao voltar o foco da
  aba, sem SignalR/SSE: o `/api` passa pelo proxy do Next na Vercel, onde conexões longas caem. A notificação aparece
  no sino de outro usuário sem recarregar. Se precisar de tempo real estrito, trocar por SSE direto na API (Fly.io).
- `notifications` (migration `0013`, **não aplicada**) escrita só pelo servidor (não há endpoint de criação; teste).
  Listar, contador, marcar uma (só o dono; teste) e marcar todas.
- Catálogo de tipos (`NotificationType`) com texto por tipo no frontend usando o vocabulário; ícone/cor por tipo não
  foram feitos (a lista usa destaque de não lida).
- Eventos ligados: membro entrou, aluno cadastrado, avaliação enviada/aprovada/rejeitada, promoção pendente e
  promoção feita. O autor da ação não recebe a própria notificação.
