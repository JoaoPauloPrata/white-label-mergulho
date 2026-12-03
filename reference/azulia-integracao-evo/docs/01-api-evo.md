# A API da EVO (W12) — o que esta integração usa

Fonte: OpenAPI oficial, `https://evo-integracao-api.w12app.com.br/swagger/v1/swagger.json`
(levantado em 2026-09-30, 133 endpoints). **Nada foi confirmado contra uma academia real** — chamada
autenticada é teste ativo e precisa de autorização escrita.

## 1. Autenticação e planos

| Item | Valor |
|---|---|
| Base | `https://evo-integracao-api.w12app.com.br` |
| Esquema | **Basic** — usuário = **DNS da academia** (não é segredo), senha = **secret key** (cofre) |

| Plano | Limite | Webhook |
|---|---|---|
| **API Plus** | **1.000 requisições/mês, 100/dia**. Incluso no EVO Black. | **Não** |
| **API Pro** | cobrado por requisição | Sim ("Webhook PRO" no swagger) |

**A cota é por conta EVO, e cada escola tem a sua.** Uma escola nunca consome a cota de outra.

### Como a integração cabe no Plus (por escola)

| Rotina | Requisições |
|---|---|
| Conciliação diária incremental (`updateDate`) | ~4/dia (planos + 1–3 páginas) |
| Varredura completa semanal | 1 página por 500 membros ativos **da academia inteira** (o filtro de natação é nosso) + planos — ~5 para uma academia de 2.000 |
| Catraca por polling, 1×/hora das 6h às 22h | 17/dia ≈ 510/mês |
| **Total** | **≈ 650/mês, ≈ 22/dia** numa academia de porte médio |

`PoliticaDeCota`: no Plus o polling para em **80/dia e 850/mês**; o essencial (conciliação, ações do
admin) vai até 98/dia e 995/mês. A reserva é atômica no banco (`evo_reservar_requisicoes`), antes de
cada chamada. A tela recusa configuração de polling que sozinha passe de 850/mês.

`GET /api/v1/configuration/api-usage` dá o número oficial — e custa uma requisição.

## 2. Endpoints usados

| Para quê | Rota | Notas |
|---|---|---|
| Testar conexão | `GET /api/v2/members?status=1&take=500` | 1 requisição; a EVO não dá total ("500+") |
| Descobrir unidades | `GET /api/v1/configuration/group-branches` | formato pouco documentado; lido de forma tolerante |
| Catálogo do picker | `GET /api/v1/activities` | atividades agrupadas por `idActivityGroup` |
| Grupo → planos | `GET /api/v3/membership?showActivitiesGroups=true` | **sem `active=true`**: plano descontinuado ainda é contrato vigente de alguém |
| Varredura completa | `GET /api/v2/members?status=1&showMemberships=true&showsResponsibles=true` | paginada, tudo ou falha |
| Varredura incremental | mesma rota com `updateDate=yyyy-MM-dd` e **sem** `status` | é como a incremental vê quem cancelou |
| Catraca (polling) | `GET /api/v1/entries?registerDateStart=&registerDateEnd=` | janela em hora de parede, formato `s` sem fuso; filtro de unidade feito por nós |
| Webhook | `POST /api/v1/webhook`, `DELETE /api/v1/webhook?IdWebhook=` | só Pro |
| Consumo | `GET /api/v1/configuration/api-usage` | |

`idBranch` vai em toda rota que aceita filtro de unidade quando a escola escolheu uma.

**Um membro é aluno da natação** se tiver contrato num plano que libera um dos grupos de atividade
marcados. É o **contrato de natação** que diz se ele está ativo — não o status geral do membro.

## 3. O que NÃO está documentado — e por isso existe a fase de escuta

| Desconhecido | Como o código se protege |
|---|---|
| Valores de `entryAction`/`entryType` | allowlist com palpites (`entry`, `entrada`…); o resto vai ao log como vocabulário desconhecido |
| Valores de `blockReason` | "campo preenchido = bloqueio" |
| Formato real de `date` em `/entries` e o papel de `timeZone` | lemos a hora como está escrita, ignorando sufixo de fuso |
| Qual `eventType` do webhook é a catraca | não chutamos: o admin informa, ou cadastra a URL no painel da EVO |
| Corpo que o webhook entrega | leitor tolerante (raiz, lista ou envelope); o que não for passagem fica no log |
| `membershipStatus` é localizado | allowlist em inglês e português, sem acento |

## 4. Por que tanto cuidado

Na Pacto a spec oficial estava errada em três pontos que só o tráfego real revelou: `situacao`
`"Acesso autorizado"` em vez de `"Liberado"` (695 passagens recusadas), unidade em `empresa.codigo` em
vez de `empresaId`, datas `dd/MM/yyyy` em vez de ISO. O que o provedor documenta não é o que ele manda.
