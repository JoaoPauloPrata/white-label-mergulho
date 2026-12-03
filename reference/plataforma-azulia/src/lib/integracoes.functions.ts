import { createServerFn } from "@tanstack/react-start";
import type { SupabaseClient } from "@supabase/supabase-js";

// -----------------------------------------------------------------------------
// Escolha do sistema de gestão da academia (cena 01 do relatório).
//
// Por que server function e não um UPDATE direto do cliente: trocar de sistema
// não é um clique inocente. Além de gravar `schools.integration_vendor`, a troca
// precisa desligar webhook e reconciliação e revogar os tokens do sistema antigo
// — e `school_pacto_sync` / `pacto_webhook_tokens` **não têm** policy de escrita
// para `authenticated`, de propósito (SEG-14). Quem escreve é o service role.
//
// A permissão continua sendo a do RLS: só `azulia_admin`. A checagem abaixo
// repete no servidor o que a policy `schools_admin_all` já cobra do banco.
// -----------------------------------------------------------------------------

const VENDORS_VALIDOS = ["none", "pacto", "sagas", "evo", "tecnofit", "nextfit"] as const;
type VendorValido = (typeof VENDORS_VALIDOS)[number];

/** Conectores realmente escritos. Escolher os outros só grava a intenção. */
const VENDORS_COM_CONECTOR: VendorValido[] = ["pacto", "evo", "tecnofit", "nextfit", "none"];

/**
 * Onde vive o estado da integração de cada sistema. EVO, Tecnofit e Next Fit têm
 * tabela própria (`school_evo_sync`, migration 20261006000000; `school_tecnofit_sync`,
 * 20261102000000; `school_nextfit_sync`, 20261202000000), escrita pela API .NET — mas
 * desligar ao trocar de sistema é feito aqui, como na Pacto, antes de a coluna
 * `integration_vendor` mudar.
 */
const TABELA_SYNC: Partial<Record<VendorValido, string>> = {
  pacto: "school_pacto_sync",
  evo: "school_evo_sync",
  tecnofit: "school_tecnofit_sync",
  nextfit: "school_nextfit_sync",
};

type ResumoIntegracao = {
  vendor: VendorValido;
  /** Quantos alunos carregam identificador do sistema externo hoje. */
  alunosComIdExterno: number;
  webhookAtivo: boolean;
  reconciliacaoAtiva: boolean;
  pausadaEm: string | null;
  pausadaPorque: string | null;
};

type Resultado =
  | { ok: true; resumo: ResumoIntegracao; aviso?: string }
  | { ok: false; error: string };

type Autorizacao = { ok: true; userId: string } | { ok: false; erro: string };

/** Confere que quem chamou é admin Azulia. Devolve o id ou a mensagem de erro. */
async function exigirAdminAzulia(admin: SupabaseClient, accessToken: string): Promise<Autorizacao> {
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

function validarEntrada(input: { accessToken?: unknown; school_id?: unknown }) {
  const accessToken = String(input?.accessToken ?? "").trim();
  const school_id = String(input?.school_id ?? "").trim();
  if (!accessToken) throw new Error("Sessão inválida");
  if (!/^[0-9a-f-]{36}$/i.test(school_id)) throw new Error("school_id inválido");
  return { accessToken, school_id };
}

/**
 * Estado da integração de uma academia — o que a tela de escolha precisa saber
 * antes de deixar trocar de sistema.
 */
export const getIntegracaoResumo = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string }) => validarEntrada(input))
  .handler(async ({ data }): Promise<Resultado> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const { data: escola, error: escolaErr } = await admin
      .from("schools")
      .select("integration_vendor")
      .eq("id", data.school_id)
      .maybeSingle();
    if (escolaErr) return { ok: false, error: `schools: ${escolaErr.message}` };
    if (!escola) return { ok: false, error: "Escola não encontrada" };

    const { count: alunosComIdExterno, error: alunosErr } = await admin
      .from("students")
      .select("id", { count: "exact", head: true })
      .eq("school_id", data.school_id)
      .not("external_id", "is", null);
    if (alunosErr) return { ok: false, error: `students: ${alunosErr.message}` };

    const vendor = (escola.integration_vendor ?? "none") as VendorValido;
    const sync = await lerSync(admin, data.school_id, vendor);

    return {
      ok: true,
      resumo: {
        vendor,
        alunosComIdExterno: alunosComIdExterno ?? 0,
        ...sync,
      },
    };
  });

/**
 * Grava o sistema escolhido.
 *
 * Sair de um sistema desliga tudo o que falava com ele **antes** de qualquer
 * outra coisa: webhook, reconciliação e os tokens já emitidos. Os `external_id`
 * dos alunos são deixados como estão de propósito — eles pertencem ao sistema
 * antigo e apagá-los em massa destruiria a única pista de quem veio de onde.
 * Quem decide o que fazer com eles é o dono, item a item, não esta tela.
 */
export const setIntegracaoVendor = createServerFn({ method: "POST" })
  .inputValidator(
    (input: { accessToken: string; school_id: string; vendor: string; confirmado?: boolean }) => {
      const base = validarEntrada(input);
      const vendor = String(input?.vendor ?? "").trim() as VendorValido;
      if (!VENDORS_VALIDOS.includes(vendor)) throw new Error("Sistema inválido");
      return { ...base, vendor, confirmado: Boolean(input?.confirmado) };
    },
  )
  .handler(async ({ data }): Promise<Resultado> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const { data: escola, error: escolaErr } = await admin
      .from("schools")
      .select("integration_vendor")
      .eq("id", data.school_id)
      .maybeSingle();
    if (escolaErr) return { ok: false, error: `schools: ${escolaErr.message}` };
    if (!escola) return { ok: false, error: "Escola não encontrada" };

    const anterior = (escola.integration_vendor ?? "none") as VendorValido;

    if (anterior === data.vendor) {
      return getResumoAtual(admin, data.school_id, data.vendor);
    }

    // Trocar de sistema com alunos já identificados pelo antigo exige o "sim"
    // explícito do admin — a tela mostra o número antes de perguntar.
    const { count: alunosComIdExterno } = await admin
      .from("students")
      .select("id", { count: "exact", head: true })
      .eq("school_id", data.school_id)
      .not("external_id", "is", null);

    if (anterior !== "none" && (alunosComIdExterno ?? 0) > 0 && !data.confirmado) {
      return {
        ok: false,
        error:
          `Esta academia tem ${alunosComIdExterno} aluno(s) com identificador do sistema ` +
          `anterior. Confirme a troca para continuar.`,
      };
    }

    // 1) Desligar o que falava com o sistema antigo, antes de trocar a coluna.
    if (anterior === "evo") {
      // A API .NET só age em escola com `integration_vendor = 'evo'`, então trocar
      // a coluna já a afasta. Desligar aqui também garante que, se a escola voltar
      // para a EVO, nada religue sozinho — mesma regra da Pacto.
      const { error: offErr } = await admin
        .from("school_evo_sync")
        .update({
          turnstile_active: false,
          reconciliation_active: false,
          auto_attendance_active: false,
        })
        .eq("school_id", data.school_id);
      if (offErr) return { ok: false, error: `school_evo_sync: ${offErr.message}` };

      const { error: tokErr } = await admin
        .from("evo_webhook_tokens")
        .update({ revoked_at: new Date().toISOString(), grace_until: null })
        .eq("school_id", data.school_id)
        .is("revoked_at", null);
      if (tokErr) return { ok: false, error: `evo_webhook_tokens: ${tokErr.message}` };
    }

    if (anterior === "tecnofit") {
      // Mesma regra da EVO: a API só age em escola com `integration_vendor =
      // 'tecnofit'`, e desligar aqui garante que nada religue sozinho se a escola
      // voltar. A Tecnofit não tem token de webhook a revogar (catraca por polling).
      const { error: offErr } = await admin
        .from("school_tecnofit_sync")
        .update({
          turnstile_active: false,
          reconciliation_active: false,
          auto_attendance_active: false,
        })
        .eq("school_id", data.school_id);
      if (offErr) return { ok: false, error: `school_tecnofit_sync: ${offErr.message}` };
    }

    if (anterior === "nextfit") {
      // Mesma regra: a API só age em escola com `integration_vendor = 'nextfit'`.
      // A Next Fit não tem catraca — só a conciliação a desligar.
      const { error: offErr } = await admin
        .from("school_nextfit_sync")
        .update({ reconciliation_active: false })
        .eq("school_id", data.school_id);
      if (offErr) return { ok: false, error: `school_nextfit_sync: ${offErr.message}` };
    }

    if (anterior === "pacto") {
      const { error: offErr } = await admin
        .from("school_pacto_sync")
        .update({ webhook_active: false, reconciliation_active: false })
        .eq("school_id", data.school_id);
      // Sem linha de configuração não há o que desligar; só erro real interrompe.
      if (offErr) return { ok: false, error: `school_pacto_sync: ${offErr.message}` };

      const agora = new Date().toISOString();
      const { error: tokErr } = await admin
        .from("pacto_webhook_tokens")
        .update({ revoked_at: agora, grace_until: null })
        .eq("school_id", data.school_id)
        .is("revoked_at", null);
      if (tokErr) return { ok: false, error: `pacto_webhook_tokens: ${tokErr.message}` };
    }

    // 2) Só então a coluna muda.
    const { error: updErr } = await admin
      .from("schools")
      .update({ integration_vendor: data.vendor })
      .eq("id", data.school_id);
    if (updErr) return { ok: false, error: `schools: ${updErr.message}` };

    const resultado = await getResumoAtual(admin, data.school_id, data.vendor);
    if (!resultado.ok) return resultado;

    if (!VENDORS_COM_CONECTOR.includes(data.vendor)) {
      return {
        ...resultado,
        aviso:
          "A escolha foi gravada, mas o conector deste sistema ainda não existe. " +
          "Nada será sincronizado até ele ser escrito.",
      };
    }
    return resultado;
  });

async function getResumoAtual(
  admin: SupabaseClient,
  schoolId: string,
  vendor: VendorValido,
): Promise<Resultado> {
  const { count } = await admin
    .from("students")
    .select("id", { count: "exact", head: true })
    .eq("school_id", schoolId)
    .not("external_id", "is", null);

  return {
    ok: true,
    resumo: {
      vendor,
      alunosComIdExterno: count ?? 0,
      ...(await lerSync(admin, schoolId, vendor)),
    },
  };
}

/**
 * O estado da integração do sistema escolhido. Na EVO e na Tecnofit, "webhook
 * ativo" é a leitura da catraca (`turnstile_active`), que pode ser por polling. Na
 * Next Fit é sempre falso: não há catraca.
 */
async function lerSync(
  admin: SupabaseClient,
  schoolId: string,
  vendor: VendorValido,
): Promise<
  Pick<ResumoIntegracao, "webhookAtivo" | "reconciliacaoAtiva" | "pausadaEm" | "pausadaPorque">
> {
  const tabela = TABELA_SYNC[vendor];
  const vazio = {
    webhookAtivo: false,
    reconciliacaoAtiva: false,
    pausadaEm: null,
    pausadaPorque: null,
  };
  if (!tabela) return vazio;

  // A Next Fit não tem catraca: a tabela dela nem tem a coluna.
  const colunaCatraca =
    vendor === "nextfit"
      ? null
      : vendor === "evo" || vendor === "tecnofit"
        ? "turnstile_active"
        : "webhook_active";
  const { data: sync } = await admin
    .from(tabela)
    .select(
      `${colunaCatraca ? `${colunaCatraca}, ` : ""}reconciliation_active, paused_at, paused_reason`,
    )
    .eq("school_id", schoolId)
    .maybeSingle();
  const linha = sync as Record<string, unknown> | null;
  if (!linha) return vazio;

  return {
    webhookAtivo: colunaCatraca ? Boolean(linha[colunaCatraca]) : false,
    reconciliacaoAtiva: Boolean(linha.reconciliation_active),
    pausadaEm: (linha.paused_at as string | null) ?? null,
    pausadaPorque: (linha.paused_reason as string | null) ?? null,
  };
}

/**
 * Retoma uma integração que a trava B pausou sozinha (cena 07).
 *
 * A apuração é humana e acontece fora da plataforma: ninguém aqui aprova a
 * suspensão nem manda "aplicar mesmo assim". Retomar só limpa o estado de pausa
 * — a próxima rodada volta a calcular do zero e, se o volume continuar anômalo,
 * pausa de novo. Por isso não existe "retomar e aplicar".
 */
export const retomarIntegracao = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string }) => validarEntrada(input))
  .handler(async ({ data }): Promise<{ ok: true } | { ok: false; error: string }> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    // A pausa vive na tabela do sistema que a escola usa hoje.
    const { data: escola } = await admin
      .from("schools")
      .select("integration_vendor")
      .eq("id", data.school_id)
      .maybeSingle();
    const tabela =
      TABELA_SYNC[(escola?.integration_vendor ?? "none") as VendorValido] ?? "school_pacto_sync";

    const { error } = await admin
      .from(tabela)
      .update({ paused_at: null, paused_reason: null, paused_run_id: null })
      .eq("school_id", data.school_id);
    if (error) return { ok: false, error: `${tabela}: ${error.message}` };

    return { ok: true };
  });
