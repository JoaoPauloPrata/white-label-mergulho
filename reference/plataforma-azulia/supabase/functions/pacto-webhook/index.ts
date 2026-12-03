// Webhook da Pacto (cena 05 do relatório) — presença automática pela catraca.
//
// Deno / Supabase Edge Function. Recebe os eventos que a academia configurou na
// URL genérica do painel da Pacto e faz uma coisa:
//
//   • `operacao: "ACESSO"` — a passagem na catraca vira presença na aula que o
//     aluno tem naquele horário, se a academia ligou a presença automática.
//
// É a única coisa que ele faz. Todo o resto (CADASTRO, CONTRATO, CANCELAMENTO,
// VENDA_AVULSA, PAGAMENTO, BOLETIM_VISITA) é registrado e ignorado.
//
// **O webhook não cria aluno — em nenhuma hipótese.** Decidido em 2026-09-30,
// depois de descobrir que ele havia criado 451 alunos nesta escola: 401 vieram de
// `ACESSO` (cada passagem na catraca de quem a Azulia não conhecia, 15 a
// 25/09/2026, antes de existir o roteamento por `operacao`), 10 de
// `BOLETIM_VISITA` e 9 de `CADASTRO` — e os 9 `CADASTRO` eram todos visitante
// (`cliente.situacao: "VI"`, `dataMatricula` vazia), porque a Pacto dispara
// cadastro quando a pessoa entra na ficha dela, não quando ela vira aluno.
//
// Quem cria aluno é a **rotina diária** (`pacto-reconciliacao`, cron
// `pacto-reconciliacao-diaria` às 03:20), que identifica quem já é aluno da
// natação, escreve `pacto_student_map` e notifica a fila de alocação. Passagem
// na catraca e aviso de cadastro não são prova de que alguém é aluno da escola.
//
// ────────────────────────────────────────────────────────────────────────────
// O formato do corpo é conhecido desde 2026-09-27
//
// Até então a função tinha sido escrita para uma "fase de escuta": a
// documentação da Pacto confirmava que existe webhook de saída por unidade
// (`POST /integracoes/notificacao-webhook`) mas não dizia quais eventos ele
// dispara nem qual era o corpo. A especificação "Payloads Webhook" resolveu
// isso, e três palpites daquela fase estavam **errados**:
//
//   • o código da unidade vem em `empresa.codigo`, não em `empresaId` — a
//     defesa contra vazamento entre academias procurava um campo que o corpo
//     real não tem, e portanto nunca disparava;
//   • as datas vêm em `dd/MM/yyyy` — `new Date("10/05/1990")` lê isso como 5 de
//     outubro, formato americano, e gravava nascimento trocado;
//   • a catraca manda `situacao: "Acesso autorizado"`, não `"Liberado"` — ver
//     `SITUACOES_LIBERADAS`. Era o que impedia qualquer presença de entrar.
//
// Os três estão corrigidos abaixo. O que continua valendo da fase de escuta:
// todo evento recebido é gravado inteiro em `pacto_webhook_event_payloads`,
// inclusive os que a função não entende, e um corpo irreconhecível vira
// `ignored` com o motivo — nunca um 4xx, que faria a Pacto reenviar em laço.
// ────────────────────────────────────────────────────────────────────────────
//
// Segurança:
//   • O token na URL identifica a academia. **Nenhum outro dado do corpo do
//     evento é usado para decidir de quem é o aluno** — é essa a defesa contra
//     vazamento entre academias.
//   • Guardamos só `sha256(token)`; a comparação é feita sobre o hash.
//   • `empresa.codigo` divergente da credencial da academia não escreve nada:
//     registra e ignora (a linha amarela da cena 05).
//   • A função responde 200 mesmo quando ignora. Um 4xx faria a Pacto reenviar
//     em laço um evento que nunca vai ser aceito.

import { createClient } from "https://esm.sh/@supabase/supabase-js@2.45.4";

const SUPABASE_URL = Deno.env.get("SUPABASE_URL")!;
const SERVICE_ROLE_KEY = Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!;

type Json = Record<string, unknown>;

function admin() {
  return createClient(SUPABASE_URL, SERVICE_ROLE_KEY, {
    auth: { persistSession: false, autoRefreshToken: false },
  });
}

async function sha256Hex(texto: string): Promise<string> {
  const bytes = new TextEncoder().encode(texto);
  const hash = await crypto.subtle.digest("SHA-256", bytes);
  return Array.from(new Uint8Array(hash))
    .map((b) => b.toString(16).padStart(2, "0"))
    .join("");
}

/** Primeiro valor não vazio entre vários caminhos possíveis do payload. */
function primeiro(obj: Json, caminhos: string[]): unknown {
  for (const caminho of caminhos) {
    let atual: unknown = obj;
    for (const parte of caminho.split(".")) {
      if (atual == null || typeof atual !== "object") {
        atual = undefined;
        break;
      }
      atual = (atual as Json)[parte];
    }
    if (atual !== undefined && atual !== null && atual !== "") return atual;
  }
  return undefined;
}

/**
 * Data/hora da Pacto → `{ data: "YYYY-MM-DD", hora: "HH:MM:SS" }`.
 *
 * O formato documentado é `dd/MM/yyyy` (nascimento, cadastro) ou
 * `dd/MM/yyyy HH:mm:ss` (entrada na catraca, pagamento). **Não dá para jogar
 * isso em `new Date()`**: o motor lê `10/05/1990` como 5 de outubro, porque é o
 * formato americano. Daí o parse na mão.
 *
 * A hora é hora de parede da academia, sem fuso — e é assim que ela viaja daqui
 * até `class_schedules.start_time`, que também é hora de parede. Nenhuma
 * conversão para UTC neste caminho: ela deslocaria a aula em 3 horas.
 *
 * O ramo ISO/epoch no fim é resto da fase de escuta — alguns endpoints REST da
 * Pacto respondem assim. Não é o que a catraca manda.
 */
function parsePactoDateTime(bruto: unknown): { data: string; hora: string } | null {
  if (bruto == null) return null;
  const texto = String(bruto).trim();
  if (!texto) return null;

  const m = texto.match(/^(\d{2})\/(\d{2})\/(\d{4})(?:[ T](\d{2}):(\d{2})(?::(\d{2}))?)?$/);
  if (m) {
    const [, dd, mm, yyyy, hh, mi, ss] = m;
    return { data: `${yyyy}-${mm}-${dd}`, hora: `${hh ?? "00"}:${mi ?? "00"}:${ss ?? "00"}` };
  }

  const n = Number(texto);
  const d = Number.isFinite(n) && texto.length >= 10 ? new Date(n) : new Date(texto);
  if (Number.isNaN(d.getTime())) return null;
  return { data: d.toISOString().slice(0, 10), hora: d.toISOString().slice(11, 19) };
}

/**
 * Código da unidade na Pacto. É a defesa contra vazamento entre academias: se
 * não bater com a credencial do token, o evento não escreve nada.
 *
 * `empresa.codigo` é o caminho do corpo real; os outros são os palpites da fase
 * de escuta, mantidos porque não custam nada e cobrem endpoints mais antigos.
 */
function empresaDoEvento(payload: Json): number | null {
  const cliente = (payload.cliente ?? payload.data ?? payload.aluno ?? payload) as Json;
  const bruto =
    primeiro(payload, ["empresa.codigo", "empresaId", "empresaCodigo", "codigoEmpresa"]) ??
    primeiro(cliente, ["empresaId", "empresaCodigo", "codigoEmpresa"]);
  const n = Number(bruto);
  return Number.isFinite(n) ? n : null;
}

type AlunoDoEvento = {
  matricula: string | null;
  nome: string | null;
  nascimento: string | null;
  email: string | null;
  telefone: string | null;
  sexo: string | null;
};

/**
 * Nome e matrícula do cliente, **só para o log de eventos** — é o que o suporte
 * lê quando a academia pergunta por que fulano não ganhou presença. Nada daqui
 * escreve em `students`: o webhook não cria aluno.
 *
 * No corpo real o aluno vem em `payload.cliente`. Os outros caminhos e nomes de
 * campo são da fase de escuta (vinham do `AlunoResponseTO` documentado) e ficam
 * como rede: não custam nada e cobrem endpoints REST mais antigos.
 *
 * `emails` e `telefones` são arrays de objetos no corpo real
 * (`[{ "seq": 1, "email": "…" }]`), então os caminhos indexados vêm primeiro.
 */
function extrairAluno(payload: Json): AlunoDoEvento {
  const raiz = (payload.cliente ?? payload.data ?? payload.aluno ?? payload) as Json;

  const matriculaBruta = primeiro(raiz, [
    "matricula",
    "matriculaZW",
    "matriculaZw",
    "codigoMatricula",
    "codigo",
  ]);
  const nascimentoBruto = primeiro(raiz, ["dataNascimento", "nascimento", "birthDate"]);
  const emailBruto = primeiro(raiz, ["emails.0.email", "emails.0", "email", "emailPrincipal"]);
  const foneBruto = primeiro(raiz, [
    "telefones.0.numero",
    "fones.0.numero",
    "telefone",
    "celular",
    "fone",
  ]);

  return {
    matricula: matriculaBruta != null ? String(matriculaBruta).trim() : null,
    nome:
      (primeiro(raiz, ["nome", "nomeCliente", "fullName"]) as string | undefined)?.trim() ?? null,
    nascimento: parsePactoDateTime(nascimentoBruto)?.data ?? null,
    email: emailBruto != null ? String(emailBruto).trim() : null,
    telefone: foneBruto != null ? String(foneBruto).trim() : null,
    sexo: (primeiro(raiz, ["sexo", "genero"]) as string | undefined)?.trim().toUpperCase() ?? null,
  };
}

// ────────────────────────────────────────────────────────────────────────────
// ACESSO — passagem na catraca
// ────────────────────────────────────────────────────────────────────────────

/**
 * Situações em que a catraca deixou passar. A spec "Payloads Webhook" dizia
 * `"Liberado"`; o corpo real manda **`"Acesso autorizado"`** — 695 das 734
 * passagens recebidas entre 28 e 30/09/2026. Com a comparação antiga
 * (`!== "liberado"`) toda passagem autorizada virava `acesso nao liberado`: o
 * filtro não separava liberado de bloqueado, recusava tudo. É o terceiro palpite
 * da fase de escuta desmentido pelo corpo real, junto de `empresa.codigo` e do
 * `dd/MM/yyyy`.
 *
 * `"liberado"` fica na lista por compatibilidade com unidade que ainda responda
 * assim. É allowlist de propósito: situação nova não vira presença em silêncio —
 * aparece no log com o texto recebido. As recusas já vistas são "Aluno não
 * possui autorização de acesso.", "O plano do aluno não permite acesso a essa
 * unidade." e "Por favor, compareça à Recepção".
 */
const SITUACOES_LIBERADAS = new Set(["acesso autorizado", "liberado"]);

type AcessoDoEvento = {
  codigoCliente: string | null;
  matricula: string | null;
  nome: string | null;
  /** "E" de entrada. A catraca também dispara na saída. */
  sentido: string | null;
  /** "Liberado" quando a catraca deixou passar. */
  situacao: string | null;
  /** Hora de parede da academia, sem fuso. */
  data: string | null;
  hora: string | null;
  coletor: string | null;
  meio: string | null;
};

function extrairAcesso(payload: Json): AcessoDoEvento {
  const cliente = (payload.cliente ?? {}) as Json;
  const acesso = (payload.acesso ?? {}) as Json;

  const texto = (v: unknown) => (v == null ? null : String(v).trim() || null);

  // `dataEntrada` é o que interessa; `dataRegistro` é a rede quando a catraca
  // manda só o registro.
  const quando =
    parsePactoDateTime(primeiro(acesso, ["dataEntrada"])) ??
    parsePactoDateTime(primeiro(acesso, ["dataRegistro"]));

  return {
    codigoCliente: texto(primeiro(cliente, ["codigoCliente", "codigo"])),
    matricula: texto(primeiro(cliente, ["matricula", "matriculaZW"])),
    nome: texto(primeiro(cliente, ["nome"])),
    sentido: texto(primeiro(acesso, ["sentido"]))?.toUpperCase() ?? null,
    situacao: texto(primeiro(acesso, ["situacao"])),
    data: quando?.data ?? null,
    hora: quando?.hora ?? null,
    coletor: texto(primeiro(acesso, ["coletor"])),
    meio: texto(primeiro(acesso, ["meioEntrada", "meioSaida"])),
  };
}

type Casamento =
  | { achado: true; id: string; nome: string }
  | { achado: false; motivo: string };

/**
 * Qual aluno da Azulia é este cliente da Pacto.
 *
 * A ordem não é arbitrária (ver a migration `..._pacto_codigo_cliente_dedup`):
 *
 *   1. `pacto_codigo_cliente` — identidade da PESSOA na Pacto, confirmada
 *      constante entre turmas e horários. É a chave certa.
 *   2. `pacto_matricula_zw` — matrícula/contrato, amarrada a um período; pode
 *      não sobreviver a uma renovação. Serve de segunda tentativa.
 *   3. `students.external_id` — os ~690 alunos que entraram pelo importador de
 *      planilha nunca ganharam linha em `pacto_student_map`. Sem este passo, a
 *      catraca não reconheceria nenhum deles.
 *
 * A matrícula chega com zeros à esquerda ("000452") enquanto
 * `pacto_matricula_zw` é inteiro (452) e `external_id` é texto de origem
 * incerta — por isso as duas grafias são tentadas no passo 3.
 */
async function acharAluno(
  sb: ReturnType<typeof admin>,
  schoolId: string,
  codigoCliente: string | null,
  matricula: string | null,
): Promise<Casamento> {
  let studentId: string | null = null;

  if (codigoCliente) {
    const { data } = await sb
      .from("pacto_student_map")
      .select("azulia_student_id")
      .eq("school_id", schoolId)
      .eq("pacto_codigo_cliente", codigoCliente)
      .maybeSingle();
    studentId = (data?.azulia_student_id as string | undefined) ?? null;
  }

  if (!studentId && matricula) {
    const n = Number(matricula);
    if (Number.isInteger(n)) {
      const { data } = await sb
        .from("pacto_student_map")
        .select("azulia_student_id")
        .eq("school_id", schoolId)
        .eq("pacto_matricula_zw", n)
        .maybeSingle();
      studentId = (data?.azulia_student_id as string | undefined) ?? null;
    }
  }

  if (!studentId && matricula) {
    const grafias = [matricula];
    const semZeros = String(Number(matricula));
    if (Number.isInteger(Number(matricula)) && semZeros !== matricula) grafias.push(semZeros);

    // `students` não tem índice único em (school_id, external_id), então dois
    // alunos podem carregar a mesma matrícula. Nesse caso não dá para escolher:
    // marcar o aluno errado é pior que não marcar ninguém.
    const { data } = await sb
      .from("students")
      .select("id")
      .eq("school_id", schoolId)
      .in("external_id", grafias)
      .limit(2);
    const achados = (data ?? []) as Array<{ id: string }>;
    if (achados.length > 1) {
      return { achado: false, motivo: `matrícula ${matricula} aponta para mais de um aluno` };
    }
    studentId = achados[0]?.id ?? null;
  }

  if (!studentId) {
    return {
      achado: false,
      motivo: `aluno não encontrado na Azulia (codigoCliente ${codigoCliente ?? "—"}, matrícula ${matricula ?? "—"})`,
    };
  }

  const { data: aluno } = await sb
    .from("students")
    .select("id, full_name, is_active")
    .eq("id", studentId)
    .eq("school_id", schoolId)
    .maybeSingle();

  if (!aluno) return { achado: false, motivo: "aluno mapeado não pertence a esta academia" };
  if (!aluno.is_active) {
    return { achado: false, motivo: `${aluno.full_name} está inativo na Azulia` };
  }
  return { achado: true, id: aluno.id as string, nome: aluno.full_name as string };
}

/** Motivo de recusa da RPC → frase que o suporte lê no log de eventos. */
const MOTIVO_RECUSA: Record<string, string> = {
  sem_turma: "aluno não está em turma nenhuma — segue na fila de alocação",
  turma_sem_aula: "a turma do aluno não tem aula neste dia da semana",
  fora_da_janela: "passagem fora da janela de qualquer aula do aluno",
};

type Registrar = (
  status: "processed" | "duplicate" | "ignored" | "error",
  campos: {
    external_id?: string | null;
    student_name?: string | null;
    student_id?: string | null;
    detail?: string | null;
    event_type?: string;
  },
) => Promise<void>;

/**
 * A passagem na catraca vira presença.
 *
 * O caminho tem muito mais recusa que aceite, e é de propósito: cada `ignored`
 * carrega um motivo específico, porque é o log de eventos que o suporte lê
 * quando a academia pergunta "por que fulano não ganhou presença?". Hoje 812
 * das 834 matrículas estão em turma de espera e só 6 turmas têm horário
 * cadastrado — então `sem_turma` e `turma_sem_aula` vão ser a maioria das
 * linhas até as turmas serem montadas.
 *
 * O que decide de verdade quem é o aluno continua sendo o token da URL: a
 * consulta de casagem é sempre escopada por `school_id`.
 */
async function processarAcesso(
  sb: ReturnType<typeof admin>,
  schoolId: string,
  payload: Json,
  presencaAutomaticaAtiva: boolean,
  registrar: Registrar,
  ok: (situacao: string) => Response,
): Promise<Response> {
  const acesso = extrairAcesso(payload);
  const comum = { event_type: "ACESSO", external_id: acesso.matricula, student_name: acesso.nome };

  if (!presencaAutomaticaAtiva) {
    await registrar("ignored", { ...comum, detail: "presença automática desligada nesta academia" });
    return ok("presenca automatica desligada");
  }

  // A catraca dispara na entrada e na saída. Só a entrada é chegada à aula —
  // contar a saída marcaria presença de quem está indo embora.
  if (acesso.sentido && acesso.sentido !== "E") {
    await registrar("ignored", { ...comum, detail: `sentido "${acesso.sentido}" não é entrada` });
    return ok("nao e entrada");
  }

  // Catraca bloqueada (inadimplência, contrato vencido) não é presença.
  if (acesso.situacao && !SITUACOES_LIBERADAS.has(acesso.situacao.toLowerCase())) {
    await registrar("ignored", { ...comum, detail: `acesso "${acesso.situacao}", não liberado` });
    return ok("acesso nao liberado");
  }

  if (!acesso.data || !acesso.hora) {
    await registrar("error", { ...comum, detail: "evento de acesso sem data de entrada legível" });
    return ok("sem data");
  }

  const casamento = await acharAluno(sb, schoolId, acesso.codigoCliente, acesso.matricula);
  if (!casamento.achado) {
    await registrar("ignored", { ...comum, detail: casamento.motivo });
    return ok("aluno nao casado");
  }

  const { data: resultado, error: rpcErr } = await sb.rpc("register_turnstile_attendance", {
    p_school_id: schoolId,
    p_student_id: casamento.id,
    p_entrada_date: acesso.data,
    p_entrada_time: acesso.hora,
    p_detail: {
      hora: acesso.hora.slice(0, 5),
      coletor: acesso.coletor,
      meio: acesso.meio,
      codigo_cliente: acesso.codigoCliente,
    },
  });

  if (rpcErr) {
    console.error("[pacto-webhook] register_turnstile_attendance:", rpcErr.message);
    await registrar("error", {
      ...comum,
      student_id: casamento.id,
      detail: rpcErr.message.slice(0, 300),
    });
    return ok("erro ao registrar presenca");
  }

  const r = (resultado ?? {}) as Json;
  const situacao = String(r.situacao ?? "");
  const hora = acesso.hora.slice(0, 5);

  if (situacao === "registrada") {
    await registrar("processed", {
      ...comum,
      student_id: casamento.id,
      detail: `presença em ${r.turma} (${r.inicio}) — passou às ${hora}`,
    });
    return ok("presenca registrada");
  }

  // Segunda passagem do mesmo aluno na mesma aula, ou linha que um professor
  // já tinha gravado. A decisão de quem estava na tela prevalece.
  if (situacao === "ja_marcado") {
    await registrar("duplicate", {
      ...comum,
      student_id: casamento.id,
      detail: `já havia marcação em ${r.turma} (${r.inicio}) — nada reescrito`,
    });
    return ok("ja marcado");
  }

  await registrar("ignored", {
    ...comum,
    student_id: casamento.id,
    detail: `${MOTIVO_RECUSA[situacao] ?? `recusa desconhecida: ${situacao}`} (passou às ${hora})`,
  });
  return ok(situacao || "sem aula");
}

Deno.serve(async (req: Request) => {
  if (req.method !== "POST") {
    return new Response("método não suportado", { status: 405 });
  }

  const sb = admin();

  // 1) O token vem no último segmento da URL. É ele — e só ele — que diz de
  //    qual academia é este evento.
  const url = new URL(req.url);
  const token = url.pathname.split("/").filter(Boolean).pop() ?? "";
  if (!token.startsWith("azw_")) {
    return new Response(JSON.stringify({ ok: false }), {
      status: 404,
      headers: { "content-type": "application/json" },
    });
  }

  const hash = await sha256Hex(token);

  const { data: tokenRow, error: tokenErr } = await sb
    .from("pacto_webhook_tokens")
    .select("id, school_id, revoked_at, grace_until")
    .eq("token_sha256", hash)
    .is("revoked_at", null)
    .maybeSingle();

  if (tokenErr) {
    console.error("[pacto-webhook] tokens:", tokenErr.message);
    return new Response(JSON.stringify({ ok: false }), { status: 500 });
  }
  // Token desconhecido, revogado, ou com a janela de graça já vencida: 404 seco.
  // Nada é gravado — não temos academia a quem atribuir o evento.
  if (!tokenRow || (tokenRow.grace_until && new Date(tokenRow.grace_until) < new Date())) {
    return new Response(JSON.stringify({ ok: false }), {
      status: 404,
      headers: { "content-type": "application/json" },
    });
  }

  const schoolId = tokenRow.school_id as string;

  // 2) Corpo. Um corpo ilegível ainda vira registro: é evidência da fase de escuta.
  let payload: Json = {};
  let corpoLegivel = true;
  try {
    payload = (await req.json()) as Json;
  } catch {
    corpoLegivel = false;
  }

  const registrar = async (
    status: "processed" | "duplicate" | "ignored" | "error",
    campos: {
      external_id?: string | null;
      student_name?: string | null;
      student_id?: string | null;
      detail?: string | null;
      event_type?: string;
    },
  ) => {
    const { data: evento, error } = await sb
      .from("pacto_webhook_events")
      .insert({
        school_id: schoolId,
        token_id: tokenRow.id,
        event_type:
          campos.event_type ??
          String(payload.operacao ?? payload.evento ?? payload.event ?? "aluno.criado"),
        external_id: campos.external_id ?? null,
        student_name: campos.student_name ?? null,
        student_id: campos.student_id ?? null,
        status,
        detail: campos.detail ?? null,
      })
      .select("id")
      .single();
    if (error) {
      console.error("[pacto-webhook] evento:", error.message);
      return;
    }
    // O corpo bruto vai para a tabela fechada, que nenhum navegador alcança.
    await sb.from("pacto_webhook_event_payloads").insert({
      event_id: evento.id,
      payload: corpoLegivel ? payload : { _corpo_ilegivel: true },
      headers: Object.fromEntries(
        [...req.headers.entries()].filter(([k]) => !/authorization|cookie|api-?key/i.test(k)),
      ),
    });
  };

  // Responder 200 sempre que o evento foi registrado: a Pacto não deve reenviar
  // em laço algo que já está guardado e que nunca vai ser aceito como está.
  const ok = (situacao: string) =>
    new Response(JSON.stringify({ ok: true, situacao }), {
      status: 200,
      headers: { "content-type": "application/json" },
    });

  if (!corpoLegivel) {
    await registrar("error", { detail: "corpo do evento não é JSON" });
    return ok("corpo ilegivel");
  }

  // 3) A academia precisa estar com a Pacto escolhida e o webhook ligado.
  const [{ data: escola }, { data: cfg }] = await Promise.all([
    sb.from("schools").select("integration_vendor, is_active").eq("id", schoolId).maybeSingle(),
    sb
      .from("school_pacto_sync")
      .select("empresa_id, webhook_active, paused_at, auto_attendance_active")
      .eq("school_id", schoolId)
      .maybeSingle(),
  ]);

  if (escola?.integration_vendor !== "pacto" || !cfg?.webhook_active) {
    await registrar("ignored", { detail: "webhook desligado para esta academia" });
    return ok("webhook desligado");
  }

  const dados = extrairAluno(payload);
  const operacao = String(payload.operacao ?? payload.evento ?? payload.event ?? "")
    .trim()
    .toUpperCase();

  // 4) Integração pausada pela trava B: o evento continua sendo gravado e entra
  //    quando a integração for retomada. Nem presença é marcada no meio da pausa
  //    — ela vale para a integração inteira.
  if (cfg.paused_at) {
    await registrar("ignored", {
      external_id: dados.matricula,
      student_name: dados.nome,
      detail: "integração pausada — o evento entra quando ela for retomada",
    });
    return ok("integracao pausada");
  }

  // 5) A defesa contra vazamento entre academias: o código da unidade no corpo
  //    tem de bater com o da credencial do token. Se não bater, registra e
  //    ignora. Vale para qualquer operação, não só cadastro.
  const empresaEvento = empresaDoEvento(payload);
  if (empresaEvento != null && cfg.empresa_id != null && empresaEvento !== cfg.empresa_id) {
    await registrar("ignored", {
      external_id: dados.matricula,
      detail: `empresa.codigo ${empresaEvento} ≠ credencial ${cfg.empresa_id}`,
    });
    return ok("empresa divergente");
  }

  // 6) Qual evento é este. A URL genérica da Pacto entrega sete operações no
  //    mesmo endereço (CADASTRO, CONTRATO, CANCELAMENTO, VENDA_AVULSA, PAGAMENTO,
  //    BOLETIM_VISITA, ACESSO); a Azulia consome **uma**.
  if (operacao === "ACESSO") {
    return await processarAcesso(sb, schoolId, payload, Boolean(cfg.auto_attendance_active), registrar, ok);
  }

  // Todo o resto é registrado e ignorado — inclusive `CADASTRO`. Aqui existia o
  // fluxo que criava aluno na turma de espera, e ele era alcançado por qualquer
  // operação fora de uma lista de ignorados: foi assim que `BOLETIM_VISITA` e a
  // própria passagem na catraca criaram gente que não é aluno da escola. Não é
  // uma allowlist mais apertada que resolve — é não ter o caminho. Quem decide
  // que alguém é aluno da natação é a rotina diária, com a Pacto inteira na mão,
  // não um evento solto que diz que uma ficha foi tocada.
  await registrar("ignored", {
    external_id: dados.matricula,
    student_name: dados.nome,
    detail: operacao
      ? `evento ${operacao} não é consumido pela Azulia — nenhum aluno é criado pelo webhook`
      : "corpo sem `operacao` — nenhum aluno é criado pelo webhook",
  });
  return ok("evento nao usado");
});
