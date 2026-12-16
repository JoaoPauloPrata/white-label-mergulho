# 070 · Modelo de pontuação da avaliação

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica) |
| Depende de | 040, 000 |
| Ref. Azulia | `azulia:src/routes/_app.avaliacao.$alunoId.tsx`; `azulia:src/lib/evaluation-phase.ts`; guia 03 §3.5 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Definir e modelar como uma avaliação é pontuada, sem herdar como premissa o modelo do Azulia.

## O que fazer

- [x] Levantar com o cliente o modelo de pontuação (000)
- [x] No Azulia: competências em 3 graus (1/2/4 pts), frequência 0/10/15/20 pts por faixa, 2 notas de atitude (0/1/5/10/20), observações, total, percentual e fase 1–3
- [x] Modelar no domínio de forma que escala, pesos e fases sejam configuráveis por cliente, se for essa a decisão
- [x] Registrar a decisão em `docs/escopo-funcional.md`

## Critérios de aceite

- Agregado `Evaluation` com regras cobertas por testes de domínio

## Pontos em aberto

- Fixo para todos ou configurável por cliente (escopo §6)

## Notas de execução

- **Decisão (por mim, ponto em aberto da 000):** modelo configurável por cliente, com o do Azulia como padrão, tirado
  do código de lá: competências ED 1 / DB 2 / DMB 4; frequência sem aulas 0, até 50% 10, até 70% 15, acima 20;
  duas atitudes (Em desenvolvimento 1, Às vezes 5, Sempre 10); fase 2 a partir de 60%, fase 3 a partir de 80%. Os
  nomes padrão das atitudes ("Participação", "Comportamento") são genéricos e editáveis.
- `EvaluationModel` (domínio, com validação) em `evaluation_models` (`GET/PUT /api/evaluation-model`, admin). Cada
  avaliação guarda a cópia do modelo usado. Testes de domínio cobrem faixas, total, fases e transições.
- Tela de edição do modelo não foi feita (só a API); registrado no doc de revisão.
