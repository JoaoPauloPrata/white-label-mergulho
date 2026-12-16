# 126 · Presença automática pela catraca

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3); Além do orçamento (decisão 2026-12-05) |
| Depende de | 121, 061 |
| Ref. Azulia | `azulia:AGENTS.md` §4.7; RPC `register_turnstile_attendance`; `reference/azulia-integracao-evo/src/AzuliaEvo.Core/Catraca/` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Passagem na catraca do ERP vira presença na aula, quando a escola liga a opção.

## O que fazer

- [ ] Toggle por escola (nasce desligado)
- [ ] Entrada por webhook (Pacto, EVO) ou polling com marca-d'água (EVO, Tecnofit)
- [ ] Casar passagem com a aula pela janela de horário, em hora de parede
- [ ] Gravar sessão + presença na mesma transação, com origem "catraca"
- [ ] Allowlist de situações liberadas; log com motivo (sem turma, turma sem aula, fora da janela)
- [ ] A catraca nunca cria aluno
- [ ] Webhook da Pacto (`operacao = ACESSO`), vindo da 122: só passagem; nenhuma operação cria aluno
- [ ] Cota da EVO persistida por escola (dia e mês do plano Plus), vinda da 123: o polling consome a mesma cota da
  conciliação, que hoje só tem um teto por rodada

## Critérios de aceite

- Duas passagens simultâneas na mesma turma geram uma sessão só
- Passagem de pessoa desconhecida só gera log

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
