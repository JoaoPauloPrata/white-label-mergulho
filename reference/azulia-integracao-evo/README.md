# Azulia · Integração EVO, Tecnofit e Next Fit

API .NET que conecta cada escola do **Reino de Azulia** à sua conta na **EVO (W12)**, na
**Tecnofit** ou na **Next Fit** — o mesmo que o Azulia já faz com a Pacto, de forma análoga: alunos de
natação, catraca virando presença (EVO e Tecnofit) e conciliação diária. As telas são
`/integracao-evo`, `/integracao-tecnofit` e `/integracao-nextfit` no Azulia; o banco é o Supabase do
Azulia.

| Documento | Para quê |
|---|---|
| [`AGENTS.md`](AGENTS.md) | **Leia primeiro.** Desenho, armadilhas, regras. |
| [`docs/01-api-evo.md`](docs/01-api-evo.md) | O que a API da EVO oferece e como a integração cabe na cota. |
| [`docs/02-implantacao.md`](docs/02-implantacao.md) | Migration, host, tela e a primeira escola. |
| [`docs/03-fase-de-escuta.md`](docs/03-fase-de-escuta.md) | Como ligar a catraca pela primeira vez. |
| [`docs/04-api-tecnofit.md`](docs/04-api-tecnofit.md) | O que a API da Tecnofit oferece e como cabe no modelo da EVO. |
| [`docs/05-api-nextfit.md`](docs/05-api-nextfit.md) | O que a API Pública da Next Fit oferece (sem catraca) e como cabe no mesmo modelo. |

## Rodar

```bash
cp .env.example .env        # preencha; .env está no .gitignore
dotnet test                 # 259 testes, nenhum fala com a EVO, a Tecnofit, a Next Fit ou o Supabase
dotnet run --project src/AzuliaEvo.Api
```

Sem `AZULIA_SERVICE_ROLE_KEY` a API não sobe e diz o que falta. Os workers só ligam com
`WORKERS_ATIVOS=true` — deixe assim só no host de produção.

## Endpoints

Todos sob `/v1/escolas/{schoolId}/evo`, com `Authorization: Bearer <token de sessão do Supabase>` de um
admin Azulia, para escola com `integration_vendor = 'evo'`:

| | |
|---|---|
| `GET /` | estado da tela (nunca a secret key) |
| `PUT /credencial` · `POST /unidades` · `POST /teste` | credencial, descoberta de unidades, teste |
| `GET`/`PUT /grupos-atividade` · `PUT /filtro-idade` | o que é natação |
| `PUT /plano` · `PUT /polling` · `GET /consumo` | plano da API, leitura da catraca, cota |
| `PUT /catraca` · `PUT /presenca-automatica` · `PUT /reconciliacao` | os três liga/desliga |
| `POST`/`DELETE /webhook` | URL do webhook (Pro), mostrada uma vez |
| `POST /sincronizacoes` | carga inicial: `{"aplicar": false}` é a prévia |
| `POST /retomar` · `POST /catraca/ler-agora` | sair da pausa; ler a catraca já |

Tecnofit, sob `/v1/escolas/{schoolId}/tecnofit`, para escola com `integration_vendor = 'tecnofit'`:

| | |
|---|---|
| `GET /` | estado da tela (nunca a chave) |
| `PUT /credencial` · `POST /unidades` · `POST /teste` | API_KEY + API_SECRET, unidade (multiempresa), teste |
| `GET`/`PUT /modalidades` · `PUT /filtro-idade` | o que é natação |
| `PUT /polling` · `PUT /catraca` · `PUT /presenca-automatica` · `PUT /reconciliacao` | catraca e liga/desliga |
| `POST /sincronizacoes` → `GET /sincronizacoes/{id}` | prévia/carga em segundo plano, com progresso |
| `POST /retomar` · `POST /catraca/ler-agora` | sair da pausa; ler a catraca já |

Next Fit, sob `/v1/escolas/{schoolId}/nextfit`, para escola com `integration_vendor = 'nextfit'` (só
cadastro — a API Pública da Next Fit não tem catraca):

| | |
|---|---|
| `GET /` | estado da tela (nunca a chave) |
| `PUT /credencial` · `POST /teste` | Api Key e endereço da API (só `https://*.nextfit.com.br`), teste |
| `GET`/`PUT /planos` · `PUT /filtro-idade` | o que é natação, por plano |
| `PUT /limite-desativacao` · `PUT /reconciliacao` | Trava B e o liga/desliga da conciliação |
| `POST /sincronizacoes` → `GET /sincronizacoes/{id}` | prévia/carga em segundo plano, com progresso |
| `POST /retomar` | sair da pausa |

`POST /webhooks/evo/{token}` recebe a EVO (token no caminho; 404 se desconhecido, 200 sempre que
registrou). `GET /saude` não tem autenticação.
