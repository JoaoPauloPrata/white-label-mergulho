import { supabase } from "@/lib/supabase";
import { EVO_API_URL } from "@/lib/evo-api";
import type { PlanoPrevia } from "@/components/reino/PactoReconcilePreview";

// -----------------------------------------------------------------------------
// Cliente da integração Tecnofit — a MESMA API .NET da EVO (repositório
// `azulia-integracao-evo`), sob `/v1/escolas/{id}/tecnofit`.
//
// Como na EVO, a tela fala direto com a API: ela guarda a API_KEY e a API_SECRET
// no cofre, fala com a Tecnofit e roda a conciliação diária e a leitura da
// catraca como workers. A autenticação é o token de sessão do Supabase; a API
// confere `azulia_admins` e `schools.integration_vendor = 'tecnofit'`.
//
// Mesmo host da EVO, então o `connect-src` de `public/_headers` já cobre (R8).
// -----------------------------------------------------------------------------

/** Mesma API da EVO — `VITE_EVO_API_URL` aponta as duas para um ambiente de teste. */
export const TECNOFIT_API_URL = EVO_API_URL;

export class ErroTecnofitApi extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
  }

  /** A escola não usa mais a Tecnofit (trocada em /integracoes ou no seletor global). */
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
  if (!TECNOFIT_API_URL) {
    throw new ErroTecnofitApi(
      "A API de integração ainda não está configurada (VITE_EVO_API_URL).",
      0,
    );
  }

  const { data: sess } = await supabase.auth.getSession();
  const token = sess.session?.access_token;
  if (!token) throw new ErroTecnofitApi("Sessão expirada — entre de novo.", 401);

  let resp: Response;
  try {
    resp = await fetch(`${TECNOFIT_API_URL}/v1/escolas/${schoolId}/tecnofit${caminho}`, {
      method: metodo,
      headers: {
        Authorization: `Bearer ${token}`,
        ...(corpo !== undefined ? { "Content-Type": "application/json" } : {}),
      },
      body: corpo !== undefined ? JSON.stringify(corpo) : undefined,
    });
  } catch {
    throw new ErroTecnofitApi("Não foi possível falar com a API de integração agora.", 0);
  }

  const json = (await resp.json().catch(() => null)) as { error?: string } | null;
  if (!resp.ok) {
    throw new ErroTecnofitApi(
      json?.error ?? `A API de integração respondeu HTTP ${resp.status}.`,
      resp.status,
    );
  }
  return json as T;
}

// ── Tipos — espelham `TelaTecnofit.MontarAsync` da API ────────────────────────

export type EventoTecnofit = {
  id: string;
  recebidoEm: string;
  origem: "polling" | "webhook";
  tipo: string;
  idExterno: string | null;
  aluno: string | null;
  status: "processed" | "duplicate" | "ignored" | "error";
  detalhe: string | null;
};

export type StatusRodada = "running" | "ok" | "partial" | "paused" | "error";

export type RodadaTecnofit = {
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

export type ConfigTecnofit = {
  configurada: boolean;
  apiBaseUrl: string;
  chaveUltimos4: string | null;
  chaveDesde: string | null;
  unidade: { id: number; nome: string | null } | null;
  conexaoOk: boolean | null;
  conexaoEm: string | null;
  alunosVisiveis: number | null;

  polling: {
    intervaloMinutos: number;
    janelaInicio: string;
    janelaFim: string;
    ultimaLeitura: string | null;
    lidoAte: string | null;
    leiturasPorDia: number;
  };

  catracaAtiva: boolean;
  presencaAutomaticaAtiva: boolean;
  reconciliacaoAtiva: boolean;
  pausadaEm: string | null;
  pausadaPorque: string | null;
  limiteDesativacaoPct: number;

  modalidades: { id: number; nome: string }[];
  filtroIdadeAtivo: boolean;
  filtroIdadeMaxima: number | null;
  ultimaConciliacao: string | null;
  ultimaVarreduraCompleta: string | null;

  eventos: EventoTecnofit[];
  eventos24h: { total: number; processados: number; ignorados: number; erros: number };
  rodadas: RodadaTecnofit[];
  /** A rodada que está rodando agora nesta API, com o que ela está fazendo. */
  rodadaEmAndamento: { id: string; tipo: RodadaTecnofit["tipo"]; progresso: string | null } | null;
  alunosNaAzulia: number;
  alunosVinculados: number;
};

type ComConfig<R = undefined> = R extends undefined
  ? { config: ConfigTecnofit }
  : { config: ConfigTecnofit; resultado: R };

export type UnidadeTecnofit = { id: number; nome: string };
export type ModalidadeTecnofit = {
  id: number;
  nome: string;
  descricao: string | null;
  /** Quantos planos (contratos à venda ou não) liberam esta modalidade. */
  planos: number;
};

/** `GET /sincronizacoes/{id}` — a rodada em segundo plano, até terminar. */
export type AcompanhamentoRodada = {
  id: string;
  tipo: RodadaTecnofit["tipo"];
  status: StatusRodada;
  progresso: string | null;
  aplicada: boolean;
  mensagem: string | null;
  requisicoes: number;
  plano: (PlanoPrevia & { linksToFix: number; listed: number }) | null;
};

// ── Chamadas — uma por endpoint de `EndpointsTecnofit` ────────────────────────

export const tecnofitApi = {
  obter: (s: string) => chamar<ComConfig>(s, "GET", ""),

  salvarCredencial: (
    s: string,
    c: {
      apiKey?: string;
      apiSecret?: string;
      companyId: number | null;
      companyName: string | null;
    },
  ) => chamar<ComConfig>(s, "PUT", "/credencial", c),

  descobrirUnidades: (s: string, c: { apiKey?: string; apiSecret?: string }) =>
    chamar<{ unidades: UnidadeTecnofit[] }>(s, "POST", "/unidades", c),

  testar: (s: string) =>
    chamar<ComConfig<{ ok: true; alunosVisiveis: number } | { ok: false; erro: string }>>(
      s,
      "POST",
      "/teste",
    ),

  listarModalidades: (s: string) =>
    chamar<{ modalidades: ModalidadeTecnofit[] }>(s, "GET", "/modalidades"),

  salvarModalidades: (s: string, modalidades: { id: number; nome: string }[]) =>
    chamar<ComConfig>(s, "PUT", "/modalidades", { modalidades }),

  salvarFiltroIdade: (s: string, ativo: boolean, idadeMaxima: number | null) =>
    chamar<ComConfig>(s, "PUT", "/filtro-idade", { ativo, idadeMaxima }),

  salvarLimite: (s: string, pct: number) =>
    chamar<ComConfig>(s, "PUT", "/limite-desativacao", { pct }),

  salvarPolling: (
    s: string,
    p: { intervaloMinutos: number; janelaInicio: string; janelaFim: string },
  ) => chamar<ComConfig>(s, "PUT", "/polling", p),

  catraca: (s: string, ativa: boolean) => chamar<ComConfig>(s, "PUT", "/catraca", { ativa }),
  presencaAutomatica: (s: string, ativa: boolean) =>
    chamar<ComConfig>(s, "PUT", "/presenca-automatica", { ativa }),
  reconciliacao: (s: string, ativa: boolean) =>
    chamar<ComConfig>(s, "PUT", "/reconciliacao", { ativa }),

  /** Dispara a rodada em segundo plano e devolve o id para acompanhar. */
  sincronizar: (s: string, aplicar: boolean) =>
    chamar<ComConfig<{ rodadaId: string }>>(s, "POST", "/sincronizacoes", { aplicar }),

  rodada: (s: string, rodadaId: string) =>
    chamar<AcompanhamentoRodada>(s, "GET", `/sincronizacoes/${rodadaId}`),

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
};

/**
 * Espera a rodada terminar, consultando a cada `intervaloMs`. `aoProgredir`
 * recebe o texto de progresso da API ("contratos: 120 de 480"). Para quando o
 * `sinal` é abortado (a tela foi fechada ou a escola trocou).
 */
export async function acompanharRodada(
  schoolId: string,
  rodadaId: string,
  aoProgredir: (progresso: string | null) => void,
  sinal: AbortSignal,
  intervaloMs = 2500,
): Promise<AcompanhamentoRodada | null> {
  while (!sinal.aborted) {
    const r = await tecnofitApi.rodada(schoolId, rodadaId);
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
