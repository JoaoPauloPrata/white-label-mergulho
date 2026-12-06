import { supabase } from "@/lib/supabase";
import { EVO_API_URL } from "@/lib/evo-api";
import type { PlanoPrevia } from "@/components/reino/PactoReconcilePreview";

// -----------------------------------------------------------------------------
// Cliente da integração Next Fit — a MESMA API .NET da EVO e da Tecnofit
// (repositório `azulia-integracao-evo`), sob `/v1/escolas/{id}/nextfit`.
//
// Como na Tecnofit, a tela fala direto com a API: ela guarda a Api Key no cofre,
// fala com a Next Fit e roda a conciliação diária como worker. Não há catraca — a
// API Pública da Next Fit não tem acessos. A autenticação é o token de sessão do
// Supabase; a API confere `azulia_admins` e `schools.integration_vendor = 'nextfit'`.
//
// Mesmo host da EVO, então o `connect-src` de `public/_headers` já cobre (R8).
// -----------------------------------------------------------------------------

/** Mesma API da EVO — `VITE_EVO_API_URL` aponta todas para um ambiente de teste. */
export const NEXTFIT_API_URL = EVO_API_URL;

export class ErroNextFitApi extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
  }

  /** A escola não usa mais a Next Fit (trocada em /integracoes ou no seletor global). */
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
  if (!NEXTFIT_API_URL) {
    throw new ErroNextFitApi("A API de integração ainda não está configurada (VITE_EVO_API_URL).", 0);
  }

  const { data: sess } = await supabase.auth.getSession();
  const token = sess.session?.access_token;
  if (!token) throw new ErroNextFitApi("Sessão expirada — entre de novo.", 401);

  let resp: Response;
  try {
    resp = await fetch(`${NEXTFIT_API_URL}/v1/escolas/${schoolId}/nextfit${caminho}`, {
      method: metodo,
      headers: {
        Authorization: `Bearer ${token}`,
        ...(corpo !== undefined ? { "Content-Type": "application/json" } : {}),
      },
      body: corpo !== undefined ? JSON.stringify(corpo) : undefined,
    });
  } catch {
    throw new ErroNextFitApi("Não foi possível falar com a API de integração agora.", 0);
  }

  const json = (await resp.json().catch(() => null)) as { error?: string } | null;
  if (!resp.ok) {
    throw new ErroNextFitApi(
      json?.error ?? `A API de integração respondeu HTTP ${resp.status}.`,
      resp.status,
    );
  }
  return json as T;
}

// ── Tipos — espelham `TelaNextFit.MontarAsync` da API ─────────────────────────

export type StatusRodada = "running" | "ok" | "partial" | "paused" | "error";

export type RodadaNextFit = {
  id: string;
  tipo: "preview" | "initial_load" | "full_sweep" | "manual";
  status: StatusRodada;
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

export type ConfigNextFit = {
  configurada: boolean;
  apiBaseUrl: string;
  chaveUltimos4: string | null;
  chaveDesde: string | null;
  conexaoOk: boolean | null;
  conexaoEm: string | null;
  alunosVisiveis: number | null;

  reconciliacaoAtiva: boolean;
  pausadaEm: string | null;
  pausadaPorque: string | null;
  limiteDesativacaoPct: number;

  /** Os planos (ContratoBase) marcados como natação. */
  planos: { id: number; nome: string }[];
  filtroIdadeAtivo: boolean;
  filtroIdadeMaxima: number | null;
  ultimaConciliacao: string | null;
  ultimaVarreduraCompleta: string | null;

  rodadas: RodadaNextFit[];
  /** A rodada que está rodando agora nesta API, com o que ela está fazendo. */
  rodadaEmAndamento: { id: string; tipo: RodadaNextFit["tipo"]; progresso: string | null } | null;
  alunosNaAzulia: number;
  alunosVinculados: number;
};

type ComConfig<R = undefined> = R extends undefined
  ? { config: ConfigNextFit }
  : { config: ConfigNextFit; resultado: R };

export type PlanoNextFit = {
  id: number;
  nome: string;
  /** Plano que a academia não vende mais — ainda pode ser o contrato vigente de alguém. */
  inativo: boolean;
};

/** `GET /sincronizacoes/{id}` — a rodada em segundo plano, até terminar. */
export type AcompanhamentoRodada = {
  id: string;
  tipo: RodadaNextFit["tipo"];
  status: StatusRodada;
  progresso: string | null;
  aplicada: boolean;
  mensagem: string | null;
  requisicoes: number;
  plano: (PlanoPrevia & { linksToFix: number; listed: number }) | null;
};

// ── Chamadas — uma por endpoint de `EndpointsNextFit` ─────────────────────────

export const nextFitApi = {
  obter: (s: string) => chamar<ComConfig>(s, "GET", ""),

  salvarCredencial: (s: string, c: { apiKey?: string; apiBaseUrl: string }) =>
    chamar<ComConfig>(s, "PUT", "/credencial", c),

  testar: (s: string) =>
    chamar<ComConfig<{ ok: true; alunosVisiveis: number } | { ok: false; erro: string }>>(
      s,
      "POST",
      "/teste",
    ),

  listarPlanos: (s: string) => chamar<{ planos: PlanoNextFit[] }>(s, "GET", "/planos"),

  salvarPlanos: (s: string, planos: { id: number; nome: string }[]) =>
    chamar<ComConfig>(s, "PUT", "/planos", { planos }),

  salvarFiltroIdade: (s: string, ativo: boolean, idadeMaxima: number | null) =>
    chamar<ComConfig>(s, "PUT", "/filtro-idade", { ativo, idadeMaxima }),

  salvarLimite: (s: string, pct: number) =>
    chamar<ComConfig>(s, "PUT", "/limite-desativacao", { pct }),

  reconciliacao: (s: string, ativa: boolean) =>
    chamar<ComConfig>(s, "PUT", "/reconciliacao", { ativa }),

  /** Dispara a rodada em segundo plano e devolve o id para acompanhar. */
  sincronizar: (s: string, aplicar: boolean) =>
    chamar<ComConfig<{ rodadaId: string }>>(s, "POST", "/sincronizacoes", { aplicar }),

  rodada: (s: string, rodadaId: string) =>
    chamar<AcompanhamentoRodada>(s, "GET", `/sincronizacoes/${rodadaId}`),

  retomar: (s: string) => chamar<ComConfig>(s, "POST", "/retomar"),
};

/**
 * Espera a rodada terminar, consultando a cada `intervaloMs`. `aoProgredir`
 * recebe o texto de progresso da API ("lista de contratos"). Para quando o
 * `sinal` é abortado (a tela foi fechada ou a escola trocou).
 */
export async function acompanharRodada(
  schoolId: string,
  rodadaId: string,
  aoProgredir: (progresso: string | null) => void,
  sinal: AbortSignal,
  intervaloMs = 2000,
): Promise<AcompanhamentoRodada | null> {
  while (!sinal.aborted) {
    const r = await nextFitApi.rodada(schoolId, rodadaId);
    if (r.status !== "running") return r;
    aoProgredir(r.progresso);
    await new Promise<void>((ok) => {
      const t = setTimeout(ok, intervaloMs);
      sinal.addEventListener("abort", () => {
        clearTimeout(t);
        ok();
      });
    });
  }
  return null;
}
