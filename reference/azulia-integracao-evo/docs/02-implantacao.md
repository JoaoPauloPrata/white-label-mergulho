# Implantação — do zero até a primeira escola

Em ordem. Cada passo diz quem faz e como saber que deu certo.

## 0. O que depende do dono

| # | Pendência | Trava |
|---|---|---|
| 1 | ~~Aplicar a migration no Azulia~~ — **feito em 2026-10-07** | — |
| 2 | ~~Hospedar a API~~ — **Fly.io, 2026-10-07**: app `azulia-integracao-evo`, `https://azulia-integracao-evo.fly.dev` (ver `fly.toml`) | — |
| 3 | Credencial EVO de uma escola piloto (DNS + secret key) e o plano dela (Plus ou Pro) | teste real |
| 4 | Autorização escrita para teste ativo contra a EVO | teste real |

## 1. Migration no Azulia

Arquivo: `plataformaazulia/supabase/migrations/20261006000000_evo_integracao_por_academia.sql`.

1. Validar localmente: `bash verificacao/migration-azulia/rodar.sh` → 7 linhas `ok`.
2. Conferir `supabase_migrations.schema_migrations` (os nomes de arquivo não batem com as versões
   registradas — `AGENTS.md` do Azulia, seção 1). Aplicar pelo SQL Editor ou MCP, **não** por `db push`.
3. Depois de aplicar: rodar as **7 consultas de auditoria** de
   `plataformaazulia/docs/auditoria/criterios-seguranca.md` e comparar com o baseline. Os lints
   0028/0029 das funções de policy são esperados; alerta novo é regressão.
4. Atualizar a seção 3 do `AGENTS.md` do Azulia: `attendances.source` passa a aceitar `evo_turnstile`.

A migration mexe numa coisa que já está em produção: a RPC `register_turnstile_attendance` ganha
`p_source` (DROP + CREATE na mesma transação). O default `'pacto_turnstile'` mantém a chamada do
`pacto-webhook` funcionando sem republicar nada — verificado no passo 5 do roteiro.

## 2. Hospedar a API

**Feito em 2026-10-07 no Fly.io** — `fly.toml` na raiz: 1 máquina `shared-cpu-1x`/256 MB em `sjc`
(perto do banco, AWS us-west-2), sempre ligada (os workers precisam), IPv4 compartilhado + IPv6.
Deploy: `fly deploy --ha=false` (UMA máquina — a trava de rodada é em memória). A secret
`AZULIA_SERVICE_ROLE_KEY` está em `fly secrets`. Uso medido: ~85 MB de RAM, swap intocado.

O que vale para qualquer host:

Qualquer host que rode o `Dockerfile` (Fly.io, Railway, Render, Azure App Service…). **Uma instância**:
a trava que impede duas rodadas simultâneas da mesma escola é em memória.

Variáveis (ver `.env.example`):

| Variável | Valor |
|---|---|
| `AZULIA_SERVICE_ROLE_KEY` | service role do Azulia — segredo do host |
| `API_PUBLIC_BASE_URL` | URL pública da API, sem barra no fim |
| `CORS_ORIGENS` | `https://plataformaazulia.lovable.app,*.lovable.app` |
| `WORKERS_ATIVOS` | `true` **só aqui** |

Verificar: `GET /saude` → `{"ok":true}`; `GET /v1/escolas/<id>/evo` sem sessão → 401.

## 3. Ligar a tela no Azulia

1. `VITE_EVO_API_URL=<URL pública da API>` no build da Lovable.
2. `public/_headers`: acrescentar a origem da API ao `connect-src` (regra R8 — origem nova entra
   conscientemente). Sem isso o navegador bloqueia as chamadas.
3. Publicar. Em `/integracoes`, escolher **EVO** para a escola piloto → "Integração EVO".

## 4. Primeira escola, passo a passo

1. **Credencial**: DNS + secret key → "Descobrir unidades" → escolher → salvar → "Testar conexão".
2. **Plano da API**: Plus ou Pro, conforme o contrato da academia.
3. **O que é natação**: buscar grupos de atividade, marcar os de natação, salvar.
4. **Carga inicial**: "Ver prévia" → conferir os quatro baldes com a academia → "Aplicar carga".
5. **Catraca em escuta**: ligar "Ler a catraca", deixar "Transformar passagem em presença"
   **desligado** — ver `03-fase-de-escuta.md`.
6. **Conciliação diária**: ligar depois da carga inicial.
7. Depois da escuta: preencher `AcessosLiberados` com o vocabulário real, publicar a API, ligar a
   presença automática.

## 5. Verificação que só se faz contra o banco

Escrita de teste no Azulia roda dentro de `BEGIN … ROLLBACK`, conferindo contagens antes e depois.
Os 7 cenários da presença (15 min antes, quase no fim, 31 min antes, 1 min depois do fim, dia sem
aula, turma de espera, professor já marcou) valem para `p_source = 'evo_turnstile'` também.
