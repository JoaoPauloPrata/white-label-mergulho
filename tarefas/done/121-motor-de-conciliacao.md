# 121 · Motor comum de conciliação

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 120, 033, 042 |
| Ref. Azulia | `reference/azulia-integracao-evo/AGENTS.md` §3; `src/AzuliaEvo.Core/Conciliacao/` (Planejador, ServicoDeSincronizacao) |
| Branch | `feat/120-integrations` |
| Início | 2026-12-16 |
| Conclusão | 2026-12-16 |

## Objetivo

Núcleo compartilhado pelas quatro integrações: carga inicial com prévia e conciliação periódica.

## O que fazer

- [x] Planejador puro: criar / desativar / ignorar, coberto por testes
- [x] Trava A: varredura é tudo ou falha (lista parcial nunca vira desativação)
- [x] Trava B: limite de desativação por rodada
- [x] Rodada incremental nunca desativa por ausência; só a varredura completa
- [x] Identidade pela pessoa, não pelo contrato
- [x] Allowlist para vocabulário do fornecedor (contrato do conector; o log de termo novo fica em cada conector, 122–125)
- [x] Filtro de modalidade/plano configurável por escola (antes "o que é natação")
- [x] Mapa aluno × fornecedor, registro de rodadas, notificação de alunos aguardando alocação
- [x] Carga inicial com prévia antes de aplicar

## Critérios de aceite

- Falha no meio da varredura não desativa ninguém
- Rodada que desativaria acima do limite para e avisa

## Pontos em aberto

Nenhum.

## Notas de execução

- 2026-12-16: `ReconciliationPlanner` (Domain) portado regra a regra do `Planejador` do Azulia, genérico por
  fornecedor (id da pessoa como texto, zeros à esquerda normalizados). Diferença: sem o recorte "adulto" do Azulia
  (FUNC-29); aqui todo aluno vinculado entra no denominador da Trava B.
- `ReconciliationService` (Application) orquestra: lista completa ou falha (Trava A, rodada "failed" registrada e nada
  muda), plano, Trava B (rodada "blocked", integração pausada com motivo `deactivationLimit`), escrita em massa com
  `unnest` (alunos novos em "aguardando distribuição" com `external_id` e vínculo; saídas para "inativos").
  "Retomar" libera UMA rodada acima do limite (`override_limit_once`), como o "Retomar integração" do Azulia.
- Falha do fornecedor volta como sucesso com status "failed" para o registro da rodada sobreviver à transação.
- Responsável ausente no fornecedor vira "Responsável não informado" (mesmo placeholder do Azulia); telefone ou
  e-mail inválidos viram vazio em vez de barrar o aluno.
- Rotina `integration-reconciliation` às 04:00 BRT: lista as escolas com sincronização ligada, ativa, com credencial,
  escola e cliente ativos, e roda cada uma no próprio escopo, cliente e transação (uma falha não desfaz as outras).
- Notificação: a aplicação avisa gestão e coordenação (`StudentsImported`); os alunos em "aguardando distribuição" já
  entram no alerta diário da 111.
- O motor sempre faz varredura completa (os conectores do Azulia listam a base inteira); o planejador aceita a
  rodada incremental para um conector que a ofereça.
- Migration `0022_create_school_integrations.sql` (ainda não aplicada no Supabase).

## Resumo

Motor comum de conciliação com as duas travas do Azulia, vínculo aluno × pessoa no fornecedor, registro de rodadas,
prévia antes de aplicar e rotina diária. Testado com conector simulado (domínio: 21 casos; API: fluxo completo e
rotina).
