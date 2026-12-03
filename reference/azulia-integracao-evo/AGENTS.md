# Instruções do projeto — Azulia · Integração EVO (API .NET)

**Este arquivo vale para qualquer agente de código** (Claude Code, Codex, Cursor). O `CLAUDE.md` ao
lado apenas o importa: mude **aqui**, nunca lá.

Textos, comentários e documentação em **português**. Última revisão: 2026-12-02 (Next Fit).

---

## 1. O que é

API em **C# / .NET 10** que integra o **Reino de Azulia** à **EVO (W12)** — o mesmo que o Azulia já
faz com a Pacto, de forma análoga:

| | Pacto (já existe) | EVO (este repositório) |
|---|---|---|
| Configuração por escola | `school_pacto_sync` | `school_evo_sync` |
| Credencial | `pacto_set/get_credential` → `vault.secrets` | `evo_set/get_credential` → `vault.secrets` |
| Tela | `/integracao-pacto` → server functions | `/integracao-evo` → **esta API** |
| Carga inicial com prévia | server function | `POST /v1/escolas/{id}/evo/sincronizacoes` |
| Catraca → presença | Edge Function `pacto-webhook` | webhook **ou polling**, nesta API |
| Conciliação diária | pg_cron + Edge Function | **worker** desta API |

**Cada escola é um cliente da Azulia** com a sua conta na EVO (DNS + secret key), o seu plano de API e
a sua cota. Tudo é por `school_id`, exatamente como na Pacto.

**A Tecnofit mora aqui também** (desde 2026-11-02), sob `/v1/escolas/{id}/tecnofit`, com as tabelas
`school_tecnofit_sync` e `tecnofit_*` e a tela `/integracao-tecnofit`. Mesmo `Planejador`, mesmas
travas, mesmas operações de aluno (`RepositorioAzulia`, parametrizado por `Fornecedor`). O que muda está
em `docs/04-api-tecnofit.md`: login com API_KEY + API_SECRET, limite **por minuto e por IP** (um
`LimitadorTecnofit` para todas as escolas), toda rodada completa e em segundo plano, catraca só por
polling. **Escrita só pela documentação**; a migration
(`20261102000000_tecnofit_integracao_por_academia.sql`) foi aplicada em 2026-11-04.

**A Next Fit também** (desde 2026-12-02), sob `/v1/escolas/{id}/nextfit`, com as tabelas
`school_nextfit_sync` e `nextfit_*` e a tela `/integracao-nextfit`. **Só cadastro**: a API Pública da
Next Fit não tem acessos, então não há catraca. Api Key no cabeçalho `X-Api-Key`, "o que é natação"
por **plano** (`ContratoBase`), sem responsável (placeholder), contratos de todos os alunos numa
listagem só. O endereço da API não está no swagger: é editável, mas a chave só vai a
`https://*.nextfit.com.br`. Detalhe em `docs/05-api-nextfit.md`. **Escrita só pelo swagger**: a
migration (`20261202000000_nextfit_integracao_por_academia.sql`) **não está aplicada**.

**O banco é o do Azulia** (`dhpqltasfgcbcmrqokra`), com o modelo que já existe lá. A migration da EVO
fica no repositório do Azulia:
`../REINO_DE_AZULIA/codigo-fonte/plataformaazulia/supabase/migrations/20261006000000_evo_integracao_por_academia.sql`.

Quando o White Label nascer, esta mesma API ganha o suporte a tenants. **Não antecipe isso** — o
desenho anterior (tenant → escola → conexão, Supabase próprio) foi descartado pelo dono em
2026-10-06 e está arquivado em `../_arquivo/white-label-mergulho-2026-10-06.zip`.

---

## 2. Onde está cada coisa

```
src/AzuliaEvo.Core/            sem ASP.NET
  Evo/ClienteEvo.cs            HTTP da EVO: Basic Auth, paginação tudo-ou-falha, cota antes de cada chamada
  Evo/EvoMapeador.cs           DTO da EVO → AlunoEvo / AcessoEvo. Hora de parede, allowlist de situação
  Evo/AcessosLiberados.cs      allowlist da catraca
  Evo/FabricaClienteEvo.cs     ÚNICO lugar onde a secret key sai do cofre
  Azulia/RepositorioAzulia.cs  PostgREST + RPC com service_role, sempre filtrando por school_id
  Conciliacao/Planejador.cs    função pura: o plano criar/desativar/ignorar
  Conciliacao/ServicoDeSincronizacao.cs   orquestra a rodada: Trava A, Trava B, escrita
  Catraca/ProcessadorDeAcesso.cs          passagem → presença (webhook e polling usam o mesmo)
  Catraca/ServicoDePolling.cs             leitura de /entries com marca-d'água
src/AzuliaEvo.Api/
  Seguranca/ExigirAdminAzulia.cs  token de sessão do Supabase + azulia_admins + vendor do grupo (VendorExigido)
  Endpoints/EndpointsEvo.cs       um endpoint por server function da Pacto, mais plano/cota/polling
  Endpoints/EndpointWebhook.cs    POST /webhooks/evo/{token}
  Endpoints/EndpointsTecnofit.cs  os mesmos da EVO menos plano/cota/webhook, mais o acompanhamento da rodada
  Endpoints/EndpointsNextFit.cs   os da Tecnofit menos catraca e unidade; escopo por plano
  Workers/                        conciliação diária (Cronos) e polling da catraca — EVO, Tecnofit e Next Fit (só conciliação)
src/AzuliaEvo.Core/Tecnofit/      a Tecnofit inteira: cliente (login + limitador), mapeador (allowlists),
                                  repositório, sincronização em segundo plano, catraca por polling
src/AzuliaEvo.Core/NextFit/       a Next Fit: cliente (X-Api-Key, host permitido), mapeador (allowlist por
                                  plano), repositório, sincronização em segundo plano. Sem catraca
tests/AzuliaEvo.Tests/            xUnit — nenhum teste fala com a EVO, a Tecnofit ou o Supabase de verdade
verificacao/migration-azulia/     a migration da EVO num Postgres 17 descartável (Docker)
verificacao/migration-tecnofit/   a da Tecnofit, por cima da da EVO, com a reversão
verificacao/migration-nextfit/    a da Next Fit (independente das outras), com a reversão
docs/                             API da EVO, da Tecnofit e da Next Fit, fase de escuta, implantação
```

---

## 3. Armadilhas — cada uma já causou um incidente real na Pacto

1. **Allowlist, nunca blocklist**, para vocabulário do provedor (`AcessosLiberados`,
   `EvoMapeador.SituacoesAtivas`). Na Pacto, `situacao !== "liberado"` recusou 695 passagens válidas
   em silêncio. Vocabulário novo vai ao log com o texto cru; **acrescente à lista**, não afrouxe a
   comparação.
2. **A catraca/webhook não cria aluno, em hipótese nenhuma.** Na Pacto o webhook criou 451 alunos
   indevidos. Quem decide que alguém é aluno é a conciliação, que vê a base inteira.
3. **Hora de parede não vira `DateTime` com fuso.** `class_schedules.start_time` é `time` sem fuso e o
   Supabase roda em UTC: converter desloca a aula em 3 horas. As datas da EVO entram como **texto** e
   são lidas como estão escritas (`EvoMapeador.LerDataHora`).
4. **Identidade pela pessoa (`idMember`), não pelo contrato (`idMemberMembership`)**, que muda na
   renovação (FUNC-33).
5. **Varredura é tudo ou falha** (Trava A). Lista parcial seria lida como "esses alunos saíram". Por
   isso falha é `Resultado<T>`, não exceção, e cota recusada também é falha.
6. **A rodada incremental nunca desativa por ausência.** Ela só vê quem mudou. Só a varredura completa
   (semanal) conclui que alguém sumiu — e só de quem tem vínculo em `evo_student_map`.
7. **`REVOKE … FROM PUBLIC` não basta no Supabase** (SEG-15): toda função que toca segredo leva
   `REVOKE EXECUTE … FROM anon, authenticated` explícito.
8. **Segredo real nunca entra em arquivo do repositório.** `.env` está no `.gitignore`.

---

## 4. Regras do workspace que valem aqui

1. **O banco de produção do Azulia é somente-leitura.** `SELECT` e introspecção, sim. Migration,
   escrita, policy ou grant: **só com pedido explícito do dono**, item a item. A migration da EVO está
   **aplicada em 2026-10-07** (pedido do dono); mudança nova nela vira migration NOVA, validada antes com
   `verificacao/migration-azulia/rodar.sh` (Docker). Reversão: `verificacao/migration-azulia/reverter.sql`.
2. **Teste ativo precisa de autorização escrita.** Chamada real à EVO, à Tecnofit ou à Next Fit é
   teste ativo (Tecnofit e Next Fit não têm ambiente de teste: é sempre a academia real). Teste
   automatizado usa `HandlerFalso`/`EvoFalsa`/`TecnofitFalsa`/`NextFitFalsa`, nunca a API de verdade.
3. **Workers ficam desligados** fora do host de produção (`WORKERS_ATIVOS` ausente). Rodar a API numa
   máquina de desenvolvimento nunca pode, sozinho, disparar a conciliação das escolas.

---

## 5. Convenções

- `net10.0`, nullable e **`TreatWarningsAsErrors`** ligados; `InvariantGlobalization = false`
  (comparamos "Férias" sem acento).
- Nomes em português, como o resto da família de repositórios.
- Mensagem de erro é para a pessoa na tela ou no suporte — e **nunca** carrega PII, query string ou
  corpo de resposta da EVO.

## 6. Antes de dar uma mudança por pronta

```bash
dotnet build      # sem aviso
dotnet test       # 259 testes hoje
bash verificacao/migration-azulia/rodar.sh    # se mexeu na migration da EVO (precisa do Docker)
bash verificacao/migration-tecnofit/rodar.sh  # se mexeu na da Tecnofit
bash verificacao/migration-nextfit/rodar.sh   # se mexeu na da Next Fit
```

Se mexeu na tela do Azulia: `npx tsc --noEmit` e `npx vite build` lá, e a checagem de 360 px da seção
6 do `AGENTS.md` do Azulia.
