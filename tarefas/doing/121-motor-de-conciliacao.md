# 121 · Motor comum de conciliação

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 120, 033, 042 |
| Ref. Azulia | `reference/azulia-integracao-evo/AGENTS.md` §3; `src/AzuliaEvo.Core/Conciliacao/` (Planejador, ServicoDeSincronizacao) |
| Branch | `feat/120-integrations` |
| Início | 2026-12-16 |
| Conclusão | — |

## Objetivo

Núcleo compartilhado pelas quatro integrações: carga inicial com prévia e conciliação periódica.

## O que fazer

- [ ] Planejador puro: criar / desativar / ignorar, coberto por testes
- [ ] Trava A: varredura é tudo ou falha (lista parcial nunca vira desativação)
- [ ] Trava B: limite de desativação por rodada
- [ ] Rodada incremental nunca desativa por ausência; só a varredura completa
- [ ] Identidade pela pessoa, não pelo contrato
- [ ] Allowlist para vocabulário do fornecedor; termo novo vai ao log
- [ ] Filtro de modalidade/plano configurável por escola (antes "o que é natação")
- [ ] Mapa aluno × fornecedor, registro de rodadas, notificação de alunos aguardando alocação
- [ ] Carga inicial com prévia antes de aplicar

## Critérios de aceite

- Falha no meio da varredura não desativa ninguém
- Rodada que desativaria acima do limite para e avisa

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
