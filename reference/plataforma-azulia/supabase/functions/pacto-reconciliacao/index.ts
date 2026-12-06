// Reconciliação diária da Pacto (cena 07 do relatório, 03h20).
//
// Deno / Supabase Edge Function, chamada por `pg_cron` via `pg_net`
// (`supabase/migrations/20260824000000_pacto_reconciliacao_cron.sql`). Roda
// para toda academia com `reconciliation_active = true` e não pausada.
//
// É A MESMA busca de `buscarAlunosPacto`/`buscarMatriculasPorModalidade`
// (`src/lib/pacto-carga-inicial.functions.ts`) — mesmos endpoints
// (`/psec/modalidades/all` → `/gestao-turma/turmas/{codModalidade}` →
// `/gestao-turmas/alunos` → `/psec/alunos` paginado), mesmo casamento por
// `pacto_codigo_cliente` (com `matricula` como reforço) — só que agendada e
// aplicando direto, sem prévia. A lógica de plano/aplicação replica
// `reconcilePactoImport` (`src/lib/students-bulk.functions.ts`,
// `variant: "child"`, `skipAudienceGate: true`, igual à tela). Não importamos
// esses módulos: Edge Function roda em Deno, não no runtime Vite/Node do
// resto do app — o mesmo motivo por que `pacto-webhook/index.ts` já
// reimplementa em vez de importar. Qualquer ajuste na busca ou no plano da
// tela precisa ser espelhado aqui manualmente.
//
// Correção 2026-08-27 — a rodada FUNC-33 (2026-08-26) só tinha sido aplicada
// em `pacto-carga-inicial.functions.ts` (o clique "Trazer alunos da Pacto").
// Este arquivo tinha ficado com o schema antigo/errado de
// `/gestao-turmas/alunos` (`codigoCliente` em vez de `codigo`, `reposicao`
// boolean em vez de string, `dataFim` em vez de `fimMatri`) e nunca chegou a
// implementar o casamento por `pacto_codigo_cliente` — casava só por
// `matricula`/`external_id`. Na prática, os dois caminhos que "trazem aluno
// da Pacto" divergiam: a reconciliação automática rodava com um escopo de
// modalidade quase sempre vazio (índice por código nunca populava) e, pior,
// não reconhecia um aluno cuja matrícula mudou numa renovação — exatamente o
// cenário que `pacto_codigo_cliente` foi criado para cobrir (ver migration
// 20260826010000) — o que faria criar um duplicado E desativar o original
// (motivo "ausente") na mesma rodada. Corrigido para espelhar
// `pacto-carga-inicial.functions.ts` + `students-bulk.functions.ts` campo a
// campo — ver achado FUNC-34.
//
// Duas travas (schema em `pacto_sync_runs`/`school_pacto_sync`, sem código
// até esta função):
//   Trava A — catálogo de modalidade ou `/psec/alunos` incompleto (qualquer
//     chamada falha): a rodada não aplica NADA, `status='partial'`. Não
//     pausa, não notifica — não houve risco, só tentativa adiada pro dia
//     seguinte.
//   Trava B — desativações acima de `deactivation_limit_pct` do total de
//     alunos ativos-com-external_id: a rodada não aplica NADA, seta
//     `paused_at`/`paused_reason`/`paused_run_id`, `status='paused'`,
//     notifica todo `azulia_admin`. Só "Retomar integração" (`/integracoes`,
//     `retomarIntegracao`) limpa — não existe "aplicar mesmo assim".
//
// Cada academia roda isolada: uma falhar não impede as demais.

import { createClient } from "https://esm.sh/@supabase/supabase-js@2.45.4";

const SUPABASE_URL = Deno.env.get("SUPABASE_URL")!;
const SERVICE_ROLE_KEY = Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!;

const PACTO_BASE_PADRAO = "https://apigw.pactosolucoes.com.br";
const PAGE_SIZE = 200;
const MAX_PAGES = 50;
const MAX_TURMAS_TOTAL = 300;
const JANELA_AGREGACAO_MS = 15 * 60 * 1000;

const PLACEHOLDER_NAME = "Responsável não informado (Pacto)";
const PLACEHOLDER_PHONE = "Não informado (Pacto)";
const PLACEHOLDER_EMAIL = "nao-informado@pacto.importado";

type Json = Record<string, unknown>;

function admin() {
  return createClient(SUPABASE_URL, SERVICE_ROLE_KEY, {
    auth: { persistSession: false, autoRefreshToken: false },
  });
}
type SupaAdmin = ReturnType<typeof admin>;

function erroTexto(e: unknown): string {
  return e instanceof Error ? e.message : String(e);
}

// ---- Pacto: HTTP básico -----------------------------------------------------

function cabecalhosPacto(chave: string, empresaId: number): HeadersInit {
  return {
    Authorization: `Bearer ${chave}`,
    empresaId: String(empresaId),
    Accept: "application/json",
  };
}

async function pactoGetJson<T>(
  url: string,
  chave: string,
  empresaId: number,
): Promise<{ ok: true; data: T } | { ok: false; error: string }> {
  let resp: Response;
  try {
    resp = await fetch(url, { method: "GET", headers: cabecalhosPacto(chave, empresaId) });
  } catch (e) {
    return { ok: false, error: `rede (${url}): ${erroTexto(e)}` };
  }
  if (!resp.ok) return { ok: false, error: `HTTP ${resp.status} (${url})` };
  const data = (await resp.json().catch(() => null)) as T | null;
  if (data == null) return { ok: false, error: `resposta inválida (${url})` };
  return { ok: true, data };
}

/** Os envelopes zwBack/treinoApi sempre trazem `{content:[...]}`, mas aceita array puro também. */
function conteudoDe<T>(payload: unknown): T[] {
  if (Array.isArray(payload)) return payload as T[];
  const c = (payload as { content?: unknown } | null)?.content;
  return Array.isArray(c) ? (c as T[]) : [];
}

// ---- escopo por modalidade — espelha buscarMatriculasPorModalidade ---------

type ModalidadePsec = { id?: number; nome?: string };
type TurmaGestaoTurma = { codigo?: number };
/** `/gestao-turmas/alunos` devolve `codigo` (não `codigoCliente`), `reposicao`
 * como string `"Sim"/"Não"` (não boolean) e `fimMatri` em `"dd/MM/yyyy"` (não
 * `dataFim` em date-time) — confirmado ao vivo em 2026-08-26, achado FUNC-33.
 * Este arquivo tinha ficado com os nomes antigos/errados do schema oficial;
 * corrigido para espelhar `src/lib/pacto-carga-inicial.functions.ts`. */
type AlunoGestaoTurma = {
  codigo?: number | string;
  matricula?: string;
  reposicao?: string;
  fimMatri?: string | null;
};

/** `porCodigoCliente`/`porMatricula` indexam o mesmo conjunto de alunos em
 * escopo; `codigoPorMatricula` recupera o `codigo` do aluno mesmo quando o
 * casamento com `/psec/alunos` só bateu por matrícula — usado para gravar
 * `pacto_student_map.pacto_codigo_cliente` (dedup, ver `montarPlano`). */
type EscopoModalidade = {
  porCodigoCliente: Set<string>;
  porMatricula: Set<string>;
  codigoPorMatricula: Map<string, string>;
};

/** `/gestao-turmas/alunos` traz `fimMatri` em `"dd/MM/yyyy"`, não `date-time`. */
function parseDataBr(s: string | null | undefined): Date | null {
  const m = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(String(s ?? "").trim());
  if (!m) return null;
  const d = new Date(Number(m[3]), Number(m[2]) - 1, Number(m[1]));
  return Number.isFinite(d.getTime()) ? d : null;
}

/** Uma linha de `/psec/alunos` está em escopo se bater em qualquer um dos dois
 * índices — devolve o `codigo` do cliente quando disponível, para dedup por
 * `pacto_codigo_cliente` (ver `montarPlano`). */
function dadosDoAluno(
  escopo: EscopoModalidade,
  a: PactoAlunoApi,
): { codigo: string | null } | undefined {
  const codigoCliente = String(a.codigoCliente ?? "").trim();
  if (codigoCliente && escopo.porCodigoCliente.has(codigoCliente)) {
    return { codigo: codigoCliente };
  }
  const ext = String(a.matriculaZW ?? a.codigoExterno ?? "").trim();
  if (ext && escopo.porMatricula.has(ext)) {
    return { codigo: escopo.codigoPorMatricula.get(ext) ?? null };
  }
  return undefined;
}

async function buscarMatriculasPorModalidade(
  baseUrl: string,
  empresaId: number,
  chave: string,
  nomesSelecionados: string[],
): Promise<{ ok: true; escopo: EscopoModalidade } | { ok: false; error: string }> {
  const catalogo = await pactoGetJson<unknown>(`${baseUrl}/psec/modalidades/all`, chave, empresaId);
  if (!catalogo.ok) return { ok: false, error: `catálogo de modalidades: ${catalogo.error}` };

  const codigoPorNome = new Map<string, number>();
  for (const m of conteudoDe<ModalidadePsec>(catalogo.data)) {
    const nome = String(m.nome ?? "").trim();
    const codigo = Number(m.id);
    if (nome && Number.isFinite(codigo)) codigoPorNome.set(nome, codigo);
  }

  const naoEncontradas: string[] = [];
  const nomesEmEscopo: Array<{ nome: string; codigo: number }> = [];
  for (const nome of nomesSelecionados) {
    const codigo = codigoPorNome.get(nome);
    if (codigo == null) naoEncontradas.push(nome);
    else nomesEmEscopo.push({ nome, codigo });
  }
  if (naoEncontradas.length > 0) {
    return {
      ok: false,
      error: `modalidade(s) não encontrada(s) no catálogo atual da Pacto: ${naoEncontradas.join(", ")}`,
    };
  }

  const turmas = new Set<number>();
  for (const { nome, codigo } of nomesEmEscopo) {
    const res = await pactoGetJson<unknown>(
      `${baseUrl}/gestao-turma/turmas/${codigo}`,
      chave,
      empresaId,
    );
    if (!res.ok) return { ok: false, error: `turmas da modalidade "${nome}": ${res.error}` };
    for (const t of conteudoDe<TurmaGestaoTurma>(res.data)) {
      const codTurma = Number(t.codigo);
      if (!Number.isFinite(codTurma)) continue;
      if (!turmas.has(codTurma) && turmas.size >= MAX_TURMAS_TOTAL) {
        return {
          ok: false,
          error: `mais de ${MAX_TURMAS_TOTAL} turmas nas modalidades selecionadas`,
        };
      }
      turmas.add(codTurma);
    }
  }

  const porCodigoCliente = new Set<string>();
  const porMatricula = new Set<string>();
  const codigoPorMatricula = new Map<string, string>();
  for (const codTurma of turmas) {
    const qs = new URLSearchParams({ filters: JSON.stringify({ turma: codTurma }) });
    const res = await pactoGetJson<unknown>(
      `${baseUrl}/gestao-turmas/alunos?${qs.toString()}`,
      chave,
      empresaId,
    );
    if (!res.ok) return { ok: false, error: `alunos da turma ${codTurma}: ${res.error}` };
    for (const a of conteudoDe<AlunoGestaoTurma>(res.data)) {
      if (a.reposicao === "Sim") continue; // reposição não define a categoria do aluno
      const fimMatri = parseDataBr(a.fimMatri);
      if (fimMatri && fimMatri.getTime() < Date.now()) continue; // matrícula na turma já encerrada
      const codigoCliente = String(a.codigo ?? "").trim();
      const matricula = String(a.matricula ?? "").trim();
      if (!codigoCliente && !matricula) continue;
      if (codigoCliente) porCodigoCliente.add(codigoCliente);
      if (matricula) {
        porMatricula.add(matricula);
        if (codigoCliente) codigoPorMatricula.set(matricula, codigoCliente);
      }
    }
  }

  return { ok: true, escopo: { porCodigoCliente, porMatricula, codigoPorMatricula } };
}

// ---- /psec/alunos paginado — espelha buscarTodasPaginas --------------------

type PactoAlunoApi = {
  matriculaZW?: number | string;
  codigoExterno?: number | string;
  codigoCliente?: number | string;
  nome?: string;
  dataNascimento?: string | number;
  sexo?: string;
  emails?: string[];
  fones?: { numero?: string }[];
  situacaoAluno?: string;
};

async function buscarTodasPaginas(
  baseUrl: string,
  empresaId: number,
  chave: string,
): Promise<{ ok: true; alunos: PactoAlunoApi[] } | { ok: false; error: string }> {
  const todos: PactoAlunoApi[] = [];
  for (let page = 0; page < MAX_PAGES; page++) {
    let resp: Response;
    try {
      resp = await fetch(`${baseUrl}/psec/alunos?page=${page}&size=${PAGE_SIZE}`, {
        method: "GET",
        headers: cabecalhosPacto(chave, empresaId),
      });
    } catch (e) {
      return { ok: false, error: `rede (página ${page}): ${erroTexto(e)}` };
    }
    if (!resp.ok) return { ok: false, error: `HTTP ${resp.status} (página ${page})` };
    const payload = (await resp.json().catch(() => null)) as
      | { content?: unknown[] }
      | unknown[]
      | null;
    const itens = (Array.isArray(payload) ? payload : (payload?.content ?? [])) as PactoAlunoApi[];
    todos.push(...itens);
    if (itens.length < PAGE_SIZE) break;
    if (page === MAX_PAGES - 1) {
      return {
        ok: false,
        error: `mais de ${MAX_PAGES * PAGE_SIZE} alunos — pare e ajuste o tamanho de página`,
      };
    }
  }
  return { ok: true, alunos: todos };
}

function parseNascimento(v: unknown): string | null {
  if (v == null) return null;
  if (typeof v === "number") {
    const d = new Date(v);
    return Number.isFinite(d.getTime()) ? d.toISOString().slice(0, 10) : null;
  }
  const s = String(v).trim();
  const iso = /^(\d{4})-(\d{2})-(\d{2})/.exec(s);
  if (iso) return `${iso[1]}-${iso[2]}-${iso[3]}`;
  const asNum = Number(s);
  if (Number.isFinite(asNum) && asNum > 0) {
    const d = new Date(asNum);
    return Number.isFinite(d.getTime()) ? d.toISOString().slice(0, 10) : null;
  }
  return null;
}

function situacaoParaTexto(codigo: string | undefined): string {
  const c = String(codigo ?? "")
    .trim()
    .toUpperCase();
  return c === "AT" ? "ativo" : (codigo ?? "");
}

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

/** Idade em anos completos, na data de referência. Espelha `calcularIdade` de `students-bulk.functions.ts`. */
function calcularIdade(birthDate: string | null, referencia: Date): number | null {
  if (!birthDate) return null;
  const d = new Date(`${birthDate}T00:00:00Z`);
  if (!Number.isFinite(d.getTime())) return null;
  let idade = referencia.getUTCFullYear() - d.getUTCFullYear();
  const m = referencia.getUTCMonth() - d.getUTCMonth();
  if (m < 0 || (m === 0 && referencia.getUTCDate() < d.getUTCDate())) idade--;
  return idade;
}

type PactoImportRow = {
  matricula: number;
  nome: string;
  birth_date: string | null;
  gender: "M" | "F";
  guardian_phone: string;
  guardian_email: string;
  guardian_name: string;
  enrollment_date: string;
  situacao: string;
  /** `codigo`/`codigoCliente` da Pacto — chave de dedup preferida sobre
   * `matricula` (ver FUNC-33 e migration 20260826010000). Espelha
   * `PactoImportRow.pacto_codigo_cliente` de `students-bulk.functions.ts`. */
  pacto_codigo_cliente: string | null;
};

// ---- plano — espelha reconcilePactoImport (variant fixo "child") -----------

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
type PlanDeactivate = {
  student_id: string;
  external_id: string;
  full_name: string;
  motivo: "status" | "ausente";
};
type Plano = {
  toCreate: PlanCreate[];
  toDeactivate: PlanDeactivate[];
  noChangeCount: number;
  toIgnoreCount: number;
};

async function montarPlano(
  sb: SupaAdmin,
  schoolId: string,
  rows: PactoImportRow[],
  filtroIdade: { ativo: boolean; maxAge: number | null },
): Promise<
  | {
      ok: true;
      plano: Plano;
      totalAtivosComExterno: number;
      retentionGroupId: string;
      inativosGroupId: string;
      codigoBackfills: Map<string, string>;
    }
  | { ok: false; error: string }
> {
  // "Inativos" (holding_kind='inactive') é o destino de quem esta reconciliação
  // desativa — distinto de "Excluídos" (holding_kind='excluded'), que é só a
  // remoção manual de UMA turma pelo ícone de lixeira na tela e nunca mexe em
  // students.is_active. Pedido do dono em 2026-08-25, ver
  // supabase/migrations/20260825000000_alunos_inativos.sql.
  const [retentionRes, inativosRes, existingRes, mapaRes] = await Promise.all([
    sb
      .from("class_groups")
      .select("id")
      .eq("school_id", schoolId)
      .eq("is_holding_class", true)
      .eq("holding_kind", "pending_distribution")
      .eq("is_active", true)
      .eq("audience", "child"),
    sb
      .from("class_groups")
      .select("id")
      .eq("school_id", schoolId)
      .eq("is_holding_class", true)
      .eq("holding_kind", "inactive")
      .eq("is_active", true)
      .eq("audience", "child"),
    sb
      .from("students")
      .select(
        "id, external_id, full_name, is_active, academic_levels(is_adult), " +
          "enrollments!left(status, class_groups(audience))",
      )
      .eq("school_id", schoolId)
      .not("external_id", "is", null),
    // Chave de dedup preferida sobre `matricula` (FUNC-33, migration
    // 20260826010000) — espelha `reconcilePactoImport`.
    sb
      .from("pacto_student_map")
      .select("azulia_student_id, pacto_codigo_cliente")
      .eq("school_id", schoolId)
      .not("pacto_codigo_cliente", "is", null),
  ]);
  if (retentionRes.error)
    return { ok: false, error: `class_groups (retenção): ${retentionRes.error.message}` };
  if (inativosRes.error)
    return { ok: false, error: `class_groups (inativos): ${inativosRes.error.message}` };
  if (existingRes.error) return { ok: false, error: `students: ${existingRes.error.message}` };
  if (mapaRes.error) return { ok: false, error: `pacto_student_map: ${mapaRes.error.message}` };

  const retentionRows = (retentionRes.data ?? []) as { id: string }[];
  if (retentionRows.length !== 1) {
    return {
      ok: false,
      error: `esperava 1 turma de retenção "pending_distribution" para crianças, achou ${retentionRows.length}`,
    };
  }
  const inativosRows = (inativosRes.data ?? []) as { id: string }[];
  if (inativosRows.length !== 1) {
    return {
      ok: false,
      error: `esperava 1 turma "Inativos" para crianças, achou ${inativosRows.length}`,
    };
  }

  type Existente = {
    id: string;
    full_name: string;
    is_active: boolean;
    levelIsAdult: boolean | null;
  };
  const byExt = new Map<string, Existente>();
  const byId = new Map<string, Existente>();
  for (const s of (existingRes.data ?? []) as unknown as Array<{
    id: string;
    external_id: string;
    full_name: string;
    is_active: boolean;
    academic_levels: { is_adult: boolean } | null;
    enrollments: Array<{
      status: string | null;
      // Público da turma — desde 2026-11-03 a turma não tem nível.
      class_groups: { audience: string | null } | null;
    }> | null;
  }>) {
    let audienceIsAdult: boolean | null = s.academic_levels
      ? Boolean(s.academic_levels.is_adult)
      : null;
    const active = (s.enrollments ?? []).find((e) => e.status === "active");
    if (active?.class_groups) {
      const aud = active.class_groups.audience;
      if (aud === "adult") audienceIsAdult = true;
      else if (aud === "child") audienceIsAdult = false;
    }
    const info: Existente = {
      id: s.id,
      full_name: s.full_name,
      is_active: Boolean(s.is_active),
      levelIsAdult: audienceIsAdult,
    };
    byExt.set(String(s.external_id), info);
    byId.set(info.id, info);
  }

  const byCodigo = new Map<string, Existente>();
  for (const m of (mapaRes.data ?? []) as Array<{
    azulia_student_id: string;
    pacto_codigo_cliente: string | null;
  }>) {
    const info = byId.get(m.azulia_student_id);
    const codigo = String(m.pacto_codigo_cliente ?? "").trim();
    if (info && codigo) byCodigo.set(codigo, info);
  }
  const codigoBackfills = new Map<string, string>();

  const totalAtivosComExterno = [...byExt.values()].filter(
    (s) => s.is_active && s.levelIsAdult === false,
  ).length;

  const plano: Plano = { toCreate: [], toDeactivate: [], noChangeCount: 0, toIgnoreCount: 0 };
  const agora = new Date();
  const today = agora.toISOString().slice(0, 10);
  const presentesExt = new Set<string>();

  for (const row of rows) {
    const ext = String(row.matricula);
    const codigo = row.pacto_codigo_cliente?.trim() || "";
    const cur = (codigo && byCodigo.get(codigo)) || byExt.get(ext);
    const activo = isActivo(row.situacao);

    if (cur) {
      presentesExt.add(ext);
      if (codigo && !byCodigo.has(codigo)) codigoBackfills.set(cur.id, codigo);
      if (cur.is_active && !activo) {
        plano.toDeactivate.push({
          student_id: cur.id,
          external_id: ext,
          full_name: cur.full_name,
          motivo: "status",
        });
      } else {
        plano.noChangeCount++;
      }
      continue;
    }

    // Matrícula nova: já veio filtrada por modalidade em `buscarMatriculasPorModalidade`
    // (equivalente a `skipAudienceGate: true` da tela — sem gate de texto aqui).

    // Filtro de idade (2026-08-25) — espelha `reconcilePactoImport`: só afeta
    // matrícula NOVA, nunca desativa quem já existe no Azulia por idade.
    if (filtroIdade.ativo) {
      const idade = calcularIdade(row.birth_date, agora);
      if (idade === null || idade > (filtroIdade.maxAge as number)) {
        plano.toIgnoreCount++;
        continue;
      }
    }

    if (activo) {
      plano.toCreate.push({
        matricula: row.matricula,
        full_name: row.nome,
        birth_date: row.birth_date,
        gender: row.gender,
        guardian_name: row.guardian_name,
        guardian_phone: row.guardian_phone,
        guardian_email: row.guardian_email,
        enrollment_date: row.enrollment_date || today,
        pacto_codigo_cliente: codigo || null,
      });
    } else {
      plano.toIgnoreCount++;
    }
  }

  for (const [ext, s] of byExt.entries()) {
    if (!s.is_active) continue;
    if (s.levelIsAdult !== false) continue;
    if (presentesExt.has(ext)) continue;
    plano.toDeactivate.push({
      student_id: s.id,
      external_id: ext,
      full_name: s.full_name,
      motivo: "ausente",
    });
  }

  return {
    ok: true,
    plano,
    totalAtivosComExterno,
    retentionGroupId: retentionRows[0].id,
    inativosGroupId: inativosRows[0].id,
    codigoBackfills,
  };
}

async function aplicarPlano(
  sb: SupaAdmin,
  schoolId: string,
  plano: Plano,
  retentionGroupId: string,
  inativosGroupId: string,
  codigoBackfills: Map<string, string>,
): Promise<string[]> {
  const errors: string[] = [];
  const today = new Date().toISOString().slice(0, 10);

  for (const c of plano.toCreate) {
    try {
      const { data: st, error: stErr } = await sb
        .from("students")
        .insert({
          school_id: schoolId,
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

      const { error: enErr } = await sb.from("enrollments").insert({
        student_id: st.id,
        class_group_id: retentionGroupId,
        status: "active",
        enrolled_at: c.enrollment_date,
      });
      if (enErr) throw new Error(`enrollments: ${enErr.message}`);

      const { error: mErr } = await sb.from("pacto_student_map").insert({
        school_id: schoolId,
        pacto_matricula_zw: c.matricula,
        azulia_student_id: st.id,
        pacto_codigo_cliente: c.pacto_codigo_cliente,
      });
      if (mErr) throw new Error(`pacto_student_map: ${mErr.message}`);
    } catch (e) {
      errors.push(`criar matrícula ${c.matricula}: ${erroTexto(e)}`);
    }
  }

  // Auto-cura: aluno já existia (matrícula), mas o mapeamento ainda não tinha
  // `pacto_codigo_cliente` — grava agora que apareceu numa rodada de
  // reconciliação. Espelha `reconcilePactoImport`.
  for (const [studentId, codigo] of codigoBackfills) {
    const { error: bErr } = await sb
      .from("pacto_student_map")
      .update({ pacto_codigo_cliente: codigo })
      .eq("school_id", schoolId)
      .eq("azulia_student_id", studentId)
      .is("pacto_codigo_cliente", null);
    if (bErr) errors.push(`atualizar código do cliente do aluno ${studentId}: ${bErr.message}`);
  }

  for (const d of plano.toDeactivate) {
    try {
      const { error: upErr } = await sb
        .from("students")
        .update({ is_active: false, inactive_since: new Date().toISOString() })
        .eq("id", d.student_id)
        .eq("school_id", schoolId);
      if (upErr) throw new Error(upErr.message);

      // Mover no máximo 1 enrollment ativo → turma Inativos. Demais ativos só
      // recebem status='inactive' (sem trocar class_group_id) para não criar
      // duplicatas em Inativos. Espelha `reconcilePactoImport` linha a linha.
      const { data: activeEnrs, error: enrSelErr } = await sb
        .from("enrollments")
        .select("id, enrolled_at")
        .eq("student_id", d.student_id)
        .eq("status", "active")
        .order("enrolled_at", { ascending: false });
      if (enrSelErr) throw new Error(`enrollments select: ${enrSelErr.message}`);
      const activeList = (activeEnrs ?? []) as Array<{ id: string; enrolled_at: string | null }>;
      if (activeList.length > 0) {
        const [firstEnr, ...restEnrs] = activeList;
        const { error: mvErr } = await sb
          .from("enrollments")
          .update({ class_group_id: inativosGroupId, status: "inactive" })
          .eq("id", firstEnr.id);
        if (mvErr) throw new Error(`enrollments move: ${mvErr.message}`);
        if (restEnrs.length > 0) {
          const { error: inErr } = await sb
            .from("enrollments")
            .update({ status: "inactive" })
            .in(
              "id",
              restEnrs.map((e) => e.id),
            );
          if (inErr) throw new Error(`enrollments inactivate: ${inErr.message}`);
        }
      } else {
        const { data: existingExc, error: exErr } = await sb
          .from("enrollments")
          .select("id")
          .eq("student_id", d.student_id)
          .eq("class_group_id", inativosGroupId)
          .limit(1);
        if (exErr) throw new Error(`enrollments existing: ${exErr.message}`);
        if ((existingExc ?? []).length === 0) {
          const { error: insErr } = await sb.from("enrollments").insert({
            student_id: d.student_id,
            class_group_id: inativosGroupId,
            status: "inactive",
            enrolled_at: today,
          });
          if (insErr) throw new Error(`enrollments insert: ${insErr.message}`);
        }
      }

      const nowIso = new Date().toISOString();
      const { error: histErr } = await sb
        .from("student_class_history")
        .update({ ended_at: nowIso })
        .eq("student_id", d.student_id)
        .is("ended_at", null);
      if (histErr) throw new Error(`student_class_history: ${histErr.message}`);
    } catch (e) {
      errors.push(`desativar matrícula ${d.external_id}: ${erroTexto(e)}`);
    }
  }

  return errors;
}

// ---- notificações ------------------------------------------------------

async function notificarChegadaEmLote(sb: SupaAdmin, schoolId: string, quantidade: number) {
  const { data: membros, error } = await sb
    .from("school_members")
    .select("user_id")
    .eq("school_id", schoolId)
    .eq("is_active", true)
    .in("role", ["manager", "coordinator"]);
  if (error) {
    console.error("[pacto-reconciliacao] school_members:", error.message);
    return;
  }

  const desde = new Date(Date.now() - JANELA_AGREGACAO_MS).toISOString();
  for (const membro of (membros ?? []) as Array<{ user_id: string }>) {
    const { data: existente } = await sb
      .from("notifications")
      .select("id, data")
      .eq("user_id", membro.user_id)
      .eq("school_id", schoolId)
      .eq("type", "students_pending_allocation")
      .is("read_at", null)
      .gte("created_at", desde)
      .order("created_at", { ascending: false })
      .limit(1)
      .maybeSingle();

    if (existente) {
      const antes = Number((existente.data as Json | null)?.quantidade ?? 0);
      const total = antes + quantidade;
      await sb
        .from("notifications")
        .update({
          message: `${total} alunos chegaram da Pacto e estão na fila de alocação.`,
          data: { quantidade: total, origem: "pacto_reconciliacao" },
        })
        .eq("id", existente.id);
    } else {
      await sb.from("notifications").insert({
        user_id: membro.user_id,
        school_id: schoolId,
        type: "students_pending_allocation",
        title: "Novos alunos aguardando turma",
        message:
          quantidade === 1
            ? "1 aluno chegou da Pacto e está na fila de alocação."
            : `${quantidade} alunos chegaram da Pacto e estão na fila de alocação.`,
        data: { quantidade, origem: "pacto_reconciliacao" },
      });
    }
  }
}

async function notificarPausa(sb: SupaAdmin, schoolId: string, schoolName: string, motivo: string) {
  const { data: admins, error } = await sb.from("azulia_admins").select("id");
  if (error) {
    console.error("[pacto-reconciliacao] azulia_admins:", error.message);
    return;
  }
  for (const a of (admins ?? []) as Array<{ id: string }>) {
    await sb.from("notifications").insert({
      user_id: a.id,
      school_id: schoolId,
      type: "integration_paused",
      title: `Integração Pacto pausada — ${schoolName}`,
      message: motivo,
      data: { origem: "pacto_reconciliacao" },
    });
  }
}

// ---- orquestração por academia ------------------------------------------

type EscolaPacto = {
  school_id: string;
  school_name: string;
  empresa_id: number;
  api_base_url: string | null;
  modalidades_selecionadas: string[];
  deactivation_limit_pct: number;
  age_filter_active: boolean;
  age_filter_max_age: number | null;
};

async function processarEscola(sb: SupaAdmin, escola: EscolaPacto) {
  const { data: runRow, error: runInsErr } = await sb
    .from("pacto_sync_runs")
    .insert({ school_id: escola.school_id, kind: "reconciliation", status: "running" })
    .select("id")
    .single();
  if (runInsErr || !runRow) {
    console.error(
      `[pacto-reconciliacao] ${escola.school_name}: pacto_sync_runs insert:`,
      runInsErr?.message,
    );
    return;
  }
  const runId = runRow.id as string;

  const finalizar = (campos: Record<string, unknown>) =>
    sb
      .from("pacto_sync_runs")
      .update({ finished_at: new Date().toISOString(), ...campos })
      .eq("id", runId);

  try {
    if (escola.modalidades_selecionadas.length === 0) {
      await finalizar({
        status: "error",
        message: 'nenhuma modalidade selecionada em "Modalidades"',
      });
      return;
    }

    const { data: chave, error: chaveErr } = await sb.rpc("pacto_get_credential", {
      p_school_id: escola.school_id,
    });
    if (chaveErr || !chave) {
      await finalizar({
        status: "error",
        message: `cofre: ${chaveErr?.message ?? "chave ausente"}`,
      });
      return;
    }
    const baseUrl = escola.api_base_url ?? PACTO_BASE_PADRAO;

    // Trava A, parte 1: catálogo/escopo de modalidade incompleto → nada se aplica.
    const busca = await buscarMatriculasPorModalidade(
      baseUrl,
      escola.empresa_id,
      chave,
      escola.modalidades_selecionadas,
    );
    if (!busca.ok) {
      await finalizar({ status: "partial", message: busca.error });
      return;
    }

    // Trava A, parte 2: listagem de alunos incompleta → nada se aplica. Mesma
    // regra "todas as páginas ou nenhuma" de `buscarTodasPaginas`.
    const pag = await buscarTodasPaginas(baseUrl, escola.empresa_id, chave);
    if (!pag.ok) {
      await finalizar({ status: "partial", message: pag.error });
      return;
    }

    const rows: PactoImportRow[] = [];
    for (const a of pag.alunos) {
      const achado = dadosDoAluno(busca.escopo, a);
      if (!achado) continue; // fora das modalidades selecionadas
      const matricula = Number(a.matriculaZW ?? a.codigoExterno);
      if (!Number.isFinite(matricula) || matricula <= 0) continue;
      const sexo = String(a.sexo ?? "")
        .trim()
        .toUpperCase();
      rows.push({
        matricula,
        nome: String(a.nome ?? "").trim(),
        birth_date: parseNascimento(a.dataNascimento),
        gender: sexo === "M" ? "M" : "F",
        guardian_phone: a.fones?.[0]?.numero?.trim() || PLACEHOLDER_PHONE,
        guardian_email: a.emails?.[0]?.trim() || PLACEHOLDER_EMAIL,
        guardian_name: PLACEHOLDER_NAME,
        enrollment_date: new Date().toISOString().slice(0, 10),
        situacao: situacaoParaTexto(a.situacaoAluno),
        pacto_codigo_cliente: achado.codigo,
      });
    }

    const montado = await montarPlano(sb, escola.school_id, rows, {
      ativo: escola.age_filter_active,
      maxAge: escola.age_filter_max_age,
    });
    if (!montado.ok) {
      await finalizar({ status: "error", message: montado.error, listed_count: rows.length });
      return;
    }
    const { plano, totalAtivosComExterno, retentionGroupId, inativosGroupId, codigoBackfills } =
      montado;

    const planoResumo = {
      toCreate: plano.toCreate.map((c) => ({ matricula: c.matricula, full_name: c.full_name })),
      toDeactivate: plano.toDeactivate.map((d) => ({
        external_id: d.external_id,
        full_name: d.full_name,
        motivo: d.motivo,
      })),
      noChangeCount: plano.noChangeCount,
      toIgnoreCount: plano.toIgnoreCount,
    };

    // Trava B: desativação em massa não se aplica sozinha.
    const pctDesativado =
      totalAtivosComExterno > 0 ? (plano.toDeactivate.length / totalAtivosComExterno) * 100 : 0;
    if (totalAtivosComExterno > 0 && pctDesativado > escola.deactivation_limit_pct) {
      const motivo =
        `${plano.toDeactivate.length} de ${totalAtivosComExterno} aluno(s) ativos ` +
        `(${pctDesativado.toFixed(1)}%) seriam desativados nesta rodada — acima do limite de ` +
        `${escola.deactivation_limit_pct}%. Nada foi aplicado; "Retomar integração" em ` +
        `/integracoes libera a próxima rodada.`;

      await sb
        .from("school_pacto_sync")
        .update({
          paused_at: new Date().toISOString(),
          paused_reason: motivo,
          paused_run_id: runId,
        })
        .eq("school_id", escola.school_id);
      await notificarPausa(sb, escola.school_id, escola.school_name, motivo);

      await finalizar({
        status: "paused",
        applied: false,
        listed_count: rows.length,
        created_count: plano.toCreate.length,
        deactivated_count: plano.toDeactivate.length,
        unchanged_count: plano.noChangeCount,
        ignored_count: plano.toIgnoreCount,
        plan: planoResumo,
        message: motivo,
      });
      return;
    }

    const errors = await aplicarPlano(
      sb,
      escola.school_id,
      plano,
      retentionGroupId,
      inativosGroupId,
      codigoBackfills,
    );

    await finalizar({
      status: errors.length > 0 ? "partial" : "ok",
      applied: true,
      listed_count: rows.length,
      created_count: plano.toCreate.length,
      deactivated_count: plano.toDeactivate.length,
      unchanged_count: plano.noChangeCount,
      ignored_count: plano.toIgnoreCount,
      plan: planoResumo,
      message: errors.length > 0 ? errors.join("; ").slice(0, 2000) : null,
    });

    if (plano.toCreate.length > 0) {
      await notificarChegadaEmLote(sb, escola.school_id, plano.toCreate.length);
    }
  } catch (e) {
    console.error(`[pacto-reconciliacao] ${escola.school_name}:`, e);
    await finalizar({ status: "error", message: erroTexto(e) });
  }
}

// ---- entrada -------------------------------------------------------------

Deno.serve(async (req: Request) => {
  if (req.method !== "POST") {
    return new Response("método não suportado", { status: 405 });
  }

  const sb = admin();

  const { data: escolas, error: escolasErr } = await sb
    .from("school_pacto_sync")
    .select(
      "school_id, empresa_id, api_base_url, secret_id, modalidades_selecionadas, " +
        "deactivation_limit_pct, age_filter_active, age_filter_max_age, " +
        "schools!inner(name, integration_vendor, is_active)",
    )
    .eq("reconciliation_active", true)
    .is("paused_at", null)
    .not("secret_id", "is", null)
    .eq("schools.integration_vendor", "pacto")
    .eq("schools.is_active", true);

  if (escolasErr) {
    console.error("[pacto-reconciliacao] school_pacto_sync:", escolasErr.message);
    return new Response(JSON.stringify({ ok: false, error: escolasErr.message }), {
      status: 500,
      headers: { "content-type": "application/json" },
    });
  }

  const lista = (escolas ?? []) as unknown as Array<{
    school_id: string;
    empresa_id: number;
    api_base_url: string | null;
    modalidades_selecionadas: string[] | null;
    deactivation_limit_pct: number;
    age_filter_active: boolean | null;
    age_filter_max_age: number | null;
    schools: { name: string } | null;
  }>;

  // Sequencial, de propósito: uma academia de cada vez, sem concorrência —
  // é a mesma cautela de "nada de varredura agressiva" (AGENTS.md, regra 4),
  // só que automática em vez de manual.
  for (const escola of lista) {
    await processarEscola(sb, {
      school_id: escola.school_id,
      school_name: escola.schools?.name ?? escola.school_id,
      empresa_id: escola.empresa_id,
      api_base_url: escola.api_base_url,
      modalidades_selecionadas: escola.modalidades_selecionadas ?? [],
      deactivation_limit_pct: escola.deactivation_limit_pct,
      age_filter_active: Boolean(escola.age_filter_active),
      age_filter_max_age: escola.age_filter_max_age ?? null,
    });
  }

  return new Response(JSON.stringify({ ok: true, escolas: lista.length }), {
    status: 200,
    headers: { "content-type": "application/json" },
  });
});
