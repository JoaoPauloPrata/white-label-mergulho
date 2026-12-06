# 122 · Integração Pacto

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 121 |
| Ref. Azulia | `reference/plataforma-azulia/` (pacto-*.functions.ts, functions pacto-webhook e pacto-reconciliacao, migrations pacto_*); `docs/auditoria/integracao-pacto-estado.md` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Portar a integração Pacto para a API .NET, por escola.

## O que fazer

- [ ] Credencial por escola (resolver o SEG-14 do Azulia: chave única da plataforma)
- [ ] Carga inicial com prévia e conciliação diária
- [ ] Modalidades selecionadas e deduplicação por código de cliente
- [ ] Webhook da Pacto recebido pela API (sem Edge Function) — nunca cria aluno
- [ ] Tela da integração

## Critérios de aceite

- Testes com fornecedor falso; nenhuma chamada real sem autorização

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
