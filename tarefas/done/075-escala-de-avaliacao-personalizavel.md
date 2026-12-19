# 075 · Escala de avaliação personalizável

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica); tela do modelo que ficou pendente na 070 (pedido do usuário 2026-12-19) |
| Depende de | 070 |
| Ref. Azulia | — |
| Branch | `feat/075-evaluation-scale` |
| Início | 2026-12-19 |
| Conclusão | 2026-12-19 |

## Objetivo

O cliente escolhe a escala com que cada competência (e cada atitude) é avaliada: quantos graus, os nomes, os pontos
e o que cada grau significa, em vez de ficar preso aos 3 graus padrão (1/2/4). Pode partir de um modelo pronto,
baseado nas formas usuais de avaliação, ou montar a própria.

## O que fazer

- [x] Pesquisar as escalas usuais (conceitos, Likert, rubrica de proficiência, domínio/desempenho, notas numéricas)
- [x] Domínio: descrição opcional por grau (descritor de rubrica), 2 a 11 graus (cabe a nota de 0 a 10), nomes únicos
- [x] Tela na página de níveis: modelos prontos, nota numérica gerada (de/até), edição grau a grau, prévia da ficha
- [x] Ficha de avaliação mostra a descrição do grau marcado e não repete os pontos em escala numérica
- [x] Testes de domínio e de API

## Critérios de aceite

- O administrador do cliente troca a escala de competências e de atitudes e salva
- A ficha das avaliações iniciadas depois usa a nova escala; as já iniciadas mantêm a que tinham
- Professor não altera a escala

## Pontos em aberto

- Faixas de frequência, nomes das atitudes e limites das fases seguem só pela API (sem tela).

## Notas de execução

- Escalas pesquisadas e oferecidas como modelos prontos: desenvolvimento (padrão do produto), domínio
  "ainda não / domina" (avaliação por desempenho, como nos cursos de mergulho), rubrica de 4 níveis (ensino baseado em
  padrões), desempenho de 1 a 5 (inspirada nas escalas de 5 pontos de avaliação de habilidade no mergulho), conceitos
  ruim a ótimo (Likert), conceitos A a E e nota de 0 a 10; nas atitudes, também frequência de 5 pontos.
- `GradeOption` ganhou `Description` opcional (até 200 caracteres). O modelo continua em JSON (`evaluation_models`),
  então **não há migration**; modelos já gravados leem `description` como nulo.
- Validação: cada escala com 2 a 11 graus (antes 1 a 10) e nomes sem repetição.
- Front: `levels/evaluation-scale-editor.tsx`, regras em `lib/evaluation-scale.ts`, textos e modelos prontos em
  `messages/evaluation-scale.pt-BR.ts`. Salva com `PUT /api/evaluation-model`, devolvendo o resto do modelo sem mudança.
- Conferido localmente (banco em container + API + front), em 1280 px e 390 px, sem rolagem horizontal.
