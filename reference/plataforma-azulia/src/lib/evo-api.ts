import { supabase } from "@/lib/supabase";
import type { PlanoPrevia } from "@/components/reino/PactoReconcilePreview";

// -----------------------------------------------------------------------------
// Cliente da API de integração EVO (.NET, repositório `azulia-integracao-evo`).
//
// Diferente da Pacto, a EVO não tem server function nem Edge Function: a tela
// fala direto com a API, que guarda a secret key no cofre, fala com a EVO e roda
// a conciliação diária e a leitura da catraca como workers.
//
// Autenticação: o token de sessão do Supabase, em `Authorization: Bearer`. A API
// valida o token no próprio Auth do Supabase e confere `azulia_admins` e
// `schools.integration_vendor = 'evo'` — as mesmas duas checagens de
// `exigirAdminAzulia`/`exigirVendorPacto`. Nenhuma chave da API vive no navegador.
//
// A origem desta API precisa estar no `connect-src` de `public/_headers` (R8).
// -----------------------------------------------------------------------------

/**
 * Endereço da API (Fly.io, app `azulia-integracao-evo`). Fixo no código, como o
 * cliente do Supabase em `src/lib/supabase.ts`; `VITE_EVO_API_URL` no build só
 * existe para apontar um ambiente de teste para outra API.
 */
export const EVO_API_URL: string = String(
  import.meta.env.VITE_EVO_API_URL || "https://azulia-integracao-evo.fly.dev",
).replace(/\/+$/, "");

export class ErroEvoApi extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
  }

  /** A escola não usa mais a EVO (trocada em /integracoes ou no seletor global). */
  get vendorTrocado() {
    return this.status === 409 && this.message === "VENDOR_MISMATCH";
  }
}

async function chamar<T>(
  schoolId: string,
  metodo: string,
  caminho: string,
  corpo?: unknown,
): Promise<T> {
  if (!EVO_API_URL) {
    throw new ErroEvoApi(
      "A API de integração EVO ainda não está configurada (VITE_EVO_API_URL).",
      0,
    );
  }

  const { data: sess } = await supabase.auth.getSession();
  const token = sess.session?.access_token;
  if (!token) throw new ErroEvoApi("Sessão expirada — entre de novo.", 401);

  let resp: Response;
  try {
    resp = await fetch(`${EVO_API_URL}/v1/escolas/${schoolId}/evo${caminho}`, {
      method: metodo,
      headers: {
        Authorization: `Bearer ${token}`,
        ...(corpo !== undefined ? { "Content-Type": "application/json" } : {}),
      },
      body: corpo !== undefined ? JSON.stringify(corpo) : undefined,
    });
  } catch {
    throw new ErroEvoApi("Não foi possível falar com a API de integração agora.", 0);
  }

  const json = (await resp.json().catch(() => null)) as { error?: string } | null;
  if (!resp.ok) {
    throw new ErroEvoApi(
      json?.error ?? `A API de integração respondeu HTTP ${resp.status}.`,
      resp.status,
    );
  }
  return json as T;
}

// ── Tipos — espelham `TelaEvo.MontarAsync` da API ─────────────────────────────

export type PlanoApiEvo = "plus" | "pro";
export type ModoCatraca = "polling" | "webhook";

export type EventoEvo = {
  id: string;
  recebidoEm: string;
  origem: "webhook" | "polling";
  tipo: string;
  idExterno: string | null;
  aluno: string | null;
  status: "processed" | "duplicate" | "ignored" | "error";
  detalhe: string | null;
};

export type RodadaEvo = {
  id: string;
  tipo: "preview" | "initial_load" | "reconciliation" | "full_sweep" | "manual";
  status: "running" | "ok" | "partial" | "paused" | "error";
  inicio: string;
  fim: string | null;
  listados: number;
  criados: number;
  desativados: number;
  semMudanca: number;
  ignorados: number;
  aplicada: boolean;
  mensagem: string | null;
  requisicoes: number;
};

export type ConfigEvo = {
  configurada: boolean;
  dns: string | null;
  apiBaseUrl: string;
  chaveUltimos4: string | null;
  chaveDesde: string | null;
  unidade: { id: number; nome: string | null } | null;
  conexaoOk: boolean | null;
  conexaoEm: string | null;
  alunosVisiveis: number | null;

  plano: PlanoApiEvo;
  modoCatraca: ModoCatraca;
  polling: {
    intervaloMinutos: number;
    janelaInicio: string;
    janelaFim: string;
    ultimaLeitura: string | null;
    lidoAte: string | null;
    requisicoesPorDia: number;
  };

  catracaAtiva: boolean;
  presencaAutomaticaAtiva: boolean;
  reconciliacaoAtiva: boolean;
  pausadaEm: string | null;
  pausadaPorque: string | null;
  limiteDesativacaoPct: number;

  grupos: { id: number; nome: string }[];
  filtroIdadeAtivo: boolean;
  filtroIdadeMaxima: number | null;
  ultimaConciliacao: string | null;
  ultimaVarreduraCompleta: string | null;

  cota: {
    dia: number;
    mes: number;
    limiteDia: number | null;
    limiteMes: number | null;
    oficialRequisicoes: number | null;
    oficialEm: string | null;
  };

  webhook: {
    tokenPrefixo: string | null;
    tokenCriadoEm: string | null;
    gracaAte: string | null;
    registradoNaEvo: boolean;
  };

  eventos: EventoEvo[];
  eventos24h: { total: number; processados: number; ignorados: number; erros: number };
  rodadas: RodadaEvo[];
  alunosNaAzulia: number;
  alunosVinculados: number;
};

type ComConfig<R = undefined> = R extends undefined
  ? { config: ConfigEvo }
  : { config: ConfigEvo; resultado: R };

export type UnidadeEvo = { id: number; nome: string };
export type GrupoAtividadeEvo = { id: number; nome: string; atividades: number };

export type ResultadoSincronizacao = {
  status: RodadaEvo["status"];
  aplicada: boolean;
  mensagem: string | null;
  erros: string[];
  requisicoes: number;
  plano: (PlanoPrevia & { linksToFix: number; listed: number }) | null;
};

// ── Chamadas — uma por endpoint de `EndpointsEvo` ─────────────────────────────

export const evoApi = {
  obter: (s: string) => chamar<ComConfig>(s, "GET", ""),

  salvarCredencial: (
    s: string,
    c: { dns: string; secretKey?: string; branchId: number | null; branchName: string | null },
  ) => chamar<ComConfig>(s, "PUT", "/credencial", c),

  descobrirUnidades: (s: string, c: { dns?: string; secretKey?: string }) =>
    chamar<{ unidades: UnidadeEvo[] }>(s, "POST", "/unidades", c),

  testar: (s: string) =>
    chamar<
      ComConfig<{ ok: true; alunosVisiveis: number; noTeto: boolean } | { ok: false; erro: string }>
    >(s, "POST", "/teste"),

  listarGrupos: (s: string) =>
    chamar<{ grupos: GrupoAtividadeEvo[] }>(s, "GET", "/grupos-atividade"),

  salvarGrupos: (s: string, grupos: { id: number; nome: string }[]) =>
    chamar<ComConfig>(s, "PUT", "/grupos-atividade", { grupos }),

  salvarPlano: (s: string, plano: PlanoApiEvo, modoCatraca: ModoCatraca) =>
    chamar<ComConfig>(s, "PUT", "/plano", { plano, modoCatraca }),

  salvarPolling: (
    s: string,
    p: { intervaloMinutos: number; janelaInicio: string; janelaFim: string },
  ) => chamar<ComConfig>(s, "PUT", "/polling", p),

  salvarFiltroIdade: (s: string, ativo: boolean, idadeMaxima: number | null) =>
    chamar<ComConfig>(s, "PUT", "/filtro-idade", { ativo, idadeMaxima }),

  salvarLimite: (s: string, pct: number) =>
    chamar<ComConfig>(s, "PUT", "/limite-desativacao", { pct }),

  catraca: (s: string, ativa: boolean) => chamar<ComConfig>(s, "PUT", "/catraca", { ativa }),
  presencaAutomatica: (s: string, ativa: boolean) =>
    chamar<ComConfig>(s, "PUT", "/presenca-automatica", { ativa }),
  reconciliacao: (s: string, ativa: boolean) =>
    chamar<ComConfig>(s, "PUT", "/reconciliacao", { ativa }),

  gerarWebhook: (
    s: string,
    o: { rotacionar: boolean; registrarNaEvo: boolean; eventType?: string },
  ) => chamar<ComConfig<{ url: string; avisoEvo: string | null }>>(s, "POST", "/webhook", o),

  revogarWebhook: (s: string) => chamar<ComConfig>(s, "DELETE", "/webhook"),

  sincronizar: (s: string, aplicar: boolean) =>
    chamar<ComConfig<ResultadoSincronizacao>>(s, "POST", "/sincronizacoes", { aplicar }),

  retomar: (s: string) => chamar<ComConfig>(s, "POST", "/retomar"),

  lerCatracaAgora: (s: string) =>
    chamar<
      ComConfig<{
        ok: boolean;
        erro: string | null;
        lidas: number;
        porStatus: Record<string, number>;
      }>
    >(s, "POST", "/catraca/ler-agora"),

  atualizarConsumo: (s: string) =>
    chamar<ComConfig<{ requisicoes: number | null; custo: number | null }>>(s, "GET", "/consumo"),
};
