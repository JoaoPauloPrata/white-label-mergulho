# A API da Next Fit — o que esta integração usa

Fonte: o `swagger.json` da "Swagger API Pública Next Fit" (OpenAPI 3.0.1, versão `v1`), colado pelo
dono em 2026-12-02. **Nada foi confirmado contra uma academia real**: não há conta de teste, e chamada
autenticada é teste ativo que precisa de autorização escrita. Tudo abaixo é o que o swagger diz.

Decisões do dono (2026-12-02): **só cadastro** (sem catraca — a API não tem acessos), **sem
responsável** por enquanto, e **"o que é natação" pelos planos (contratos base)**.

## 1. Chave e autenticação

| Item | Valor |
|---|---|
| Chave | **Api Key** da API Pública, gerada no sistema Next Fit. Uma academia por chave |
| Autenticação | cabeçalho `X-Api-Key` em toda requisição — sem login, sem token |
| Base | **desconhecida** — o swagger não traz `servers`. Padrão provisório `https://api.nextfit.com.br`, editável na tela |
| Caminho | `/api/v{version}/…`, com `v1` |
| Limite | não documentado |

**A chave só vai para `https://*.nextfit.com.br`** (`CredencialNextFit.HostPermitido`, e o CHECK
`school_nextfit_sync_base_url_check` no banco). Como o endereço é editável, sem essa trava um endereço
digitado errado entregaria a chave da academia a terceiros.

Sem limite documentado, não há limitador: as rodadas são sequenciais e um 429 espera o `Retry-After`
(ou 30 s) e tenta de novo até três vezes, como na Tecnofit.

## 2. Endpoints usados

| Para quê | Rota | Notas |
|---|---|---|
| Testar conexão | `GET /api/v1/Pessoa/GetClientes?Inativo=false` | pagina tudo: sem total na resposta, contar exige ler |
| Catálogo "o que é natação" | `GET /api/v1/ContratoBase?Inativo=false` e `?Inativo=true` | os dois, de propósito (ver abaixo) |
| Alunos | `GET /api/v1/Pessoa/GetClientes` | ativos e inativos |
| Contratos | `GET /api/v1/ContratoCliente` | **de todos os alunos numa listagem só** |

Paginação: `Skip` (a partir de 0) e `Take` (100); a resposta é `{ items, temProximaPagina }`. A
integração segue até `temProximaPagina = false` (ou a página incompleta, se o campo faltar) e recusa
passar de 2.000 páginas — tudo ou falha (Trava A). Resposta fora do formato também é falha, nunca
lista vazia.

Não usados (por ora): `Agenda`, `ContaReceber`, `MovimentoFinanceiro`, `Oportunidade`, `Venda`,
`GetLeads`, `GetUsuarios`.

## 3. Como a Next Fit vira o modelo da EVO

O `Planejador` é o **mesmo** da EVO e da Tecnofit. `NextFitMapeador` traduz:

| Planejador | Next Fit |
|---|---|
| a pessoa (`IdMember`, identidade) | `PessoaView.id` |
| o contrato (`IdMemberMembership`, informativo) | `ContratoClienteView.id` |
| o que é natação | **plano** (`ContratoClienteView.codigoContratoBase`) |
| contrato vigente | `ContratoClienteView.status` (allowlist) |
| início da matrícula | `ContratoClienteView.dataInicio` |
| `students.external_id` | `PessoaView.id` |

### Por que plano e não modalidade

O contrato do aluno traz `modalidades[].codigoModalidade`, mas **não há endpoint de modalidades**: o
código chega sem nome, e a tela não teria o que mostrar. O plano (`ContratoBase`) tem `descricao`.

O catálogo junta os planos **ativos e inativos** — a mesma lição da EVO: um plano que a academia parou
de vender continua sendo o contrato vigente de quem o comprou. Tirá-lo do escopo faria esses alunos
parecerem "ausentes" e serem desativados. O inativo aparece marcado na tela.

### Situação do contrato (allowlist)

O swagger enumera sete: `Ativo, Cancelado, Encerrado, Suspenso, Bloqueado, Agendado, Erro`.

| Conta como vigente | Não conta |
|---|---|
| `Ativo`, `Suspenso` (trancamento), `Agendado` | `Bloqueado`, `Cancelado`, `Encerrado`, `Erro` e **qualquer valor novo** |

- `Suspenso` conta: é o trancamento/férias, como `onLeave` na Tecnofit e "férias" na EVO.
- `Agendado` conta: já comprou e começa em breve, como `waitingStart` na Tecnofit.
- `Bloqueado` não conta — o mesmo recorte da EVO e da Tecnofit.

Com mais de um contrato de natação, vale o vigente de início mais recente; sem vigente, o mais recente.

**Confirmar com a primeira academia real**: se ela usar `Bloqueado` para inadimplência curta, a regra
vira decisão de produto.

### Cadastro

- **Responsável:** não é lido (decisão do dono). Entra o placeholder
  "Responsável não informado (Next Fit)". `codigoClienteResponsavel` existe e aponta para outra pessoa
  da mesma listagem — dá para ligar depois sem requisição a mais.
- **Telefone:** `dddFone` + `fone`, só dígitos, de 10 a 13; fora disso, o placeholder.
- **Datas:** `date-time` lido como texto, como está escrito (armadilha 3). Nascimento
  `2018-05-10T23:30:00-03:00` é dia 10, nunca 11.

### Custo de uma rodada

Duas listagens paginadas — contratos e clientes. Uma academia de 1.000 clientes e 3.000 contratos leva
~40 requisições, sem nenhuma por aluno (na Tecnofit é uma por aluno). A rodada ainda roda em segundo
plano (`POST /sincronizacoes` devolve o id; `GET /sincronizacoes/{id}` acompanha), pelo mesmo desenho
da Tecnofit.

### Toda rodada é completa

A Next Fit **tem** `DataAlteracaoInicio/Fim` em todos os endpoints, então a rodada incremental da EVO
seria possível. Ficou de fora por ser barata a completa; quando uma academia grande precisar, a
incremental tem de filtrar **contratos e clientes** por alteração e nunca desativar por ausência
(armadilha 6). Hoje a desativação "por ausência" acontece em toda rodada, sempre só de quem está em
`nextfit_student_map`.

Nenhum contrato nos planos marcados → a rodada **para com erro** em vez de ler "ninguém faz natação" e
desativar a escola inteira.

## 4. O que a Next Fit não tem

- **Catraca.** Nenhum endpoint de acesso nem webhook. O mais próximo é `Agenda` (participante com
  status `Presente`), que é presença em aula agendada, não passagem — se um dia virar presença, é
  decisão de produto (muda o significado de `attendances.source`).
- **Unidade.** Nada de empresa/filial no swagger: a chave parece ser de uma academia.

## 5. O que confirmar na primeira academia (fase de escuta)

1. **O endereço de produção da API** (o swagger não diz).
2. O limite de requisições, e se é por chave ou por IP (todas as escolas saem pelo IP do Fly).
3. Se `date-time` vem em hora de parede da academia ou em UTC.
4. Se `temProximaPagina` vem em todas as listagens e qual o `Take` máximo.
5. Se `GetClientes` sem `Inativo` devolve ativos E inativos (a integração assume que sim; se devolver só
   ativos, aluno que ficou inativo na Next Fit sai por ausência — o desfecho é o mesmo, desativar).
6. As situações reais dos contratos de natação da academia (ver a tabela da seção 3).
