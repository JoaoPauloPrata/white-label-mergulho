# Código de referência (congelado)

Material trazido de `C:\Users\Joao\Desktop\REINO_DE_AZULIA` em 2026-12-03 para servir de base ao
porte das integrações para o AzuliaWhiteLabel. **Não é código deste produto.**

- **Não compila nem entra na solution** (`AzuliaWhiteLabel.sln` não referencia nada daqui).
- **Não editar.** É a fotografia de como as integrações funcionam hoje no Azulia. O porte é feito em
  `src/`, feature a feature, seguindo a skill `clean-architecture-dapper` (inglês, Dapper, `tenant_id`,
  um caso de uso por classe, migrations em `db/migrations/`).
- **As regras de lá não valem aqui.** Nomes em português, PostgREST com `service_role`, Edge
  Functions, server functions do TanStack Start e `pg_cron` chamando HTTP são decisões do Azulia. Por
  isso, o `CLAUDE.md` da EVO foi renomeado para `CLAUDE.original.md`, para não ser carregado como
  instrução. O `AGENTS.md` dela continua intacto como documentação.
- **O que vale aproveitar** são as regras de negócio e as armadilhas, cada uma vinda de um incidente
  real. Estão em `azulia-integracao-evo/AGENTS.md` §3: allowlist em vez de blocklist, catraca nunca cria
  aluno, hora de parede sem fuso, identidade pela pessoa e não pelo contrato, Trava A (varredura tudo ou
  falha), Trava B (limite de desativação), segredo por cliente fora de coluna legível.

## Conteúdo

### `azulia-integracao-evo/`

O repositório inteiro da API .NET de integração (EVO/W12, Tecnofit e Next Fit), no commit `968ba54`,
sem `.git`, `bin/`, `obj/` e `.env`. Inclui os 259 testes, os documentos das APIs dos provedores
(`docs/`) e os scripts de verificação das migrations em Docker (`verificacao/`; os `.sql` vazios lá são
pontos de montagem preenchidos pelo `rodar.sh`).

### `plataforma-azulia/`

Recorte do código-fonte da plataforma (`REINO_DE_AZULIA/codigo-fonte/plataformaazulia`), com os
caminhos originais preservados:

| Caminho | O quê |
|---|---|
| `src/lib/pacto-*.functions.ts`, `src/lib/students-bulk.functions.ts` | Integração Pacto: credencial, carga inicial e o reconciliador único (`reconcilePactoImport`) |
| `src/lib/integracoes*.ts` | Catálogo de fornecedores (`integration_vendor`) e funções comuns |
| `src/lib/{evo,tecnofit,nextfit}-api.ts` | Clientes do frontend para a API .NET acima |
| `src/routes/_app.integracao-*.tsx`, `src/components/reino/PactoReconcilePreview.tsx` | Telas de integração das quatro (referência de fluxo, não de visual) |
| `supabase/functions/pacto-*` | Webhook e conciliação diária da Pacto (Edge Functions, que **não** serão usadas aqui) |
| `supabase/migrations/` | Migrations de Pacto, EVO, Tecnofit, Next Fit, presença por catraca e alunos inativos |
| `supabase/migrations-manual/20260716_pacto_sync.sql` | O modelo anterior da Pacto (chave global), substituído pela integração por academia |
| `docs/auditoria/integracao-pacto-estado.md` | Histórico e estado da integração Pacto |

### Fora daqui de propósito

- `REINO_DE_AZULIA/APIPACTO.postman_collection.json`: contém o que parecem ser credenciais reais da
  Pacto. Se for útil, trazer uma versão sem os valores.
