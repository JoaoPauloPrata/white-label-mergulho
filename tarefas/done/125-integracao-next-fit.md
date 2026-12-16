# 125 · Integração Next Fit

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 121 |
| Ref. Azulia | `reference/azulia-integracao-evo/src/AzuliaEvo.Core/NextFit/`; `docs/05-api-nextfit.md` |
| Branch | `feat/122-vendor-connectors` |
| Início | 2026-12-16 |
| Conclusão | 2026-12-16 |

## Objetivo

Portar a integração Next Fit (só cadastro, sem catraca).

## O que fazer

- [x] Api Key no cabeçalho `X-Api-Key`; chave só enviada a `https://*.nextfit.com.br`
- [x] Filtro de quem é aluno por plano
- [x] Sem responsável no fornecedor (campo fica vazio)
- [x] Tela da integração

## Critérios de aceite

- Endereço configurado fora do domínio permitido é recusado

## Pontos em aberto

Nenhum.

## Notas de execução

- Porte da branch não mesclada `feat/integracao-nextfit` (`ClienteNextFit`, `NextFitMapeador`).
- Endereço da API editável (campo opcional `baseUrl`; o swagger não publica o endereço, o padrão provisório é
  `https://api.nextfit.com.br`). **Só `https://nextfit.com.br` e subdomínios**, sem usuário, porta, caminho ou query:
  recusado ao salvar (`Integration.HostNotAllowed`) e conferido de novo pelo conector antes de cada chamada.
- Categoria = plano (`ContratoBase`, ativos e inativos; o inativo aparece marcado "fora de venda"). Situação vigente:
  Ativo, Suspenso, Agendado (allowlist). Com mais de um contrato no escopo, vale o vigente mais recente.
- Sem responsável: o aluno entra com "Responsável não informado". Telefone = DDD + número, só se der de 10 a 13 dígitos.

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

Conector Next Fit real (`NextFitConnector`): Api Key em `X-Api-Key` enviada só a `*.nextfit.com.br` (recusado ao
salvar e de novo antes de cada chamada), planos como categorias, duas listagens sem pedido por aluno, sem responsável.
