import { createServerFn } from "@tanstack/react-start";
import type { SupabaseClient } from "@supabase/supabase-js";
import {
  exigirAdminAzulia,
  exigirVendorPacto,
  PACTO_BASE_PADRAO,
} from "./pacto-credencial.functions";
import type { PactoImportRow, ReconcilePlan } from "./students-bulk.functions";

// -----------------------------------------------------------------------------
// Carga inicial de alunos a partir da API da Pacto (cena 06 do relatório,
// decidida em 2026-08-21: a fonte é a API, não mais a planilha).
//
// Esta função só busca e normaliza — quem decide criar/desativar/ignorar é o
// mesmo `reconcilePactoImport` (`students-bulk.functions.ts`) que já roda em
// produção para o importador de planilha. Não duplicamos aquela lógica aqui;
// só produzimos o mesmo `PactoImportRow[]` a partir de uma fonte diferente.
//
// Duas fontes, combinadas:
//   1. `GET /psec/alunos` (paginado) — dados ricos do cliente (nascimento,
//      sexo, telefone, e-mail, situação). Não tem modalidade.
//   2. `GET /psec/modalidades/all` (nome → id do catálogo geral, o mesmo que
//      `listarModalidadesPacto` usa) → `/gestao-turma/turmas/{codModalidade}`
//      → `/gestao-turmas/alunos` (filtro `turma`) — o caminho que a Pacto expõe
//      para saber QUAIS matrículas pertencem às modalidades que o admin marcou
//      no picker (ver `analise/02-funcionamento/api-pacto-endpoints.md` §7).
//      Usamos só o campo `matricula` dessas respostas, como um filtro de
//      escopo — a ficha do aluno em si continua vindo de (1). O passo de
//      horário (`/gestao-turma/horarios/{codTurma}`) saiu da cascata em
//      2026-08-24: `/gestao-turmas/alunos` aceita filtrar só por `turma`, sem
//      precisar do horário como parâmetro adicional.
//
// `buscarMatriculasPorModalidade` faz (2) e devolve o conjunto de alunos em
// escopo (com a(s) modalidade(s) que trouxe cada um, para o campo `modalidades`
// da linha). `buscarAlunosPacto` cruza esse conjunto com (1) — ver
// `dadosDoAluno` logo abaixo.
//
// **Correção 2026-08-26 — bug real, não só suposição.** O casamento era só por
// `matricula` (string, `/gestao-turmas/alunos`) contra `matriculaZW`/
// `codigoExterno` (`/psec/alunos`): campos de subsistemas diferentes, cujo
// nome parecido nunca foi garantia de conteúdo igual — e não batiam. Sintoma:
// "alunos visíveis" (cena da tela que só passa por `/gestao-turmas/alunos`)
// mostrava um número > 0, mas "Trazer alunos da Pacto" (que cruza contra
// `/psec/alunos`) voltava vazio. O schema oficial da Pacto
// (`referencia/pacto/schemas.json`, `AlunoTurmaDTOzwBack` ×
// `AlunoResponseTOtreinoApi`) mostra que as duas respostas trazem
// `codigoCliente` (integer) com o mesmo nome e a mesma descrição ("Código do
// cliente") — chave de casamento muito mais confiável. `buscarMatriculasPorModalidade`
// agora indexa por `codigoCliente` (primário) e por `matricula` (reforço, para
// quando faltar `codigoCliente`). Ainda não confirmado ao vivo contra a
// academia piloto (mesma ressalva de sempre — precisa de chamada autenticada
// real), mas `codigoCliente` é uma suposição bem mais forte.
//
// **Confirmado ao vivo em 2026-08-26 (mesmo dia) — o schema oficial estava
// errado, não só desatualizado.** Uma chamada real a `/gestao-turmas/alunos`
// devolveu `codigo` (não `codigoCliente`), `fimMatri` em `"dd/MM/yyyy"` (não
// `dataFim` em date-time) e `reposicao` como string `"Sim"/"Não"` (não
// boolean) — nenhum dos três bate com `AlunoTurmaDTOzwBack` em
// `referencia/pacto/schemas.json`. Resultado prático: `codigoCliente` nunca
// existia nessa resposta, `porCodigoCliente` nunca era populado, e "Trazer
// alunos da Pacto" caía sempre no mesmo casamento por matrícula que já era
// sabido furado (comentário acima) — sintoma batido: contagem "visível na
// Pacto" > 0, botão "Trazer alunos" devolvia 0. Ver achado FUNC-33.
//
// Lacuna que a documentação oficial da Pacto não fecha (ver
// `analise/02-funcionamento/api-pacto-endpoints.md` §6 e §7.6): o formato de
// `dataNascimento` não foi confirmado contra uma chamada real (ISO vs.
// epoch-ms). `parseNascimento` tenta os dois.
// -----------------------------------------------------------------------------

function validarEntrada(input: { accessToken?: unknown; school_id?: unknown }) {
  const accessToken = String(input?.accessToken ?? "").trim();
  const school_id = String(input?.school_id ?? "").trim();
  if (!accessToken) throw new Error("Sessão inválida");
  if (!/^[0-9a-f-]{36}$/i.test(school_id)) throw new Error("school_id inválido");
  return { accessToken, school_id };
}

// ---- busca paginada -------------------------------------------------------

/** A API não devolve total de páginas — paramos quando a página vem curta. */
const PAGE_SIZE = 200;
/** Trava de segurança contra loop infinito, mesmo padrão do conector órfão. */
const MAX_PAGES = 50;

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

/**
 * Busca todas as páginas ou nenhuma. Uma página que falha no meio do caminho
 * não vira "os alunos que consegui listar" — isso desativaria por engano, numa
 * rodada futura, os alunos reais que só não couberam na resposta parcial.
 */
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
        headers: {
          Authorization: `Bearer ${chave}`,
          empresaId: String(empresaId),
          Accept: "application/json",
        },
      });
    } catch (e) {
      console.error("[pacto-carga-inicial] rede:", e);
      return {
        ok: false,
        error: `Falha de rede ao falar com a Pacto (página ${page}) — nada foi importado.`,
      };
    }
    if (!resp.ok) {
      console.error("[pacto-carga-inicial] HTTP", resp.status, "página", page);
      return {
        ok: false,
        error: `A Pacto respondeu HTTP ${resp.status} (página ${page}) — nada foi importado.`,
      };
    }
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
        error: `Mais de ${MAX_PAGES * PAGE_SIZE} alunos na Pacto — pare e ajuste o tamanho de página antes de continuar.`,
      };
    }
  }
  return { ok: true, alunos: todos };
}

// ---- escopo por modalidade (Gestão de Turmas) ------------------------------

/** Trava contra seleção grande demais ou catálogo com problema — mesmo
 * espírito de `MAX_PAGES`, adaptado para a cascata modalidade→turma→alunos. */
const MAX_TURMAS_TOTAL = 300;

/** `/gestao-turmas/alunos` devolve `inicioMatri`/`fimMatri` em `"dd/MM/yyyy"`,
 * não no `date-time` que o schema oficial documenta (confirmado ao vivo em
 * 2026-08-26 — ver comentário no topo do arquivo). */
function parseDataBr(s: string | null | undefined): Date | null {
  const m = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(String(s ?? "").trim());
  if (!m) return null;
  const d = new Date(Number(m[3]), Number(m[2]) - 1, Number(m[1]));
  return Number.isFinite(d.getTime()) ? d : null;
}

type ModalidadePsec = { id?: number; nome?: string };
type TurmaGestaoTurma = { codigo?: number };
/** Campos como a API realmente devolve (confirmado ao vivo em 2026-08-26) —
 * não como `AlunoTurmaDTOzwBack` documenta. Ver comentário no topo do arquivo. */
type AlunoGestaoTurma = {
  codigo?: number | string;
  matricula?: string;
  reposicao?: string;
  fimMatri?: string | null;
};

/**
 * Resultado de `buscarMatriculasPorModalidade`: índices para o mesmo
 * conjunto de alunos em escopo, por causa da correção 2026-08-26 (ver
 * comentário do topo do arquivo). `porCodigoCliente` é a chave confiável
 * (mesmo campo, mesmo tipo, mesma descrição nas duas respostas da Pacto);
 * `porMatricula` é mantido como reforço para quando `codigoCliente` faltar.
 * `codigoPorMatricula` vem de graça da mesma linha de `/gestao-turmas/alunos`
 * (ela tem `codigo` e `matricula` juntos) — permite recuperar o `codigo` do
 * aluno mesmo quando o casamento com `/psec/alunos` só bateu por matrícula,
 * pra gravar em `pacto_student_map.pacto_codigo_cliente` (dedup mais robusto
 * que matrícula em importações futuras — matrícula é por contrato).
 */
type EscopoModalidade = {
  porCodigoCliente: Map<string, Set<string>>;
  porMatricula: Map<string, Set<string>>;
  codigoPorMatricula: Map<string, string>;
};

/** Uma linha de `/psec/alunos` está em escopo se bater em qualquer um dos dois índices. */
function dadosDoAluno(
  escopo: EscopoModalidade,
  a: PactoAlunoApi,
): { modalidades: Set<string>; codigo: string | null } | undefined {
  const codigoCliente = String(a.codigoCliente ?? "").trim();
  if (codigoCliente) {
    const porCodigo = escopo.porCodigoCliente.get(codigoCliente);
    if (porCodigo) return { modalidades: porCodigo, codigo: codigoCliente };
  }
  const ext = String(a.matriculaZW ?? a.codigoExterno ?? "").trim();
  const porMat = escopo.porMatricula.get(ext);
  if (!porMat) return undefined;
  return { modalidades: porMat, codigo: escopo.codigoPorMatricula.get(ext) ?? null };
}

/** Cada aluno distinto do escopo, com as duas chaves possíveis (uma delas
 * pode faltar). Usado por `contarAlunosPactoPorModalidade` pra descontar
 * quem já foi importado — não por `dadosDoAluno`, que casa contra uma linha
 * específica de `/psec/alunos`. */
function alunosDistintos(escopo: EscopoModalidade): { matricula: string | null; codigo: string | null }[] {
  const vistoCodigo = new Set<string>();
  const lista: { matricula: string | null; codigo: string | null }[] = [];
  for (const matricula of escopo.porMatricula.keys()) {
    const codigo = escopo.codigoPorMatricula.get(matricula) ?? null;
    if (codigo) vistoCodigo.add(codigo);
    lista.push({ matricula, codigo });
  }
  for (const codigo of escopo.porCodigoCliente.keys()) {
    if (!vistoCodigo.has(codigo)) lista.push({ matricula: null, codigo });
  }
  return lista;
}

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
    console.error("[pacto-carga-inicial] rede:", url, e);
    return { ok: false, error: `Falha de rede ao falar com a Pacto (${url}).` };
  }
  if (!resp.ok) {
    console.error("[pacto-carga-inicial] HTTP", resp.status, url);
    return { ok: false, error: `A Pacto respondeu HTTP ${resp.status} (${url}).` };
  }
  const data = (await resp.json().catch(() => null)) as T | null;
  if (data == null) return { ok: false, error: `Resposta inválida da Pacto (${url}).` };
  return { ok: true, data };
}

/** Os envelopes zwBack sempre trazem `{content:[...]}`, mas aceita array puro também. */
function conteudoDe<T>(payload: unknown): T[] {
  if (Array.isArray(payload)) return payload as T[];
  const c = (payload as { content?: unknown } | null)?.content;
  return Array.isArray(c) ? (c as T[]) : [];
}

/**
 * Resolve as modalidades selecionadas no picker em um conjunto de matrículas,
 * via `/psec/modalidades/all` → `/gestao-turma/turmas/{codModalidade}` →
 * `/gestao-turmas/alunos` (filtro `turma`). Devolve, por matrícula, quais
 * modalidades selecionadas a trouxeram — uma turma pode atender mais de uma
 * (decisão do dono: turma combinada não é separada por código).
 */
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
      error:
        `Modalidade(s) não encontrada(s) no catálogo atual da Pacto: ${naoEncontradas.join(", ")}. ` +
        `Abra "Modalidades", clique em "Atualizar lista" e salve a seleção de novo.`,
    };
  }

  // turma -> nomes de modalidade selecionados que a apontaram como sua
  const turmaParaModalidades = new Map<number, Set<string>>();
  for (const { nome, codigo } of nomesEmEscopo) {
    const turmas = await pactoGetJson<unknown>(
      `${baseUrl}/gestao-turma/turmas/${codigo}`,
      chave,
      empresaId,
    );
    if (!turmas.ok) return { ok: false, error: `turmas da modalidade "${nome}": ${turmas.error}` };
    for (const t of conteudoDe<TurmaGestaoTurma>(turmas.data)) {
      const codTurma = Number(t.codigo);
      if (!Number.isFinite(codTurma)) continue;
      if (!turmaParaModalidades.has(codTurma)) {
        if (turmaParaModalidades.size >= MAX_TURMAS_TOTAL) {
          return {
            ok: false,
            error: `Mais de ${MAX_TURMAS_TOTAL} turmas nas modalidades selecionadas — reduza a seleção.`,
          };
        }
        turmaParaModalidades.set(codTurma, new Set());
      }
      turmaParaModalidades.get(codTurma)!.add(nome);
    }
  }

  const porCodigoCliente = new Map<string, Set<string>>();
  const porMatricula = new Map<string, Set<string>>();
  const codigoPorMatricula = new Map<string, string>();
  for (const [codTurma, nomesDaTurma] of turmaParaModalidades) {
    const qs = new URLSearchParams({ filters: JSON.stringify({ turma: codTurma }) });
    const alunos = await pactoGetJson<unknown>(
      `${baseUrl}/gestao-turmas/alunos?${qs.toString()}`,
      chave,
      empresaId,
    );
    if (!alunos.ok) {
      return { ok: false, error: `alunos da turma ${codTurma}: ${alunos.error}` };
    }
    for (const a of conteudoDe<AlunoGestaoTurma>(alunos.data)) {
      if (a.reposicao === "Sim") continue; // reposição não define a categoria do aluno
      const fimMatri = parseDataBr(a.fimMatri);
      if (fimMatri && fimMatri.getTime() < Date.now()) continue; // matrícula na turma já encerrada
      const codigoCliente = String(a.codigo ?? "").trim();
      const matricula = String(a.matricula ?? "").trim();
      if (!codigoCliente && !matricula) continue;
      if (codigoCliente) {
        if (!porCodigoCliente.has(codigoCliente)) porCodigoCliente.set(codigoCliente, new Set());
        for (const nome of nomesDaTurma) porCodigoCliente.get(codigoCliente)!.add(nome);
      }
      if (matricula) {
        if (!porMatricula.has(matricula)) porMatricula.set(matricula, new Set());
        for (const nome of nomesDaTurma) porMatricula.get(matricula)!.add(nome);
        if (codigoCliente) codigoPorMatricula.set(matricula, codigoCliente);
      }
    }
  }

  return { ok: true, escopo: { porCodigoCliente, porMatricula, codigoPorMatricula } };
}

// ---- normalização (Pacto → PactoImportRow) --------------------------------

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

function mapAluno(
  a: PactoAlunoApi,
  modalidadesTexto: string,
  codigoCliente: string | null,
): PactoImportRow | null {
  const matricula = Number(a.matriculaZW ?? a.codigoExterno);
  if (!Number.isFinite(matricula) || matricula <= 0) return null;
  const sexo = String(a.sexo ?? "")
    .trim()
    .toUpperCase();
  return {
    matricula,
    nome: String(a.nome ?? "").trim(),
    birth_date: parseNascimento(a.dataNascimento),
    gender: sexo === "M" ? "M" : sexo === "F" ? "F" : null,
    guardian_phone: a.fones?.[0]?.numero?.trim() || null,
    guardian_email: a.emails?.[0]?.trim() || null,
    guardian_name: null,
    enrollment_date: null,
    modalidades: modalidadesTexto,
    situacao: situacaoParaTexto(a.situacaoAluno),
    pacto_codigo_cliente: codigoCliente,
  };
}

/** Checagens e dados de conexão comuns a `buscarAlunosPacto` e `contarAlunosPactoPorModalidade`. */
async function prepararEscopoPacto(
  admin: SupabaseClient,
  accessToken: string,
  schoolId: string,
): Promise<
  | {
      ok: true;
      baseUrl: string;
      empresaId: number;
      chave: string;
      modalidadesSelecionadas: string[];
    }
  | { ok: false; error: string }
> {
  const quem = await exigirAdminAzulia(admin, accessToken);
  if (!quem.ok) return { ok: false, error: quem.erro };

  const vendorOk = await exigirVendorPacto(admin, schoolId);
  if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

  const { data: cfg, error: cfgErr } = await admin
    .from("school_pacto_sync")
    .select("empresa_id, api_base_url, secret_id, connection_ok, modalidades_selecionadas")
    .eq("school_id", schoolId)
    .maybeSingle();
  if (cfgErr) return { ok: false, error: `school_pacto_sync: ${cfgErr.message}` };
  if (!cfg?.secret_id) return { ok: false, error: "Cadastre a credencial primeiro" };
  if (!cfg.connection_ok) {
    return { ok: false, error: "Teste a conexão com sucesso antes de trazer os alunos" };
  }
  const modalidadesSelecionadas = (cfg.modalidades_selecionadas as string[] | null) ?? [];
  if (modalidadesSelecionadas.length === 0) {
    return {
      ok: false,
      error: 'Selecione ao menos uma modalidade em "Modalidades" antes de trazer os alunos.',
    };
  }

  const { data: chave, error: chaveErr } = await admin.rpc("pacto_get_credential", {
    p_school_id: schoolId,
  });
  if (chaveErr) return { ok: false, error: `cofre: ${chaveErr.message}` };
  if (!chave) return { ok: false, error: "Chave da Pacto não encontrada no cofre" };

  return {
    ok: true,
    baseUrl: cfg.api_base_url ?? PACTO_BASE_PADRAO,
    empresaId: cfg.empresa_id,
    chave,
    modalidadesSelecionadas,
  };
}

export const buscarAlunosPacto = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string }) => validarEntrada(input))
  .handler(
    async ({
      data,
    }): Promise<{ ok: true; rows: PactoImportRow[] } | { ok: false; error: string }> => {
      const { getSupabaseAdmin } = await import("./supabase-admin.server");
      const admin = getSupabaseAdmin();

      const escopoCfg = await prepararEscopoPacto(admin, data.accessToken, data.school_id);
      if (!escopoCfg.ok) return { ok: false, error: escopoCfg.error };
      const { baseUrl, empresaId, chave, modalidadesSelecionadas } = escopoCfg;

      const busca = await buscarMatriculasPorModalidade(
        baseUrl,
        empresaId,
        chave,
        modalidadesSelecionadas,
      );
      if (!busca.ok) return { ok: false, error: busca.error };

      const pag = await buscarTodasPaginas(baseUrl, empresaId, chave);
      if (!pag.ok) return { ok: false, error: pag.error };

      const rows = pag.alunos
        .map((a) => {
          const achado = dadosDoAluno(busca.escopo, a);
          if (!achado) return null; // fora das modalidades selecionadas
          return mapAluno(a, [...achado.modalidades].join(", "), achado.codigo);
        })
        .filter((r): r is PactoImportRow => r !== null);

      return { ok: true, rows };
    },
  );

/**
 * Contagem de alunos NOVOS (ainda não importados) em escopo — sem paginar
 * `/psec/alunos` inteiro, mais barato que `buscarAlunosPacto`, pra atualizar
 * "quantos alunos dá pra trazer" logo depois de salvar a seleção de
 * modalidades. Desconta quem já existe no Azulia usando a mesma prioridade de
 * `reconcilePactoImport` (`codigo`/`codigoCliente` primeiro, matrícula como
 * fallback — ver comentário de `PactoImportRow` em `students-bulk.functions.ts`)
 * — pedido do dono em 2026-08-26 pra essa contagem refletir a garantia de
 * não duplicar, e não só "quantos a Pacto mostra".
 */
export const contarAlunosPactoPorModalidade = createServerFn({ method: "POST" })
  .inputValidator((input: { accessToken: string; school_id: string }) => validarEntrada(input))
  .handler(
    async ({ data }): Promise<{ ok: true; quantidade: number } | { ok: false; error: string }> => {
      const { getSupabaseAdmin } = await import("./supabase-admin.server");
      const admin = getSupabaseAdmin();

      const escopoCfg = await prepararEscopoPacto(admin, data.accessToken, data.school_id);
      if (!escopoCfg.ok) return { ok: false, error: escopoCfg.error };
      const { baseUrl, empresaId, chave, modalidadesSelecionadas } = escopoCfg;

      const busca = await buscarMatriculasPorModalidade(
        baseUrl,
        empresaId,
        chave,
        modalidadesSelecionadas,
      );
      if (!busca.ok) return { ok: false, error: busca.error };

      const alunos = alunosDistintos(busca.escopo);
      if (alunos.length === 0) return { ok: true, quantidade: 0 };

      const matriculas = alunos.flatMap((a) => (a.matricula ? [a.matricula] : []));
      const codigos = alunos.flatMap((a) => (a.codigo ? [a.codigo] : []));

      const [extRes, mapaRes] = await Promise.all([
        matriculas.length > 0
          ? admin
              .from("students")
              .select("external_id")
              .eq("school_id", data.school_id)
              .in("external_id", matriculas)
          : Promise.resolve({ data: [] as { external_id: string }[], error: null }),
        codigos.length > 0
          ? admin
              .from("pacto_student_map")
              .select("pacto_codigo_cliente")
              .eq("school_id", data.school_id)
              .in("pacto_codigo_cliente", codigos)
          : Promise.resolve({ data: [] as { pacto_codigo_cliente: string | null }[], error: null }),
      ]);
      if (extRes.error) return { ok: false, error: `students: ${extRes.error.message}` };
      if (mapaRes.error) return { ok: false, error: `pacto_student_map: ${mapaRes.error.message}` };

      const matriculasExistentes = new Set(
        (extRes.data ?? []).map((r) => String((r as { external_id: string }).external_id)),
      );
      const codigosExistentes = new Set(
        (mapaRes.data ?? [])
          .map((r) => (r as { pacto_codigo_cliente: string | null }).pacto_codigo_cliente)
          .filter((c): c is string => Boolean(c)),
      );

      const novos = alunos.filter(
        (a) =>
          !(a.codigo && codigosExistentes.has(a.codigo)) &&
          !(a.matricula && matriculasExistentes.has(a.matricula)),
      );

      return { ok: true, quantidade: novos.length };
    },
  );

// ---- registro da rodada + notificação --------------------------------------

/** Mesma janela de agregação de `notificarFilaDeAlocacao` (supabase/functions/pacto-webhook). */
const JANELA_AGREGACAO_MS = 15 * 60 * 1000;

async function notificarChegadaEmLote(admin: SupabaseClient, schoolId: string, quantidade: number) {
  const { data: membros, error: membrosErr } = await admin
    .from("school_members")
    .select("user_id")
    .eq("school_id", schoolId)
    .eq("is_active", true)
    .in("role", ["manager", "coordinator"]);
  if (membrosErr) {
    console.error("[pacto-carga-inicial] school_members:", membrosErr.message);
    return;
  }

  const desde = new Date(Date.now() - JANELA_AGREGACAO_MS).toISOString();

  for (const membro of (membros ?? []) as Array<{ user_id: string }>) {
    const { data: existente } = await admin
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
      const antes = Number((existente.data as { quantidade?: number } | null)?.quantidade ?? 0);
      const total = antes + quantidade;
      await admin
        .from("notifications")
        .update({
          message: `${total} alunos chegaram da Pacto e estão na fila de alocação.`,
          data: { quantidade: total, origem: "pacto_carga_inicial" },
        })
        .eq("id", existente.id);
    } else {
      await admin.from("notifications").insert({
        user_id: membro.user_id,
        school_id: schoolId,
        type: "students_pending_allocation",
        title: "Novos alunos aguardando turma",
        message:
          quantidade === 1
            ? "1 aluno chegou da Pacto e está na fila de alocação."
            : `${quantidade} alunos chegaram da Pacto e estão na fila de alocação.`,
        data: { quantidade, origem: "pacto_carga_inicial" },
      });
    }
  }
}

export const registrarCargaInicialPacto = createServerFn({ method: "POST" })
  .inputValidator(
    (input: {
      accessToken: string;
      school_id: string;
      listed_count: number;
      plan: ReconcilePlan;
      applied: boolean;
      errors?: string[];
    }) => {
      const base = validarEntrada(input);
      if (!input?.plan || typeof input.plan !== "object") throw new Error("plan inválido");
      return {
        ...base,
        listed_count: Number(input.listed_count) || 0,
        plan: input.plan,
        applied: Boolean(input.applied),
        errors: Array.isArray(input.errors) ? input.errors.map(String) : [],
      };
    },
  )
  .handler(async ({ data }): Promise<{ ok: true } | { ok: false; error: string }> => {
    const { getSupabaseAdmin } = await import("./supabase-admin.server");
    const admin = getSupabaseAdmin();

    const quem = await exigirAdminAzulia(admin, data.accessToken);
    if (!quem.ok) return { ok: false, error: quem.erro };

    const vendorOk = await exigirVendorPacto(admin, data.school_id);
    if (!vendorOk.ok) return { ok: false, error: vendorOk.erro };

    const nowIso = new Date().toISOString();
    const { error: runErr } = await admin.from("pacto_sync_runs").insert({
      school_id: data.school_id,
      kind: "initial_load",
      status: data.errors.length > 0 ? "partial" : "ok",
      started_at: nowIso,
      finished_at: nowIso,
      listed_count: data.listed_count,
      created_count: data.plan.toCreate.length,
      deactivated_count: data.plan.toDeactivate.length,
      unchanged_count: data.plan.noChange.length,
      ignored_count: data.plan.toIgnore.length,
      applied: data.applied,
      plan: data.plan,
      message: data.errors.length > 0 ? data.errors.join("; ").slice(0, 2000) : null,
    });
    if (runErr) return { ok: false, error: `pacto_sync_runs: ${runErr.message}` };

    if (data.applied && data.plan.toCreate.length > 0) {
      try {
        await notificarChegadaEmLote(admin, data.school_id, data.plan.toCreate.length);
      } catch (e) {
        console.error("[pacto-carga-inicial] notificação:", e);
      }
    }

    return { ok: true };
  });
