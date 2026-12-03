import { createServerFn } from "@tanstack/react-start";
import type { SupabaseClient } from "@supabase/supabase-js";

// -----------------------------------------------------------------------------
// Credencial e webhook da Pacto, por academia (cenas 02 a 05 do relatório).
//
// Três coisas que estas funções garantem e que a tela não conseguiria sozinha:
//
//   1. A chave da Pacto nunca volta ao navegador. Ela entra uma vez, vai para
//      `vault.secrets` pela função `pacto_set_credential` e daí em diante a tela
//      só vê os quatro últimos dígitos e a data. Isso encerra o SEG-14: cada
//      academia tem a sua chave, em vez de uma única chave para a plataforma.
//   2. "Testar conexão" devolve `{ok, alunosVisiveis}` e **nada mais**. O corpo
//      da resposta da Pacto não atravessa: ele pode ecoar dados de aluno ou o
//      próprio cabeçalho de autenticação para dentro do navegador.
//   3. O token do webhook aparece em claro uma única vez, no retorno de
//      `gerarWebhookToken`. O banco guarda `sha256(token)` — nem o suporte da
//      Azulia recupera essa URL depois.
// -----------------------------------------------------------------------------

export const PACTO_BASE_PADRAO = "https://apigw.pactosolucoes.com.br";

/** Prefixo do token, para a academia reconhecer o endereço na tela. */
const PREFIXO_TOKEN = "azw_";

/** Rotação: o token antigo continua valendo por este tempo (cena 04). */
const GRACA_ROTACAO_MS = 48 * 60 * 60 * 1000;

export type Autorizacao = { ok: true; userId: string } | { ok: false; erro: string };

/** Reaproveitada pela carga inicial (`pacto-carga-inicial.functions.ts`) — não duplicar. */
export async function exigirAdminAzulia(
  admin: SupabaseClient,
  accessToken: string,
): Promise<Autorizacao> {
  const { data: userData, error: userErr } = await admin.auth.getUser(accessToken);
  if (userErr || !userData?.user) {
    return { ok: false, erro: `auth: ${userErr?.message ?? "sessão inválida"}` };
  }
  const { data: adminRow, error: adminErr } = await admin
    .from("azulia_admins")
    .select("id")
    .eq("id", userData.user.id)
    .maybeSingle();
  if (adminErr) return { ok: false, erro: `azulia_admins: ${adminErr.message}` };
  if (!adminRow) return { ok: false, erro: "Acesso negado" };
  return { ok: true, userId: String(userData.user.id) };
}

/**
 * A escolha do sistema (`schools.integration_vendor`) é a fronteira real —
 * `/integracoes` decide, esta tela só executa. Sem esta checagem, trocar de
 * escola no seletor global mantém a tela da Pacto de pé para uma escola que
 * nunca escolheu a Pacto (ela só mostraria "não configurada" em vez de sumir).
 *
 * Reaproveitada pela carga inicial (`pacto-carga-inicial.functions.ts`) — não duplicar.
 */
export async function exigirVendorPacto(
  admin: SupabaseClient,
  schoolId: string,
): Promise<{ ok: true } | { ok: false; erro: string }> {
  const { data: escola, error } = await admin
    .from("schools")
    .select("integration_vendor")
    .eq("id", schoolId)
    .maybeSingle();
  if (error) return { ok: false, erro: `schools: ${error.message}` };
  if (!escola || escola.integration_vendor !== "pacto") {
    return { ok: false, erro: "VENDOR_MISMATCH" };
  }
  return { ok: true };
}

function validarBase(input: { accessToken?: unknown; school_id?: unknown }) {
  const accessToken = String(input?.accessToken ?? "").trim();
  const school_id = String(input?.school_id ?? "").trim();
  if (!accessToken) throw new Error("Sessão inválida");
  if (!/^[0-9a-f-]{36}$/i.test(school_id)) throw new Error("school_id inválido");
  return { accessToken, school_id };
}

/** sha256 em hexadecimal, pela Web Crypto — disponível no runtime do Worker. */
async function sha256Hex(texto: string): Promise<string> {
  const bytes = new TextEncoder().encode(texto);
  const hash = await crypto.subtle.digest("SHA-256", bytes);
  return Array.from(new Uint8Array(hash))
    .map((b) => b.toString(16).padStart(2, "0"))
    .join("");
}

/** Token de webhook: 32 bytes de aleatoriedade do sistema, em base64url. */
function novoToken(): string {
  const bytes = new Uint8Array(32);
  crypto.getRandomValues(bytes);
  let bin = "";
  for (const b of bytes) bin += String.fromCharCode(b);
  const b64 = btoa(bin).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
  return `${PREFIXO_TOKEN}${b64}`;
}

// -----------------------------------------------------------------------------
// Leitura do estado
// -----------------------------------------------------------------------------

export type EventoWebhook = {
  id: string;
  received_at: string;
  event_type: string;
  external_id: string | null;
  student_name: string | null;
  status: string;
  detail: string | null;
};

export type ConfigPacto = {
  configurada: boolean;
  empresaId: number | null;
  apiBaseUrl: string;
  chaveUltimos4: string | null;
  chaveDesde: string | null;
  conexaoOk: boolean | null;
  conexaoEm: string | null;
  alunosVisiveis: number | null;
  webhookAtivo: boolean;
  reconciliacaoAtiva: boolean;
  /** Presença automática pela catraca da Pacto (2026-09-27). */
  presencaAutomaticaAtiva: boolean;
  pausadaEm: string | null;
  pausadaPorque: string | null;
  /** Nomes de modalidade (como a Pacto devolve) que contam para a carga inicial. */
  modalidadesSelecionadas: string[];
  /** Filtro de idade máxima (2026-08-25) — afeta só matrícula NOVA, nunca desativa quem já existe. */
  filtroIdadeAtivo: boolean;
  filtroIdadeMaxima: number | null;
  /** Prefixo do token vigente, para a tela mostrar `…/azw_7f3a••••`. */
  tokenPrefixo: string | null;
  tokenCriadoEm: string | null;
  /** Token anterior ainda em janela de graça, se houver rotação em curso. */
  gracaAte: string | null;
  eventos: EventoWebhook[];
  eventos24h: { total: number; processados: number; ignorados: number; erros: number };
  /** Alunos da academia que já existem na Azulia — contexto da carga inicial. */
  alunosNaAzulia: number;
};

type ResultadoConfig = { ok: true; config: ConfigPacto } | { ok: false; error: string };

async function montarConfig(admin: SupabaseClient, schoolId: string): Promise<ConfigPacto> {
  const [syncRes, tokenRes, eventosRes, alunosRes] = await Promise.all([
    admin
      .from("school_pacto_sync")
      .select(
        "empresa_id, api_base_url, api_key_last4, api_key_set_at, connection_ok, " +
          "connection_checked_at, connection_students_visible, webhook_active, " +
          "reconciliation_active, auto_attendance_active, paused_at, paused_reason, " +
          "modalidades_selecionadas, " +
          "age_filter_active, age_filter_max_age",
      )
      .eq("school_id", schoolId)
      .maybeSingle(),
    admin
      .from("pacto_webhook_tokens")
      .select("token_prefix, created_at, revoked_at, grace_until")
      .eq("school_id", schoolId)
      .is("revoked_at", null)
      .order("created_at", { ascending: false })
      .limit(2),
    admin
      .from("pacto_webhook_events")
      .select("id, received_at, event_type, external_id, student_name, status, detail")
      .eq("school_id", schoolId)
      .order("received_at", { ascending: false })
      .limit(25),
    admin
      .from("students")
      .select("id", { count: "exact", head: true })
      .eq("school_id", schoolId)
      .eq("is_active", true),
  ]);

  const sync = syncRes.data as Record<string, unknown> | null;
  const tokens = (tokenRes.data ?? []) as Array<Record<string, unknown>>;
  // O primeiro é o vigente; o segundo, se existir, é o antigo em janela de graça.
  const vigente = tokens[0] ?? null;
  const anterior = tokens[1] ?? null;

  const eventos = eventosRes.data as unknown as EventoWebhook[];
  const corte = Date.now() - 24 * 60 * 60 * 1000;
  const ultimas24h = eventos.filter((e) => new Date(e.received_at).getTime() >= corte);

  return {
    configurada: Boolean(sync?.api_key_last4),
    empresaId: (sync?.empresa_id as number | null) ?? null,
    apiBaseUrl: (sync?.api_base_url as string | null) ?? PACTO_BASE_PADRAO,
    chaveUltimos4: (sync?.api_key_last4 as string | null) ?? null,
    chaveDesde: (sync?.api_key_set_at as string | null) ?? null,
    conexaoOk: (sync?.connection_ok as boolean | null) ?? null,
    conexaoEm: (sync?.connection_checked_at as string | null) ?? null,
    alunosVisiveis: (sync?.connection_students_visible as number | null) ?? null,
    webhookAtivo: Boolean(sync?.webhook_active),
    reconciliacaoAtiva: Boolean(sync?.reconciliation_active),
    presencaAutomaticaAtiva: Boolean(sync?.auto_attendance_active),
    pausadaEm: (sync?.paused_at as string | null) ?? null,
    pausadaPorque: (sync?.paused_reason as string | null) ?? null,
    modalidadesSelecionadas: (sync?.modalidades_selecionadas as string[] | null) ?? [],
    filtroIdadeAtivo: Boolean(sync?.age_filter_active),
    filtroIdadeMaxima: (sync?.age_filter_max_age as number | null) ?? null,
    tokenPrefixo: (vigente?.token_prefix as string | null) ?? null,
    tokenCriadoEm: (vigente?.created_at as string | null) ?? null,
    gracaAte: (anterior?.grace_until as string | null) ?? null,
    eventos,
    eventos24h: {
      total: ultimas24h.length,
      processados: ultimas24h.filter((e) => e.status === "processed").length,
      ignorados: ultimas24h.filter((e) => e.status === "ignored" || e.status === "duplicate")
        .length,
      erros: ultimas24h.filter((e) => e.status === "error").length,
    },
    alunosNaAzulia: alunosRes.count ?? 0,
  };
}

export const getConfigPacto = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string }) => validarBase(input))
  .handler(async ({ data }): Promise<ResultadoConfig> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    return { ok: true, config: await montarConfig(admin, data.school_id) };
  });

// -----------------------------------------------------------------------------
// Credencial
// -----------------------------------------------------------------------------

export const salvarCredencialPacto = createServerFn({ method: "POST" })
  .inputValidator(
    (input: {
      accessToken: string;
      school_id: string;
      empresa_id: number | string;
      api_base_url?: string;
      secret?: string;
    }) => {
      const base = validarBase(input);
      const empresa_id = Number(input?.empresa_id);
      if (!Number.isInteger(empresa_id) || empresa_id <= 0) {
        throw new Error("Código da unidade (empresaId) inválido");
      }
      const api_base_url = String(input?.api_base_url ?? PACTO_BASE_PADRAO).trim();
      if (!/^https:\/\/[a-z0-9.-]+$/i.test(api_base_url)) {
        throw new Error("Base da API inválida");
      }
      // Vazio significa "mantenha a chave que já está no cofre" — a tela usa isso
      // quando o admin só corrige o empresaId.
      const secret = String(input?.secret ?? "").trim();
      return { ...base, empresa_id, api_base_url, secret };
    },
  )
  .handler(async ({ data }): Promise<ResultadoConfig> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    if (data.secret) {
      // A chave só existe em memória aqui; quem a grava é a função do cofre.
      const { error } = await admin.rpc("pacto_set_credential", {
        p_school_id: data.school_id,
        p_empresa_id: data.empresa_id,
        p_api_base_url: data.api_base_url,
        p_secret: data.secret,
      });
      if (error) return { ok: false, error: `cofre: ${error.message}` };
    } else {
      const { data: existente } = await admin
        .from("school_pacto_sync")
        .select("secret_id")
        .eq("school_id", data.school_id)
        .maybeSingle();
      if (!existente?.secret_id) {
        return { ok: false, error: "Cadastre a Secret Key da Pacto para continuar" };
      }
      const { error } = await admin
        .from("school_pacto_sync")
        .update({ empresa_id: data.empresa_id, api_base_url: data.api_base_url })
        .eq("school_id", data.school_id);
      if (error) return { ok: false, error: `school_pacto_sync: ${error.message}` };
    }

    return { ok: true, config: await montarConfig(admin, data.school_id) };
  });

/**
 * Testa a credencial contra a Pacto.
 *
 * Devolve apenas o veredito e quantos alunos a chave enxerga naquela unidade.
 * O corpo da resposta fica no servidor — ele carrega PII e pode ecoar o próprio
 * cabeçalho de autenticação.
 */
export const testarConexaoPacto = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string }) => validarBase(input))
  .handler(
    async ({
      data,
    }): Promise<{ ok: true; alunosVisiveis: number } | { ok: false; error: string }> => {
      const { getSupabaseAdmin } = await import("./supabase-admin.server");
      const admin = getSupabaseAdmin();

      const quem = await exigirAdminAzulia(admin, data.accessToken);
      if (!quem.ok) return { ok: false, error: quem.erro };

      const vendorOk = await exigirVendorPacto(admin, data.school_id);
      if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

      const { data: cfg, error: cfgErr } = await admin
        .from("school_pacto_sync")
        .select("empresa_id, api_base_url, secret_id")
        .eq("school_id", data.school_id)
        .maybeSingle();
      if (cfgErr) return { ok: false, error: `school_pacto_sync: ${cfgErr.message}` };
      if (!cfg?.secret_id) return { ok: false, error: "Cadastre a credencial primeiro" };

      const { data: chave, error: chaveErr } = await admin.rpc("pacto_get_credential", {
        p_school_id: data.school_id,
      });
      if (chaveErr) return { ok: false, error: `cofre: ${chaveErr.message}` };
      if (!chave) return { ok: false, error: "Chave da Pacto não encontrada no cofre" };

      const registrar = async (ok: boolean, visiveis: number | null) => {
        await admin
          .from("school_pacto_sync")
          .update({
            connection_ok: ok,
            connection_checked_at: new Date().toISOString(),
            connection_students_visible: visiveis,
          })
          .eq("school_id", data.school_id);
      };

      try {
        // Uma página de tamanho 1: queremos o total, não os alunos.
        const url = `${cfg.api_base_url ?? PACTO_BASE_PADRAO}/psec/alunos?page=0&size=1`;
        const resp = await fetch(url, {
          method: "GET",
          headers: {
            Authorization: `Bearer ${chave}`,
            empresaId: String(cfg.empresa_id),
            Accept: "application/json",
          },
        });

        if (!resp.ok) {
          await registrar(false, null);
          // O status basta para o admin agir (401 = chave, 403 = escopo no painel
          // da Pacto). O corpo fica no log do servidor, não na tela.
          console.error("[pacto] teste de conexão HTTP", resp.status);
          return {
            ok: false,
            error:
              resp.status === 401 || resp.status === 403
                ? `A Pacto recusou a credencial (HTTP ${resp.status}). Confira a chave e os escopos no painel da academia.`
                : `A Pacto respondeu HTTP ${resp.status}.`,
          };
        }

        const payload = (await resp.json().catch(() => null)) as
          | { totalElements?: number; content?: unknown[] }
          | unknown[]
          | null;

        const visiveis = Array.isArray(payload)
          ? payload.length
          : typeof (payload as { totalElements?: number })?.totalElements === "number"
            ? (payload as { totalElements: number }).totalElements
            : ((payload as { content?: unknown[] })?.content?.length ?? 0);

        await registrar(true, visiveis);
        return { ok: true, alunosVisiveis: visiveis };
      } catch (e) {
        await registrar(false, null);
        console.error("[pacto] teste de conexão:", e);
        return { ok: false, error: "Não foi possível falar com a Pacto agora." };
      }
    },
  );

// -----------------------------------------------------------------------------
// Descoberta de unidades — `GET /psec/validateToken` devolve, no corpo,
// `content.unidadesEmpresa` (lista de `{id, nome}`) para a chave que autentica
// a chamada. Não depende do empresaId — é justamente o dado que falta
// descobrir antes de preencher aquele campo. Antes disso o admin digitava um
// número às cegas (visto em `docs/auditoria/integracao-pacto-estado.md`); esta
// função deixa a tela buscar a lista real e oferecer um seletor.
//
// Duas origens possíveis para a chave usada na chamada: a que está sendo
// digitada agora no formulário (`data.secret`, primeira vez ou troca), ou a
// que já está no cofre (`data.secret` vazio — o admin só quer trocar de
// unidade sem mexer na chave). O corpo da resposta da Pacto não atravessa
// inteiro para o navegador: só `id`/`nome` de cada unidade, mesma cautela de
// `testarConexaoPacto`.
// -----------------------------------------------------------------------------

export type UnidadePacto = { id: number; nome: string };

export const descobrirUnidadesPacto = createServerFn({ method: "POST" })
  .inputValidator(
    (input: { accessToken: string; school_id: string; secret?: string; api_base_url?: string }) => {
      const base = validarBase(input);
      const secret = String(input?.secret ?? "").trim();
      const api_base_url = String(input?.api_base_url ?? PACTO_BASE_PADRAO).trim();
      if (!/^https:\/\/[a-z0-9.-]+$/i.test(api_base_url)) {
        throw new Error("Base da API inválida");
      }
      return { ...base, secret, api_base_url };
    },
  )
  .handler(
    async ({
      data,
    }): Promise<{ ok: true; unidades: UnidadePacto[] } | { ok: false; error: string }> => {
      const { getSupabaseAdmin } = await import("./supabase-admin.server");
      const admin = getSupabaseAdmin();

      const quem = await exigirAdminAzulia(admin, data.accessToken);
      if (!quem.ok) return { ok: false, error: quem.erro };

      const vendorOk = await exigirVendorPacto(admin, data.school_id);
      if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

      let chave = data.secret;
      if (!chave) {
        const { data: cfg } = await admin
          .from("school_pacto_sync")
          .select("secret_id")
          .eq("school_id", data.school_id)
          .maybeSingle();
        if (!cfg?.secret_id) {
          return { ok: false, error: "Cole a Secret Key para descobrir as unidades" };
        }
        const { data: chaveDb, error: chaveErr } = await admin.rpc("pacto_get_credential", {
          p_school_id: data.school_id,
        });
        if (chaveErr) return { ok: false, error: `cofre: ${chaveErr.message}` };
        if (!chaveDb) return { ok: false, error: "Chave da Pacto não encontrada no cofre" };
        chave = chaveDb;
      }

      try {
        const url = `${data.api_base_url}/psec/validateToken`;
        const resp = await fetch(url, {
          method: "GET",
          headers: { Authorization: `Bearer ${chave}`, Accept: "application/json" },
        });
        if (!resp.ok) {
          console.error("[pacto] validateToken HTTP", resp.status);
          return {
            ok: false,
            error:
              resp.status === 401 || resp.status === 403
                ? `A Pacto recusou a chave (HTTP ${resp.status}). Confira a Secret Key.`
                : `A Pacto respondeu HTTP ${resp.status}.`,
          };
        }
        const payload = (await resp.json().catch(() => null)) as {
          content?: { unidadesEmpresa?: Array<{ id?: number; nome?: string }> };
        } | null;
        const itens = payload?.content?.unidadesEmpresa ?? [];
        const unidades = itens
          .map((u) => ({ id: Number(u.id), nome: String(u.nome ?? "").trim() }))
          .filter((u) => Number.isFinite(u.id) && u.nome.length > 0);
        if (unidades.length === 0) {
          return { ok: false, error: "A Pacto não devolveu nenhuma unidade para esta chave." };
        }
        return { ok: true, unidades };
      } catch (e) {
        console.error("[pacto] descobrir unidades:", e);
        return { ok: false, error: "Não foi possível falar com a Pacto agora." };
      }
    },
  );

// -----------------------------------------------------------------------------
// Modalidades — o admin escolhe quais entram na carga inicial (cena entre 03 e 06)
//
// Fonte é `GET /psec/modalidades/all` (tag "Modalidade", família `treinoApi`).
// Não é a mesma fonte que `buscarAlunosPacto` usa para achar as turmas de cada
// modalidade (`/gestao-turma/turmas/{codModalidade}`, tag "Gestão de Turmas") —
// são catálogos diferentes na Pacto. Testado ao vivo em 2026-08-24: o catálogo
// de "Gestão de Turmas" (`/gestao-turma/modalidades`) devolveu vazio para a
// academia de Salvador BA, enquanto `/psec/modalidades/all` devolveu o catálogo
// real (confirma o que já estava documentado como não-testado em
// `analise/02-funcionamento/api-pacto-endpoints.md` §7.6). O picker continua
// guardando o `nome` (não o `id`) porque os dois catálogos são endpoints
// diferentes na Pacto e nada garante que o `id` de um bata com o `codigo` do
// outro para a mesma modalidade — o nome é o único campo que os dois lados
// seguramente compartilham. A lista em si nunca fica em cache no banco — é a
// Pacto quem manda no catálogo, a Azulia só guarda a escolha.
//
// Decisão do dono (2026-08-22): modalidades entram como a Pacto devolve, mesmo
// quando combinam duas atividades (ex. "NATAÇÃO E JUDÔ"). Não tentamos separar —
// aluno de fora que entrar por uma modalidade combinada é removido manualmente
// pelo admin depois, não filtrado por regra de código.
// -----------------------------------------------------------------------------

export type ModalidadePacto = { id: number; nome: string };

export const listarModalidadesPacto = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string }) => validarBase(input))
  .handler(
    async ({
      data,
    }): Promise<{ ok: true; modalidades: ModalidadePacto[] } | { ok: false; error: string }> => {
      const { getSupabaseAdmin } = await import("./supabase-admin.server");
      const admin = getSupabaseAdmin();

      const quem = await exigirAdminAzulia(admin, data.accessToken);
      if (!quem.ok) return { ok: false, error: quem.erro };

      const vendorOk = await exigirVendorPacto(admin, data.school_id);
      if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

      const { data: cfg, error: cfgErr } = await admin
        .from("school_pacto_sync")
        .select("empresa_id, api_base_url, secret_id, connection_ok")
        .eq("school_id", data.school_id)
        .maybeSingle();
      if (cfgErr) return { ok: false, error: `school_pacto_sync: ${cfgErr.message}` };
      if (!cfg?.secret_id) return { ok: false, error: "Cadastre a credencial primeiro" };
      if (!cfg.connection_ok) {
        return { ok: false, error: "Teste a conexão com sucesso antes de listar as modalidades" };
      }

      const { data: chave, error: chaveErr } = await admin.rpc("pacto_get_credential", {
        p_school_id: data.school_id,
      });
      if (chaveErr) return { ok: false, error: `cofre: ${chaveErr.message}` };
      if (!chave) return { ok: false, error: "Chave da Pacto não encontrada no cofre" };

      try {
        const url = `${cfg.api_base_url ?? PACTO_BASE_PADRAO}/psec/modalidades/all`;
        const resp = await fetch(url, {
          method: "GET",
          headers: {
            Authorization: `Bearer ${chave}`,
            empresaId: String(cfg.empresa_id),
            Accept: "application/json",
          },
        });
        if (!resp.ok) {
          console.error("[pacto] listar modalidades HTTP", resp.status);
          return { ok: false, error: `A Pacto respondeu HTTP ${resp.status}.` };
        }
        const payload = (await resp.json().catch(() => null)) as
          | { content?: Array<{ id?: number; nome?: string }> }
          | Array<{ id?: number; nome?: string }>
          | null;
        const itens = Array.isArray(payload) ? payload : (payload?.content ?? []);
        const modalidades = itens
          .map((m) => ({ id: Number(m.id), nome: String(m.nome ?? "").trim() }))
          .filter((m) => Number.isFinite(m.id) && m.nome.length > 0);
        return { ok: true, modalidades };
      } catch (e) {
        console.error("[pacto] listar modalidades:", e);
        return { ok: false, error: "Não foi possível falar com a Pacto agora." };
      }
    },
  );

export const salvarModalidadesSelecionadas = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string; modalidades: string[] }) => {
    const base = validarBase(input);
    if (!Array.isArray(input?.modalidades)) throw new Error("modalidades inválidas");
    const modalidades = [
      ...new Set(input.modalidades.map((m) => String(m ?? "").trim()).filter((m) => m.length > 0)),
    ];
    return { ...base, modalidades };
  })
  .handler(async ({ data }): Promise<ResultadoConfig> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    const { error } = await admin
      .from("school_pacto_sync")
      .update({ modalidades_selecionadas: data.modalidades })
      .eq("school_id", data.school_id);
    if (error) return { ok: false, error: `school_pacto_sync: ${error.message}` };

    return { ok: true, config: await montarConfig(admin, data.school_id) };
  });

// -----------------------------------------------------------------------------
// Webhook
// -----------------------------------------------------------------------------

type ResultadoToken = { ok: true; url: string; config: ConfigPacto } | { ok: false; error: string };

const SUPABASE_FUNCTIONS_BASE = "https://dhpqltasfgcbcmrqokra.supabase.co/functions/v1";

/**
 * Gera (ou rotaciona) o token do webhook desta academia.
 *
 * Devolve a URL completa **uma única vez**. Em `rotacionar`, o token anterior
 * ganha 48 h de graça: tempo suficiente para o admin colar o novo endereço no
 * painel da Pacto sem que nenhum cadastro se perca no intervalo.
 */
export const gerarWebhookToken = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string; rotacionar?: boolean }) => ({
    ...validarBase(input),
    rotacionar: Boolean(input?.rotacionar),
  }))
  .handler(async ({ data }): Promise<ResultadoToken> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    const { data: cfg } = await admin
      .from("school_pacto_sync")
      .select("secret_id, connection_ok")
      .eq("school_id", data.school_id)
      .maybeSingle();
    // A URL do webhook só é gerada depois que a conexão for testada com sucesso
    // (cena 02): sem isso o admin colaria no painel da Pacto um endereço que a
    // academia não tem como servir.
    if (!cfg?.secret_id) return { ok: false, error: "Cadastre a credencial primeiro" };
    if (!cfg.connection_ok) {
      return { ok: false, error: "Teste a conexão com sucesso antes de gerar a URL" };
    }

    const token = novoToken();
    const hash = await sha256Hex(token);

    if (data.rotacionar) {
      const graca = new Date(Date.now() + GRACA_ROTACAO_MS).toISOString();
      const { error } = await admin
        .from("pacto_webhook_tokens")
        .update({ grace_until: graca })
        .eq("school_id", data.school_id)
        .is("revoked_at", null);
      if (error) return { ok: false, error: `pacto_webhook_tokens: ${error.message}` };
    } else {
      // Primeira geração: não existe token vivo para dar graça a ninguém.
      const { error } = await admin
        .from("pacto_webhook_tokens")
        .update({ revoked_at: new Date().toISOString(), grace_until: null })
        .eq("school_id", data.school_id)
        .is("revoked_at", null);
      if (error) return { ok: false, error: `pacto_webhook_tokens: ${error.message}` };
    }

    const { error: insErr } = await admin.from("pacto_webhook_tokens").insert({
      school_id: data.school_id,
      token_sha256: hash,
      token_prefix: token.slice(0, PREFIXO_TOKEN.length + 4),
      created_by: quem.userId,
    });
    if (insErr) return { ok: false, error: `pacto_webhook_tokens: ${insErr.message}` };

    const { error: onErr } = await admin
      .from("school_pacto_sync")
      .update({ webhook_active: true })
      .eq("school_id", data.school_id);
    if (onErr) return { ok: false, error: `school_pacto_sync: ${onErr.message}` };

    return {
      ok: true,
      url: `${SUPABASE_FUNCTIONS_BASE}/pacto-webhook/${token}`,
      config: await montarConfig(admin, data.school_id),
    };
  });

/** Derruba o webhook na hora. Sem graça: é o botão de quem suspeita de vazamento. */
export const revogarWebhookToken = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string }) => validarBase(input))
  .handler(async ({ data }): Promise<ResultadoConfig> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    const { error } = await admin
      .from("pacto_webhook_tokens")
      .update({ revoked_at: new Date().toISOString(), grace_until: null })
      .eq("school_id", data.school_id)
      .is("revoked_at", null);
    if (error) return { ok: false, error: `pacto_webhook_tokens: ${error.message}` };

    const { error: offErr } = await admin
      .from("school_pacto_sync")
      .update({ webhook_active: false })
      .eq("school_id", data.school_id);
    if (offErr) return { ok: false, error: `school_pacto_sync: ${offErr.message}` };

    return { ok: true, config: await montarConfig(admin, data.school_id) };
  });

/** Liga ou desliga a reconciliação diária. */
export const setReconciliacao = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string; ativa: boolean }) => ({
    ...validarBase(input),
    ativa: Boolean(input?.ativa),
  }))
  .handler(async ({ data }): Promise<ResultadoConfig> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    const { error } = await admin
      .from("school_pacto_sync")
      .update({ reconciliation_active: data.ativa })
      .eq("school_id", data.school_id);
    if (error) return { ok: false, error: `school_pacto_sync: ${error.message}` };

    return { ok: true, config: await montarConfig(admin, data.school_id) };
  });

// -----------------------------------------------------------------------------
// Presença automática pela catraca (decisão do dono, 2026-09-27).
//
// A Pacto dispara `operacao: "ACESSO"` na URL genérica a cada passagem de aluno
// na catraca. Ligado isto, a passagem vira presença na aula que o aluno tem
// naquele horário — ver `supabase/functions/pacto-webhook` e a migration
// `..._presenca_automatica_catraca`.
//
// Depende do webhook: sem `webhook_active` o evento nem chega. A tela reflete
// isso desabilitando o campo, mas quem manda é a checagem do edge function.
// -----------------------------------------------------------------------------

export const setPresencaAutomatica = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string; ativa: boolean }) => ({
    ...validarBase(input),
    ativa: Boolean(input?.ativa),
  }))
  .handler(async ({ data }): Promise<ResultadoConfig> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    const { error } = await admin
      .from("school_pacto_sync")
      .update({ auto_attendance_active: data.ativa })
      .eq("school_id", data.school_id);
    if (error) return { ok: false, error: `school_pacto_sync: ${error.message}` };

    return { ok: true, config: await montarConfig(admin, data.school_id) };
  });

// -----------------------------------------------------------------------------
// Filtro de idade — teto opcional por academia (pedido do dono, 2026-08-25).
//
// Afeta só matrícula NOVA, tanto na carga inicial ("Trazer alunos da Pacto")
// quanto na reconciliação diária — nunca desativa quem já existe no Azulia por
// ter passado da idade (mesmo espírito de `skipAudienceGate`/filtro de
// modalidade). A leitura vive em `reconcilePactoImport`
// (`students-bulk.functions.ts`) e no espelho em Deno
// (`supabase/functions/pacto-reconciliacao/index.ts`) — aqui só se grava a
// configuração.
// -----------------------------------------------------------------------------

export const salvarFiltroIdadePacto = createServerFn({ method: "POST" })
  .inputValidator(
    (input: {
      accessToken: string;
      school_id: string;
      ativo: boolean;
      idadeMaxima?: number | string | null;
    }) => {
      const base = validarBase(input);
      const ativo = Boolean(input?.ativo);
      let idadeMaxima: number | null = null;
      if (ativo) {
        const n = Number(input?.idadeMaxima);
        if (!Number.isInteger(n) || n < 0 || n > 120) {
          throw new Error("Idade máxima inválida (0 a 120 anos)");
        }
        idadeMaxima = n;
      }
      return { ...base, ativo, idadeMaxima };
    },
  )
  .handler(async ({ data }): Promise<ResultadoConfig> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    const { error } = await admin
      .from("school_pacto_sync")
      .update({ age_filter_active: data.ativo, age_filter_max_age: data.idadeMaxima })
      .eq("school_id", data.school_id);
    if (error) return { ok: false, error: `school_pacto_sync: ${error.message}` };

    return { ok: true, config: await montarConfig(admin, data.school_id) };
  });
