# 070 · Modelo de pontuação da avaliação

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica) |
| Depende de | 040, 000 |
| Ref. Azulia | `azulia:src/routes/_app.avaliacao.$alunoId.tsx`; `azulia:src/lib/evaluation-phase.ts`; guia 03 §3.5 |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Definir e modelar como uma avaliação é pontuada, sem herdar como premissa o modelo do Azulia.

## O que fazer

- [ ] Levantar com o cliente o modelo de pontuação (000)
- [ ] No Azulia: competências em 3 graus (1/2/4 pts), frequência 0/10/15/20 pts por faixa, 2 notas de atitude (0/1/5/10/20), observações, total, percentual e fase 1–3
- [ ] Modelar no domínio de forma que escala, pesos e fases sejam configuráveis por cliente, se for essa a decisão
- [ ] Registrar a decisão em `docs/escopo-funcional.md`

## Critérios de aceite

- Agregado `Evaluation` com regras cobertas por testes de domínio

## Pontos em aberto

- Fixo para todos ou configurável por cliente (escopo §6)

## Notas de execução

_Preencher durante a execução._
