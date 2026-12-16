# 124 · Integração Tecnofit

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 121 |
| Ref. Azulia | `reference/azulia-integracao-evo/src/AzuliaEvo.Core/Tecnofit/`; `docs/04-api-tecnofit.md` |
| Branch | `feat/122-vendor-connectors` |
| Início | 2026-12-16 |
| Conclusão | 2026-12-16 |

## Objetivo

Portar a integração Tecnofit.

## O que fazer

- [x] Login com API_KEY + API_SECRET
- [x] Limitador por minuto e por IP compartilhado entre escolas
- [x] Rodada completa em segundo plano com acompanhamento na tela
- [x] Tela da integração

## Critérios de aceite

- Limite da Tecnofit nunca é estourado em testes de carga com o fornecedor falso

## Pontos em aberto

Nenhum.

## Notas de execução

- Porte de `ClienteTecnofit`/`TecnofitMapeador`/`LimitadorTecnofit` **com a correção de 2026-12-07** do repositório
  de referência (que não está em `reference/`): sem `order`/`sort` em `/v1/customers`, que a Tecnofit real recusava
  com 422. O teste confere que a query não leva `order`.
- Token guardado entre rodadas (`TecnofitTokenCache`, chave = hash do par, nunca o segredo), novo login uma vez em
  401, 401/422 no login = credencial recusada. Unidade em `X-Company-Id` e refiltrada pela empresa da resposta.
- Limitador singleton (90 por endpoint e 180 no total por minuto, com folga sobre 100/200), endpoint = caminho sem
  ids. Teste de carga: 24 requisições simultâneas com a janela reduzida nunca passam dos limites.
- Um pedido de contratos por pessoa; quem a própria situação garante sem contrato (cancelado, sem contrato, prospect,
  passe) não é consultado, e os que já estão ligados entram como inativos sem requisição. Contatos (telefone) só de
  quem pode virar aluno novo. A tela mostra "Consultando X de Y".

Feito numa branch só para as quatro (122–125), a pedido ("implementar os conectores reais de 122 a 125"), porque
dividem a mesma base:

- **Contrato do conector** (`IVendorConnector`): `TestAsync` (devolve alunos ativos visíveis e, na EVO, o consumo da
  API no mês), `ListCategoriesAsync` (o catálogo que a escola marca na tela) e `ListStudentsAsync` (todos com
  contrato nas categorias marcadas, vigente ou não). Falha do fornecedor vira um código `Integration.Vendor*`
  (credencial recusada, sem permissão, limite, fora do ar, formato inesperado, grande demais); o corpo da resposta
  nunca vai para mensagem nem log, porque pode ecoar dado pessoal ou a própria chave.
- **`VendorHttp`**: tudo-ou-falha por página (Trava A), 429 espera o `Retry-After` (ou 30 s) e tenta 3 vezes, log só
  com o caminho sem query e o status.
- **Lista vazia não é "todo mundo saiu"**: ninguém nas categorias marcadas vira rodada `failed` com
  `Integration.EmptyScope`, sem desativar ninguém (regra da Next Fit estendida aos quatro). Sem categoria marcada a
  rodada nem começa (`Integration.CategoriesRequired`).
- **Rodada em segundo plano** (`IntegrationRuns`): `POST /school/integration/runs` devolve o id na hora e
  `GET /runs/{id}` mostra progresso e resultado. Uma rodada por escola por vez (a rotina diária respeita a mesma
  trava). O fornecedor é lido fora de transação e a escrita acontece numa transação própria, então reiniciar a API no
  meio nunca deixa nada pela metade. O estado fica em memória (uma máquina no Fly); depois de um reinício a tela diz
  que a rodada foi interrompida.
- **Tela**: seletor de modalidades/planos vindo do sistema (busca sob demanda, para não gastar cota da EVO a cada
  visita), resultado do teste de conexão, acompanhamento da rodada e o motivo de cada rodada que falhou.
- **Testes**: `ConnectorTests` (9 cenários contra um fornecedor falso em memória, nenhuma chamada real) e
  `IntegrationTests` atualizado para a rodada em segundo plano, a trava de uma rodada por vez e o escopo vazio.

## Resumo

Conector Tecnofit real (`TecnofitConnector`): login com token reaproveitado, limitador por IP compartilhado entre
escolas, um pedido de contrato por pessoa só quando preciso, progresso na tela e rodada em segundo plano (vale para
os quatro sistemas).
