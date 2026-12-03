import { createServerFn } from "@tanstack/react-start";

// -----------------------------------------------------------------------------
// Reconciliação de importação de alunos a partir do relatório da Pacto (upload
// manual via planilha). Escritas em pacto_student_map exigem service role
// (RLS não libera INSERT/UPDATE para usuário comum). Por isso este server fn
// usa getSupabaseAdmin() para tudo. Identidade do caller validada via
// admin.auth.getUser(accessToken) e autorização via azulia_admins OU
// school_members ativo daquela escola.
// -----------------------------------------------------------------------------

// Linha crua enviada pelo cliente — o servidor faz TODA a normalização
// (situação, modalidades). Isso mantém as regras num único lugar.
export type PactoImportRow = {
  matricula: number;
  nome: string;
  birth_date: string | null; // YYYY-MM-DD
  gender: "M" | "F" | null;
  guardian_phone: string | null;
  guardian_email: string | null;
  guardian_name: string | null;
  enrollment_date: string | null; // YYYY-MM-DD
  modalidades: string; // raw da planilha
  situacao: string; // raw da planilha
  /** `codigo`/`codigoCliente` da Pacto — identidade da pessoa, constante entre
   * matrículas/turmas/horários (ver FUNC-33). `null` quando a origem não tem
   * esse dado (planilha antiga). Chave de dedup preferida sobre `matricula`,
   * que é por contrato e pode mudar numa renovação. */
  pacto_codigo_cliente: string | null;
};

type PlanCreate = {
  matricula: number;
  full_name: string;
  birth_date: string | null;
  gender: "M" | "F";
  guardian_name: string;
  guardian_phone: string;
  guardian_email: string;
  enrollment_date: string;
  pacto_codigo_cliente: string | null;
};

type DeactivateMotivo = "status" | "ausente";
type PlanDeactivate = {
  student_id: string;
  external_id: string;
  full_name: string;
  motivo: DeactivateMotivo;
  situacao_raw?: string;
};

type PlanIgnore = {
  matricula: number | null;
  nome: string;
  motivo: "modalidade_fora" | "novo_inativo" | "idade_acima_do_limite" | "idade_indefinida";
  detalhe: string;
};

export type ReconcilePlan = {
  toCreate: PlanCreate[];
  toDeactivate: PlanDeactivate[];
  noChange: { matricula: number; full_name: string }[];
  toIgnore: PlanIgnore[];
};

export type ReconcileResult =
  | { ok: true; applied: boolean; plan: ReconcilePlan; errors: string[] }
  | { ok: false; error: string };

const PLACEHOLDER_NAME = "Responsável não informado (Pacto)";
const PLACEHOLDER_PHONE = "Não informado (Pacto)";
const PLACEHOLDER_EMAIL = "nao-informado@pacto.importado";

// ---- helpers de normalização ---------------------------------------------
function norm(s: string): string {
  return String(s ?? "")
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .trim()
    .toLowerCase();
}

const SITUACAO_ATIVAS = new Set(["ativo", "ferias", "a vencer"]);
function isActivo(situacao: string): boolean {
  return SITUACAO_ATIVAS.has(norm(situacao));
}

function audienceOfModalidades(mods: string): "child" | "adult" | null {
  const n = norm(mods);
  if (!n) return null;
  if (n.includes("natacao adulto")) return "adult";
  if (n.includes("bebe") || n.includes("natacao infantil")) return "child";
  return null;
}

/** Idade em anos completos, na data de referência. `null` se `birthDate` não é uma data válida. */
function calcularIdade(birthDate: string | null, referencia: Date): number | null {
  if (!birthDate) return null;
  const d = new Date(`${birthDate}T00:00:00Z`);
  if (!Number.isFinite(d.getTime())) return null;
  let idade = referencia.getUTCFullYear() - d.getUTCFullYear();
  const m = referencia.getUTCMonth() - d.getUTCMonth();
  if (m < 0 || (m === 0 && referencia.getUTCDate() < d.getUTCDate())) idade--;
  return idade;
}

export const reconcilePactoImport = createServerFn({ method: "POST" })
  .inputValidator(
    (input: {
      accessToken: string;
      school_id: string;
      rows: PactoImportRow[];
      apply: boolean;
      variant?: "child" | "adult";
      /** A carga via API (picker de modalidades) já filtrou o público antes de
       * chegar aqui — pular o casamento por substring em `row.modalidades`, que
       * foi desenhado para a planilha (texto livre, sem filtro prévio). */
      skipAudienceGate?: boolean;
    }) => {
      const accessToken = String(input?.accessToken ?? "").trim();
      const school_id = String(input?.school_id ?? "").trim();
      if (!accessToken) throw new Error("Sessão inválida");
      if (!/^[0-9a-f-]{36}$/i.test(school_id)) throw new Error("school_id inválido");
      if (!Array.isArray(input?.rows)) throw new Error("rows inválido");
      const variant = input?.variant === "adult" ? "adult" : "child";
      return {
        accessToken,
        school_id,
        rows: input.rows as PactoImportRow[],
        apply: Boolean(input.apply),
        variant,
        skipAudienceGate: Boolean(input?.skipAudienceGate),
      };
    },
  )
  .handler(async ({ data }): Promise<ReconcileResult> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    // 1) Identidade e autorização --------------------------------------------
    const { data: userData, error: userErr } = await admin.auth.getUser(data.accessToken);
    if (userErr || !userData?.user) {
      return { ok: false, error: `auth: ${userErr?.message ?? "sessão inválida"}` };
    }
    const uid = userData.user.id;

    const { data: adminRow } = await admin
      .from("azulia_admins")
      .select("id")
      .eq("id", uid)
      .maybeSingle();

    if (!adminRow) {
      const { data: member } = await admin
        .from("school_members")
        .select("role")
        .eq("user_id", uid)
        .eq("school_id", data.school_id)
        .eq("is_active", true)
        .maybeSingle();
      const role = (member as { role?: string } | null)?.role ?? null;
      if (role !== "manager" && role !== "coordinator") {
        return { ok: false, error: "Acesso negado" };
      }
    }

    const audienceLabel = data.variant === "adult" ? "adultos" : "crianças";
    const wantAdult = data.variant === "adult";

    // 1b) Filtro de idade (2026-08-25) — lido do banco, não do cliente: a
    // configuração é do dono da escola (tela de integração), não algo que a
    // chamada pode escolher. Afeta só matrícula NOVA (ver passo 5) — nunca
    // desativa quem já existe no Azulia por ter passado da idade.
    const { data: pactoSync } = await admin
      .from("school_pacto_sync")
      .select("age_filter_active, age_filter_max_age")
      .eq("school_id", data.school_id)
      .maybeSingle<{ age_filter_active: boolean; age_filter_max_age: number | null }>();
    const filtroIdadeAtivo = Boolean(pactoSync?.age_filter_active);
    const filtroIdadeMaxima = filtroIdadeAtivo ? (pactoSync?.age_filter_max_age ?? null) : null;
    const agora = new Date();

    // 2) Turma de retenção (pending_distribution) via colunas ----------------
    const retentionRes = await admin
      .from("class_groups")
      .select("id")
      .eq("school_id", data.school_id)
      .eq("is_holding_class", true)
      .eq("holding_kind", "pending_distribution")
      .eq("is_active", true)
      .eq("audience", wantAdult ? "adult" : "child");
    if (retentionRes.error) return { ok: false, error: `retention: ${retentionRes.error.message}` };
    const retentionRows = (retentionRes.data ?? []) as { id: string }[];
    if (retentionRows.length === 0) {
      return {
        ok: false,
        error: `Nenhuma turma de retenção "pending_distribution" configurada para ${audienceLabel} nesta escola.`,
      };
    }
    if (retentionRows.length > 1) {
      return {
        ok: false,
        error: `Mais de uma turma de retenção "pending_distribution" configurada para ${audienceLabel} — deve haver exatamente uma.`,
      };
    }
    const retentionGroupId = retentionRows[0].id;

    // 3) Turma "Inativos" (holding_kind='inactive') — destino de quem esta
    //    reconciliação desativa. Distinta de "Excluídos" (holding_kind=
    //    'excluded'), que é só a remoção manual de UMA turma pelo ícone de
    //    lixeira e nunca mexe em `students.is_active`. Pedido do dono em
    //    2026-08-25 — ver `supabase/migrations/20260825000000_alunos_inativos.sql`.
    const inativosRes = await admin
      .from("class_groups")
      .select("id")
      .eq("school_id", data.school_id)
      .eq("is_holding_class", true)
      .eq("holding_kind", "inactive")
      .eq("is_active", true)
      .eq("audience", wantAdult ? "adult" : "child");
    if (inativosRes.error) return { ok: false, error: `inativos: ${inativosRes.error.message}` };
    const inativosRows = (inativosRes.data ?? []) as { id: string }[];
    if (inativosRows.length === 0) {
      return {
        ok: false,
        error: `Nenhuma turma "Inativos" configurada para ${audienceLabel} nesta escola.`,
      };
    }
    if (inativosRows.length > 1) {
      return {
        ok: false,
        error: `Mais de uma turma "Inativos" configurada para ${audienceLabel} — deve haver exatamente uma.`,
      };
    }
    const inativosGroupId = inativosRows[0].id;

    // 4) Students existentes da escola — TODOS (sem filtrar por público).
    // Alunos em turma de retenção/excluídos têm current_level_id=null, então
    // determinamos o público pela turma do enrollment ativo (`audience` — a
    // turma não tem nível desde 2026-11-03) — nunca por students.current_level_id,
    // que não existe pra quem está em retenção/excluídos.
    const existingRes = await admin
      .from("students")
      .select(
        "id, external_id, full_name, is_active, current_level_id, academic_levels(is_adult), enrollments!left(status, class_groups(audience))",
      )
      .eq("school_id", data.school_id)
      .not("external_id", "is", null);
    if (existingRes.error) return { ok: false, error: `students: ${existingRes.error.message}` };

    type Existente = { id: string; full_name: string; is_active: boolean; levelIsAdult: boolean | null };
    const byExt = new Map<string, Existente>();
    const byId = new Map<string, Existente>();
    for (const s of existingRes.data ?? []) {
      const lvl = (s as any).academic_levels as { is_adult: boolean } | null;
      const enrolls = ((s as any).enrollments ?? []) as Array<{
        status: string | null;
        class_groups: { audience: string | null } | null;
      }>;
      // Prioriza turma do enrollment ativo; senão, cai no nível do aluno.
      let audienceIsAdult: boolean | null = lvl ? Boolean(lvl.is_adult) : null;
      const active = enrolls.find((e) => e.status === "active");
      if (active?.class_groups) {
        const aud = active.class_groups.audience;
        if (aud === "adult") audienceIsAdult = true;
        else if (aud === "child") audienceIsAdult = false;
      }
      const info: Existente = {
        id: (s as any).id as string,
        full_name: (s as any).full_name as string,
        is_active: Boolean((s as any).is_active),
        levelIsAdult: audienceIsAdult,
      };
      byExt.set(String((s as any).external_id), info);
      byId.set(info.id, info);
    }

    // 4b) `pacto_codigo_cliente` já mapeado — chave de dedup preferida (ver
    // comentário de `PactoImportRow`). Tabela separada (`pacto_student_map`,
    // não `students`) para não mexer no que já usa `students.external_id`
    // como matrícula — 690 alunos reais em produção em 2026-08-26 dependem
    // disso continuar significando matrícula.
    const mapaRes = await admin
      .from("pacto_student_map")
      .select("azulia_student_id, pacto_codigo_cliente")
      .eq("school_id", data.school_id)
      .not("pacto_codigo_cliente", "is", null);
    if (mapaRes.error) {
      return { ok: false, error: `pacto_student_map: ${mapaRes.error.message}` };
    }
    const byCodigo = new Map<string, Existente>();
    for (const m of mapaRes.data ?? []) {
      const info = byId.get((m as any).azulia_student_id as string);
      const codigo = String((m as any).pacto_codigo_cliente ?? "").trim();
      if (info && codigo) byCodigo.set(codigo, info);
    }
    // Alunos que já existem mas ainda não têm `pacto_codigo_cliente` gravado
    // (importados antes desta mudança, ou vindos da planilha) ganham o valor
    // na primeira vez que reaparecerem numa importação via API — sem precisar
    // de backfill em massa agora.
    const codigoBackfills = new Map<string, string>(); // student_id -> pacto_codigo_cliente

    // 5) Construir plano --------------------------------------------------
    // Ordem crítica: para cada linha, PRIMEIRO checar se a matrícula já existe
    // no Azulia (nesse público). Se sim, decidir só por situação — modalidade
    // ignorada (Pacto pode zerar/trocar modalidade ao cancelar). Só matrículas
    // NOVAS passam pelo filtro de modalidade.
    const plan: ReconcilePlan = {
      toCreate: [],
      toDeactivate: [],
      noChange: [],
      toIgnore: [],
    };
    const today = new Date().toISOString().slice(0, 10);

    // Toda matrícula que existe no cadastro deste público e aparece na planilha
    // — independente da modalidade — conta como "presente" pra evitar que caia
    // no laço de "sumidos" só porque a Pacto mudou a modalidade.
    const planilhaExtDoPublico = new Set<string>();

    for (const row of data.rows) {
      const ext = String(row.matricula);
      const codigo = row.pacto_codigo_cliente?.trim() || "";
      const cur = (codigo && byCodigo.get(codigo)) || byExt.get(ext);
      const activo = isActivo(row.situacao);

      if (cur) {
        planilhaExtDoPublico.add(ext);
        if (codigo && !byCodigo.has(codigo)) codigoBackfills.set(cur.id, codigo);
        if (cur.is_active && !activo) {
          plan.toDeactivate.push({
            student_id: cur.id,
            external_id: ext,
            full_name: cur.full_name,
            motivo: "status",
            situacao_raw: row.situacao,
          });
        } else {
          plan.noChange.push({ matricula: row.matricula, full_name: cur.full_name });
        }
        continue;
      }

      // Matrícula nova → aí sim aplica filtro de modalidade (a menos que a
      // origem já tenha filtrado por categoria — ver `skipAudienceGate`).
      if (!data.skipAudienceGate) {
        const rowAudience = audienceOfModalidades(row.modalidades);
        if (rowAudience === null || rowAudience !== data.variant) {
          plan.toIgnore.push({
            matricula: Number.isFinite(row.matricula) ? row.matricula : null,
            nome: row.nome ?? "",
            motivo: "modalidade_fora",
            detalhe:
              rowAudience === null
                ? `modalidade fora de escopo (${row.modalidades || "—"})`
                : `modalidade de outro público (${row.modalidades})`,
          });
          continue;
        }
      }

      // Filtro de idade (2026-08-25) — mesmo espírito do filtro de modalidade
      // acima: só se aplica a matrícula NOVA, nunca ao que já existe.
      if (filtroIdadeAtivo) {
        const idade = calcularIdade(row.birth_date, agora);
        if (idade === null) {
          plan.toIgnore.push({
            matricula: Number.isFinite(row.matricula) ? row.matricula : null,
            nome: row.nome ?? "",
            motivo: "idade_indefinida",
            detalhe: `sem data de nascimento — filtro de idade máxima (${filtroIdadeMaxima} anos) não pôde validar`,
          });
          continue;
        }
        if (idade > (filtroIdadeMaxima as number)) {
          plan.toIgnore.push({
            matricula: Number.isFinite(row.matricula) ? row.matricula : null,
            nome: row.nome ?? "",
            motivo: "idade_acima_do_limite",
            detalhe: `${idade} anos > limite de ${filtroIdadeMaxima} anos`,
          });
          continue;
        }
      }

      if (activo) {
        plan.toCreate.push({
          matricula: row.matricula,
          full_name: row.nome,
          birth_date: row.birth_date,
          gender: row.gender === "M" || row.gender === "F" ? row.gender : "F",
          guardian_name: row.guardian_name?.trim() || PLACEHOLDER_NAME,
          guardian_phone: row.guardian_phone?.trim() || PLACEHOLDER_PHONE,
          guardian_email: row.guardian_email?.trim() || PLACEHOLDER_EMAIL,
          enrollment_date: row.enrollment_date || today,
          pacto_codigo_cliente: codigo || null,
        });
      } else {
        plan.toIgnore.push({
          matricula: row.matricula,
          nome: row.nome ?? "",
          motivo: "novo_inativo",
          detalhe: `nunca existiu no Azulia e já chegou como "${row.situacao}"`,
        });
      }
    }

    // 6) Sumidos → desativação (motivo 'ausente'). Só marca ausência para
    // alunos cujo nível bate com o público atual — alunos sem nível
    // (retenção/excluídos) ficam de fora porque não dá pra atribuir público.
    for (const [ext, s] of byExt.entries()) {
      if (!s.is_active) continue;
      if (s.levelIsAdult !== wantAdult) continue;
      if (planilhaExtDoPublico.has(ext)) continue;
      plan.toDeactivate.push({
        student_id: s.id,
        external_id: ext,
        full_name: s.full_name,
        motivo: "ausente",
      });
    }

    // 8) Dry-run --------------------------------------------------------
    if (!data.apply) {
      return { ok: true, applied: false, plan, errors: [] };
    }

    // 9) Aplicar --------------------------------------------------------
    const errors: string[] = [];

    for (const c of plan.toCreate) {
      try {
        const { data: st, error: stErr } = await admin
          .from("students")
          .insert({
            school_id: data.school_id,
            full_name: c.full_name,
            birth_date: c.birth_date,
            gender: c.gender,
            guardian_name: c.guardian_name,
            guardian_phone: c.guardian_phone,
            guardian_email: c.guardian_email,
            current_level_id: null,
            external_id: String(c.matricula),
            is_active: true,
            enrollment_date: c.enrollment_date,
          })
          .select("id")
          .single();
        if (stErr || !st?.id) throw new Error(stErr?.message ?? "insert falhou");

        const { error: enErr } = await admin.from("enrollments").insert({
          student_id: st.id,
          class_group_id: retentionGroupId,
          status: "active",
          enrolled_at: c.enrollment_date,
        });
        if (enErr) throw new Error(`enrollments: ${enErr.message}`);

        const { error: mErr } = await admin.from("pacto_student_map").insert({
          school_id: data.school_id,
          pacto_matricula_zw: c.matricula,
          azulia_student_id: st.id,
          pacto_codigo_cliente: c.pacto_codigo_cliente,
        });
        if (mErr) throw new Error(`pacto_student_map: ${mErr.message}`);
      } catch (e: any) {
        errors.push(`criar matrícula ${c.matricula}: ${e?.message ?? "erro"}`);
      }
    }

    // Auto-cura: aluno já existia (matrícula), mas o mapeamento ainda não
    // tinha `pacto_codigo_cliente` — grava agora que apareceu numa
    // importação via API. `.is(...,"null")` evita sobrescrever um valor já
    // preenchido por outra corrida concorrente.
    for (const [studentId, codigo] of codigoBackfills) {
      const { error: bErr } = await admin
        .from("pacto_student_map")
        .update({ pacto_codigo_cliente: codigo })
        .eq("school_id", data.school_id)
        .eq("azulia_student_id", studentId)
        .is("pacto_codigo_cliente", null);
      if (bErr) errors.push(`atualizar código do cliente do aluno ${studentId}: ${bErr.message}`);
    }

    for (const d of plan.toDeactivate) {
      try {
        const { error: upErr } = await admin
          .from("students")
          .update({ is_active: false, inactive_since: new Date().toISOString() })
          .eq("id", d.student_id)
          .eq("school_id", data.school_id);
        if (upErr) throw new Error(upErr.message);

        // Mover no máximo 1 enrollment ativo → turma Inativos. Demais ativos
        // só recebem status='inactive' (sem trocar class_group_id) para não
        // criar duplicatas em Inativos.
        const { data: activeEnrs, error: enrSelErr } = await admin
          .from("enrollments")
          .select("id, enrolled_at")
          .eq("student_id", d.student_id)
          .eq("status", "active")
          .order("enrolled_at", { ascending: false });
        if (enrSelErr) throw new Error(`enrollments select: ${enrSelErr.message}`);
        const activeList = (activeEnrs ?? []) as Array<{ id: string; enrolled_at: string | null }>;
        if (activeList.length > 0) {
          const [firstEnr, ...restEnrs] = activeList;
          const { error: mvErr } = await admin
            .from("enrollments")
            .update({ class_group_id: inativosGroupId, status: "inactive" })
            .eq("id", firstEnr.id);
          if (mvErr) throw new Error(`enrollments move: ${mvErr.message}`);
          if (restEnrs.length > 0) {
            const { error: inErr } = await admin
              .from("enrollments")
              .update({ status: "inactive" })
              .in(
                "id",
                restEnrs.map((e) => e.id),
              );
            if (inErr) throw new Error(`enrollments inactivate: ${inErr.message}`);
          }
        } else {
          // Nenhum ativo — só inserir se já não houver enrollment em Inativos.
          const { data: existingExc, error: exErr } = await admin
            .from("enrollments")
            .select("id")
            .eq("student_id", d.student_id)
            .eq("class_group_id", inativosGroupId)
            .limit(1);
          if (exErr) throw new Error(`enrollments existing: ${exErr.message}`);
          if ((existingExc ?? []).length === 0) {
            const { error: insErr } = await admin.from("enrollments").insert({
              student_id: d.student_id,
              class_group_id: inativosGroupId,
              status: "inactive",
              enrolled_at: today,
            });
            if (insErr) throw new Error(`enrollments insert: ${insErr.message}`);
          }
        }

        // Fechar histórico de turma aberto (todos os abertos do aluno).
        const nowIso = new Date().toISOString();
        const { error: histErr } = await admin
          .from("student_class_history")
          .update({ ended_at: nowIso })
          .eq("student_id", d.student_id)
          .is("ended_at", null);
        if (histErr) throw new Error(`student_class_history: ${histErr.message}`);
      } catch (e: any) {
        errors.push(`desativar matrícula ${d.external_id}: ${e?.message ?? "erro"}`);
      }
    }

    return { ok: true, applied: true, plan, errors };
  });
