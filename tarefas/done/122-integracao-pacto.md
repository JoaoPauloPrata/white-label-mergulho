# 122 · Integração Pacto

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 121 |
| Ref. Azulia | `reference/plataforma-azulia/` (pacto-*.functions.ts, functions pacto-webhook e pacto-reconciliacao, migrations pacto_*); `docs/auditoria/integracao-pacto-estado.md` |
| Branch | `feat/122-vendor-connectors` |
| Início | 2026-12-16 |
| Conclusão | 2026-12-16 |

## Objetivo

Portar a integração Pacto para a API .NET, por escola.

## O que fazer

- [x] Credencial por escola (resolver o SEG-14 do Azulia: chave única da plataforma)
- [x] Carga inicial com prévia e conciliação diária
- [x] Modalidades selecionadas e deduplicação por código de cliente
- [ ] Webhook da Pacto recebido pela API (sem Edge Function) — nunca cria aluno
- [x] Tela da integração

## Critérios de aceite

- Testes com fornecedor falso; nenhuma chamada real sem autorização

## Pontos em aberto

Nenhum.

## Notas de execução

- **Credencial por escola** (código da unidade + chave secreta), cifrada pela 120: o SEG-14 do Azulia não existe aqui.
- **Escopo pela cascata real**: `/psec/modalidades/all` → `/gestao-turma/turmas/{modalidade}` →
  `/gestao-turmas/alunos` por turma, com os campos como a Pacto devolve de verdade (`codigo`, `fimMatri` em
  dd/MM/yyyy, `reposicao` texto — FUNC-33). Reposição e matrícula na turma já encerrada não contam.
- **Identidade = `codigoCliente`**, casado com `/psec/alunos`; a matrícula só como reforço (ela muda com o contrato).
  Ativo só com situação `AT` (allowlist). Teto de 300 turmas e 50 páginas de 200 alunos (passar disso é falha).
- **Webhook não entra aqui.** O único uso dele é a catraca (`ACESSO`), e a decisão do dono (2026-09-30) é que o webhook
  nunca cria aluno. Fica com a 126, que já prevê a entrada por webhook da Pacto. O item "Webhook da Pacto recebido pela
  API" foi deixado desmarcado por isso.
- **Nada confirmado ao vivo**: sem credencial de homologação. O formato de `dataNascimento` (ISO, dd/MM/yyyy ou epoch)
  é lido nos três jeitos.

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

Conector Pacto real (`PactoConnector`): credencial por escola, catálogo de modalidades, escopo pela cascata
modalidade → turma → alunos da turma, casamento por `codigoCliente`, prévia, aplicação e rotina diária pelo motor da
121. O webhook ficou para a 126 (o único uso dele é a catraca). Falta testar com uma academia real.
