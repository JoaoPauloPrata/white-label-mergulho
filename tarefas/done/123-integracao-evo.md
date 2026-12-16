# 123 · Integração EVO (W12)

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 121 |
| Ref. Azulia | `reference/azulia-integracao-evo/` (Evo/, Endpoints/EndpointsEvo.cs, docs da API EVO); `reference/plataforma-azulia/src/routes/_app.integracao-evo.tsx` |
| Branch | `feat/122-vendor-connectors` |
| Início | 2026-12-16 |
| Conclusão | 2026-12-16 |

## Objetivo

Portar a integração EVO para esta API, com tenant.

## O que fazer

- [x] Cliente HTTP (Basic Auth, paginação tudo-ou-falha, cota antes de cada chamada)
- [x] Mapeador com hora de parede e allowlist de situação
- [x] Carga inicial, conciliação diária e semanal
- [x] Plano/cota da conta EVO exibidos na tela
- [x] Tela da integração

## Critérios de aceite

- Testes portados do repositório de referência passando

## Pontos em aberto

Nenhum.

## Notas de execução

- Porte de `ClienteEvo`/`EvoMapeador` (master de azulia-integracao-evo): Basic com DNS + secret key, unidade opcional
  (`idBranch`), páginas de 500, allowlist de situação do contrato (ativo, férias, VIP…), `cancelDate` encerra, o
  contrato de natação decide (não o status do membro), telefone e e-mail do responsável primeiro, datas como estão
  escritas (nascimento `2018-05-10T23:30:00-03:00` é dia 10).
- Categoria = grupo de atividade; vira planos por `/api/v3/membership` **sem** `active=true` (plano fora de venda
  continua sendo o contrato de quem comprou).
- **Cota**: no lugar da reserva no banco do Azulia (`evo_reservar_requisicoes`), um teto de 60 requisições por rodada.
  Sem a catraca, só a conciliação consome a cota, e uma rodada diária usa poucas (páginas de 500), longe das 100/dia
  do plano Plus. A cota persistida volta junto com o polling da catraca, na 126 (anotado lá).
- **Semanal**: toda rodada aqui é completa (lista todos os ativos), então a rodada semanal do Azulia, que completava a
  incremental diária, não é necessária.
- O consumo do mês (`/api/v1/configuration/api-usage`) aparece no resultado do teste de conexão.
- **Testes portados**: os cenários de cadastro e conciliação do repositório de referência que se aplicam aqui (Basic
  Auth, página que falha derruba a listagem, 429 com novas tentativas, credencial recusada, grupo sem plano, allowlist
  de situação, cancelamento, responsável primeiro, hora de parede). As regras do planejador já estavam portadas na 121
  (`ReconciliationPlannerTests`). Os testes de catraca, webhook e cota persistida do Azulia ficam com a 126.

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

Conector EVO real (`EvoConnector`): Basic Auth, unidade opcional, paginação tudo-ou-falha, teto de requisições por
rodada, grupos de atividade como categorias, allowlist de situação e hora de parede, consumo da API no teste. Toda
rodada é completa; a cota persistida fica para a 126, junto com o polling da catraca.
