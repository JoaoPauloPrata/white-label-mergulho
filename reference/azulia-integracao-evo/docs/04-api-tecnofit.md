# A API da Tecnofit — o que esta integração usa

Fonte: documentação pública da API externa, `https://api-externa-tecnofit.readme.io` (OpenAPI 1.1.0,
lida em 2026-11-02 — índice em `/llms.txt`, cada página em `.md`). **Nada foi confirmado contra uma
academia real**: não há ambiente de teste na Tecnofit, e chamada autenticada é teste ativo que precisa
de autorização escrita. Tudo abaixo é o que a documentação diz.

## 1. Contratação, chave e autenticação

| Item | Valor |
|---|---|
| Contratação | Adicional **"API Aberta"** na Loja de Adicionais da Tecnofit, liberado pelo gerente de conta |
| Chave | Gerencial → **API ABERTA**: `API_KEY` (`pk_tf…`, 21 caracteres) + `API_SECRET` (`sk_tf…`, 26). **Vista uma única vez.** Permissões por consulta |
| Tipo de chave | **Avulsa** (uma unidade) ou **Multiempresa** (criada na matriz; a unidade vai no cabeçalho `X-Company-Id`) |
| Base | `https://integracao.tecnofit.com.br` — **só produção** |
| Login | `POST /v1/auth/login` `{api_key, api_secret}` → `{token, token_type: "Bearer", expiration_at}` |
| Limite | **100 req/min por endpoint e 200 req/min na API, por IP** |
| Requisitos | `Accept` e `Content-Type: application/json`; TLS 1.2+ |

Não há cota mensal nem cobrança por requisição — por isso não existe o cartão de plano/consumo da EVO.

**O limite é por IP, e todas as escolas saem pelo mesmo IP (a máquina do Fly).** `LimitadorTecnofit`
é um singleton com janela deslizante de 60 s: 90/min por endpoint (o caminho sem os ids) e 180/min no
total. Um 429 que escape espera o `Retry-After` (ou 30 s) e tenta de novo até três vezes.

O token fica em memória (`CofreDeTokens`, pela impressão digital sha256 do par) até 5 min antes de
vencer; um 401 no meio força um login novo, uma vez só.

## 2. Endpoints usados

| Para quê | Rota | Notas |
|---|---|---|
| Testar conexão | `GET /v1/customers?type=customer&status=active&limit=1` | 1 requisição + login; o número é `meta.total` |
| Descobrir unidades | `GET /v1/companies` | chave multiempresa devolve a rede inteira |
| Catálogo "o que é natação" | `GET /v1/modalities` + `GET /v1/contracts` | cada plano tem `modality.id` |
| Escopo da rodada | `GET /v1/contracts` | **sem** filtrar `isSaleActive` (mesma lição da EVO) |
| Alunos | `GET /v1/customers?type=customer` | todas as situações, 100 por página, `meta.pages` |
| Contrato do aluno | `GET /v1/customers/{id}/contracts` | **1 requisição por aluno** — é o custo da rodada |
| Telefone | `GET /v1/customers/{id}/contacts` | só ao CRIAR o aluno (1 por aluno novo) |
| Catraca | `GET /v1/attendances?type=turnstile&startDate&endDate` | por DATA; 50 por página |

Paginação: `page` (a partir de 1) e `limit`; a resposta traz `meta: {total, page, limit_per_page,
pages, count}`. A integração para em `meta.pages` (ou na página incompleta), e recusa passar de 500
páginas — tudo ou falha (Trava A).

## 3. Como a Tecnofit vira o modelo da EVO

O `Planejador` (função pura, com as regras que custaram incidentes na Pacto) é o **mesmo** para os
dois sistemas. `TecnofitMapeador` traduz para os tipos que ele já conhece:

| Planejador | EVO | Tecnofit |
|---|---|---|
| a pessoa (`IdMember`, identidade) | `idMember` | `customer.id` |
| o contrato (`IdMemberMembership`, informativo) | `idMemberMembership` | `id` do contrato do cliente |
| o que é natação | grupo de atividade → plano | **modalidade** → plano (`contract.modality.id`) |
| contrato vigente | `membershipStatus` (allowlist) | `status` do contrato do cliente (allowlist) |
| início da matrícula | `startDate` | `startDate` |
| `students.external_id` | `idMember` | `customer.id` |

### Situação do contrato do cliente (allowlist)

A documentação enumera sete: `active`, `blocked`, `cancelled`, `onLeave`, `pendingPayment`,
`finished`, `waitingStart`.

| Conta como vigente | Não conta |
|---|---|
| `active`, `onLeave` (férias), `pendingPayment`, `waitingStart` | `blocked`, `cancelled`, `finished` e **qualquer valor novo** |

- `pendingPayment` conta: parcela em aberto não encerra o contrato, e desativar criança da turma por
  boleto atrasado é pior que mantê-la (a academia já pode barrá-la na catraca).
- `blocked` não conta — o mesmo recorte da EVO.
- `waitingStart` conta: já comprou e começa em breve; a matrícula na Azulia fica com a data de hoje.

**Confirmar com a primeira academia real** antes de ligar a conciliação: se ela usar `blocked` para
inadimplência curta, a regra vira decisão de produto.

### Economia de requisição

A situação do contrato só vem em `/customers/{id}/contracts`. Para não consultar a academia inteira:

- cliente com situação `cancelled`, `noContract`, `prospect` ou `pass` **não** é consultado;
  - se já é aluno da Azulia (mapa ou `external_id`), entra na rodada como **inativo** (sai por status);
  - se não é, fica de fora — não sabemos sequer se é da natação;
- qualquer outra situação — inclusive vocabulário novo — é consultada.

Uma academia com 500 alunos ativos leva **~6 minutos** (90/min). Por isso a tela dispara a rodada em
segundo plano (`POST /sincronizacoes` devolve o id) e acompanha em `GET /sincronizacoes/{id}`, que traz
o progresso ("contratos: 120 de 480") e, no fim, o plano da prévia.

### Toda rodada é completa

`/v1/customers` não tem filtro de "alterados desde", então não existe a rodada incremental da EVO. A
conciliação diária é sempre uma varredura completa (`full_sweep`) — com a Trava B valendo nela. A
desativação "por ausência" (cliente que sumiu, ou que não tem mais contrato de natação) acontece em
qualquer rodada, sempre só de quem está em `tecnofit_student_map`.

### O que a Tecnofit não tem

- **Responsável.** O cadastro do cliente não tem responsável: entra o placeholder
  "Responsável não informado (Tecnofit)", e o telefone vem do primeiro contato do tipo telefone.
- **Sentido da catraca e motivo de bloqueio.** A frequência de catraca é o registro de um acesso que a
  catraca liberou. A allowlist (`FrequenciasLiberadas`) é do tipo de check-in: só `turnstile` vira
  presença; `class` e `crossfit` são check-ins por aplicativo e vão ao log como ignorados.

## 4. Catraca: por que polling

A Tecnofit tem API de webhook (`/v1/webhooks/subscriptions`, segredo HMAC devolvido uma vez), mas a
documentação **não lista os eventos** (só o exemplo `customer.created`, formato `recurso.acao_passada`)
**nem diz como a assinatura chega** (cabeçalho, algoritmo, o que é assinado). Webhook sem validar
assinatura seria uma porta aberta para marcar presença de qualquer um.

Até o suporte confirmar (suporte@tecnofit.com.br, (41) 3086-2366), a catraca é lida por polling de
`/v1/attendances?type=turnstile`:

- filtra por **data**; a integração pede os dias da janela e descarta o que é anterior à marca-d'água
  menos 10 minutos de sobreposição;
- a chave da passagem é `c{cliente}|{data}T{hora}|{tipo}` — a sobreposição não duplica nada;
- com chave de rede, só as frequências cujo `company.name` é o da unidade desta escola;
- intervalo de 5 min a 24 h (padrão 15), dentro da janela de horário da escola.

## 5. O que confirmar na primeira academia (fase de escuta)

1. `createdAt` da frequência é hora de parede da academia (a documentação mostra `"2025-01-15 08:30:00"`).
2. `checkin.type` vem como `turnstile` nas passagens de catraca (há um formato em que `type` fica fora
   de `checkin` — o mapeador aceita os dois).
3. `X-Company-Id` é aceito em `/customers` e `/attendances` (a documentação só o lista na agenda e na
   aula experimental). Se for recusado, a chave da escola tem de ser avulsa.
4. `meta.pages` vem em todas as listagens.
5. As situações reais dos contratos de natação da academia (ver a tabela da seção 3).
6. Quais permissões a chave precisa: clientes (com contratos e contatos), contratos, modalidades,
   empresas e frequências. Faltando uma, a Tecnofit responde 403 e a mensagem diz qual endpoint.
