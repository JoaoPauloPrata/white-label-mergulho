import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import {
  KeyRound,
  Gauge,
  Waves,
  Download,
  Ticket,
  RefreshCw,
  ScrollText,
  PauseCircle,
  Copy,
  ArrowLeft,
  Check,
  AlertTriangle,
} from "lucide-react";
import { toast } from "sonner";
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
  DialogFooter,
} from "@/components/ui/dialog";
import { AppShell } from "@/components/reino/AppShell";
import { PageHeaderBanner } from "@/components/reino/PageHeaderBanner";
import {
  PactoReconcilePreview,
  type PactoPreviewBucket,
} from "@/components/reino/PactoReconcilePreview";
import { AZ } from "@/lib/design-tokens";
import { useRole, isAzuliaAdmin } from "@/lib/role-context";
import { CARD_PAD, autoGrid } from "@/lib/responsive";
import {
  evoApi,
  ErroEvoApi,
  EVO_API_URL,
  type ConfigEvo,
  type GrupoAtividadeEvo,
  type ModoCatraca,
  type PlanoApiEvo,
  type ResultadoSincronizacao,
  type UnidadeEvo,
} from "@/lib/evo-api";

export const Route = createFileRoute("/_app/integracao-evo")({
  head: () => ({ meta: [{ title: "Integração EVO — Azulia OS" }] }),
  component: IntegracaoEvoPage,
});

// -----------------------------------------------------------------------------
// Integração EVO (W12) — o análogo de /integracao-pacto, desenhado para o que a
// EVO tem de diferente:
//
//   • Credencial é DNS da academia + secret key (Basic), e a unidade é escolhida
//     numa lista trazida da própria EVO.
//   • O PLANO DA API manda no resto. Plus = 1.000 requisições/mês e 100/dia, sem
//     webhook: a catraca é lida por polling e cada leitura gasta cota. Pro =
//     cobrado por requisição, com webhook. Por isso existe um cartão de plano e
//     consumo, que a Pacto não tem.
//   • "O que é natação" é por grupo de atividade da EVO, não por modalidade.
//   • A catraca começa em FASE DE ESCUTA: lida e gravada no log, sem marcar
//     presença, até o vocabulário real da EVO ser conferido.
//
// A tela fala com a API .NET (`src/lib/evo-api.ts`), não com server function.
// Sem item na barra lateral, como /integracao-pacto: o acesso é por /integracoes.
// -----------------------------------------------------------------------------

const cardStyle: React.CSSProperties = {
  background: AZ.card,
  borderRadius: 12,
  padding: CARD_PAD,
  boxShadow: "0 2px 12px rgba(27,114,232,0.06)",
  border: `0.5px solid ${AZ.border}`,
  marginBottom: 16,
  minWidth: 0,
};

const inputStyle: React.CSSProperties = {
  width: "100%",
  background: AZ.card,
  border: `1px solid ${AZ.border}`,
  borderRadius: 8,
  padding: "10px 12px",
  fontSize: 13,
  color: AZ.ink,
  fontFamily: AZ.FONT_UI,
  outline: "none",
  minHeight: 44,
};

const btnPrimario: React.CSSProperties = {
  background: AZ.blue,
  color: "#FFFFFF",
  border: "none",
  borderRadius: 8,
  padding: "10px 16px",
  minHeight: 44,
  fontSize: 13,
  fontWeight: 600,
  fontFamily: AZ.FONT_UI,
  cursor: "pointer",
};
const btnFantasma: React.CSSProperties = {
  background: "#FFFFFF",
  color: AZ.navy,
  border: `0.5px solid ${AZ.border}`,
  borderRadius: 8,
  padding: "10px 16px",
  minHeight: 44,
  fontSize: 13,
  fontWeight: 600,
  fontFamily: AZ.FONT_UI,
  cursor: "pointer",
};
const btnPerigo: React.CSSProperties = {
  ...btnFantasma,
  color: "#B91C1C",
  border: "0.5px solid #FECACA",
};

const desabilitado = (base: React.CSSProperties, off: boolean): React.CSSProperties =>
  off ? { ...base, opacity: 0.55, cursor: "not-allowed" } : base;

const textoAjuda: React.CSSProperties = {
  fontSize: 12,
  color: AZ.muted,
  fontFamily: AZ.FONT_UI,
  lineHeight: 1.55,
};

type Tom = "ok" | "neutro" | "aviso" | "erro";

function Selo({ tom, children }: { tom: Tom; children: React.ReactNode }) {
  const cor = {
    ok: { bg: "#EAF3DE", fg: "#166534" },
    neutro: { bg: "#F1F5F9", fg: "#475569" },
    aviso: { bg: "#FEF3C7", fg: "#92400E" },
    erro: { bg: "#FEE2E2", fg: "#991B1B" },
  }[tom];
  return (
    <span
      style={{
        display: "inline-block",
        background: cor.bg,
        color: cor.fg,
        fontFamily: AZ.FONT_UI,
        fontSize: 12,
        fontWeight: 700,
        padding: "4px 12px",
        borderRadius: 20,
        whiteSpace: "nowrap",
      }}
    >
      {children}
    </span>
  );
}

function Cartao({
  id,
  passo,
  titulo,
  icone,
  selo,
  children,
}: {
  id?: string;
  passo?: number;
  titulo: string;
  icone: React.ReactNode;
  selo?: React.ReactNode;
  children: React.ReactNode;
}) {
  return (
    <section id={id} style={cardStyle}>
      <div
        style={{
          display: "flex",
          alignItems: "center",
          gap: 9,
          marginBottom: 13,
          flexWrap: "wrap",
        }}
      >
        <span style={{ color: AZ.blue, display: "inline-flex" }}>{icone}</span>
        <h2
          style={{
            margin: 0,
            fontFamily: AZ.FONT_UI,
            fontSize: 15,
            fontWeight: 600,
            color: AZ.navy,
          }}
        >
          {passo != null && <span style={{ color: AZ.muted, fontWeight: 500 }}>{passo}. </span>}
          {titulo}
        </h2>
        {selo && <span style={{ marginLeft: "auto" }}>{selo}</span>}
      </div>
      {children}
    </section>
  );
}

function Campo({
  rotulo,
  ajuda,
  children,
}: {
  rotulo: string;
  ajuda?: React.ReactNode;
  children: React.ReactNode;
}) {
  return (
    <label style={{ display: "block", marginBottom: 12, minWidth: 0 }}>
      <span
        style={{
          display: "block",
          fontSize: 12.5,
          fontWeight: 600,
          color: AZ.navy,
          marginBottom: 5,
          fontFamily: AZ.FONT_UI,
        }}
      >
        {rotulo}
      </span>
      {children}
      {ajuda && (
        <span style={{ ...textoAjuda, display: "block", marginTop: 4, fontSize: 11.5 }}>
          {ajuda}
        </span>
      )}
    </label>
  );
}

/** Liga/desliga com rótulo e explicação — cada um é uma decisão da academia. */
function Interruptor({
  ligado,
  rotulo,
  explicacao,
  onChange,
  bloqueado,
  motivoBloqueio,
}: {
  ligado: boolean;
  rotulo: string;
  explicacao: React.ReactNode;
  onChange: (v: boolean) => void;
  bloqueado?: boolean;
  motivoBloqueio?: string;
}) {
  return (
    <div
      style={{
        display: "flex",
        gap: 12,
        alignItems: "flex-start",
        padding: "12px 0",
        borderTop: `0.5px solid ${AZ.border}`,
        flexWrap: "wrap",
      }}
    >
      <button
        role="switch"
        aria-checked={ligado}
        aria-label={rotulo}
        disabled={bloqueado}
        onClick={() => onChange(!ligado)}
        style={{
          flex: "0 0 auto",
          width: 46,
          height: 26,
          borderRadius: 13,
          border: "none",
          background: ligado ? AZ.blue : "#CBD5E1",
          position: "relative",
          cursor: bloqueado ? "not-allowed" : "pointer",
          opacity: bloqueado ? 0.55 : 1,
          marginTop: 2,
        }}
      >
        <span
          style={{
            position: "absolute",
            top: 3,
            left: ligado ? 23 : 3,
            width: 20,
            height: 20,
            borderRadius: "50%",
            background: "#FFFFFF",
            transition: "left 120ms",
          }}
        />
      </button>
      <div style={{ flex: "1 1 240px", minWidth: 0 }}>
        <div style={{ fontFamily: AZ.FONT_UI, fontSize: 13.5, fontWeight: 600, color: AZ.navy }}>
          {rotulo}
        </div>
        <div style={{ ...textoAjuda, marginTop: 2 }}>{explicacao}</div>
        {bloqueado && motivoBloqueio && (
          <div style={{ ...textoAjuda, color: "#92400E", marginTop: 4 }}>{motivoBloqueio}</div>
        )}
      </div>
    </div>
  );
}

/** Barra de consumo da cota. */
function Medidor({
  rotulo,
  usado,
  limite,
}: {
  rotulo: string;
  usado: number;
  limite: number | null;
}) {
  const pct = limite ? Math.min(100, Math.round((usado / limite) * 100)) : 0;
  const cor = !limite ? AZ.blue : pct >= 90 ? "#DC2626" : pct >= 70 ? "#D97706" : "#16A34A";
  return (
    <div style={{ minWidth: 0 }}>
      <div
        style={{
          display: "flex",
          justifyContent: "space-between",
          gap: 8,
          flexWrap: "wrap",
          fontFamily: AZ.FONT_UI,
          fontSize: 12.5,
          color: AZ.navy,
          fontWeight: 600,
          marginBottom: 6,
        }}
      >
        <span>{rotulo}</span>
        <span style={{ color: AZ.muted, fontWeight: 500 }}>
          {usado.toLocaleString("pt-BR")}
          {limite ? ` de ${limite.toLocaleString("pt-BR")}` : " requisições"}
        </span>
      </div>
      <div style={{ height: 8, borderRadius: 4, background: "#EEF2F9", overflow: "hidden" }}>
        <div
          style={{
            width: limite ? `${pct}%` : "100%",
            height: "100%",
            background: cor,
            opacity: limite ? 1 : 0.25,
          }}
        />
      </div>
    </div>
  );
}

const dataHora = (iso: string | null | undefined) =>
  iso ? new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" }) : "—";

/** `lidoAte` é hora de PAREDE da academia, sem fuso — não passar por `new Date`. */
const horaDeParede = (s: string | null) =>
  s ? `${s.slice(8, 10)}/${s.slice(5, 7)} ${s.slice(11, 16)}` : "—";

const ROTULO_STATUS_EVENTO: Record<string, { texto: string; tom: Tom }> = {
  processed: { texto: "processado", tom: "ok" },
  duplicate: { texto: "duplicado", tom: "neutro" },
  ignored: { texto: "ignorado", tom: "aviso" },
  error: { texto: "erro", tom: "erro" },
};

const ROTULO_RODADA: Record<string, string> = {
  preview: "prévia",
  initial_load: "carga inicial",
  reconciliation: "diária (incremental)",
  full_sweep: "semanal (completa)",
  manual: "manual",
};

const TOM_RODADA: Record<string, Tom> = {
  ok: "ok",
  partial: "aviso",
  paused: "aviso",
  error: "erro",
  running: "neutro",
};

const INTERVALOS = [30, 45, 60, 90, 120, 180];

function IntegracaoEvoPage() {
  const navigate = useNavigate();
  const { role, schoolId, loading } = useRole();
  const podeVer = isAzuliaAdmin(role);

  const [config, setConfig] = useState<ConfigEvo | null>(null);
  const [carregando, setCarregando] = useState(true);
  const [erroCarga, setErroCarga] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState<string | null>(null);

  // Credencial
  const [dns, setDns] = useState("");
  const [secret, setSecret] = useState("");
  const [trocandoChave, setTrocandoChave] = useState(false);
  const [unidades, setUnidades] = useState<UnidadeEvo[] | null>(null);
  const [unidadeId, setUnidadeId] = useState<string>("");

  // Escopo
  const [catalogo, setCatalogo] = useState<GrupoAtividadeEvo[] | null>(null);
  const [selecao, setSelecao] = useState<Map<number, string>>(new Map());
  const [filtroIdadeAtivo, setFiltroIdadeAtivo] = useState(false);
  const [idadeMaxima, setIdadeMaxima] = useState("");

  // Catraca
  const [intervalo, setIntervalo] = useState(60);
  const [janelaInicio, setJanelaInicio] = useState("06:00");
  const [janelaFim, setJanelaFim] = useState("22:00");
  const [urlRecemGerada, setUrlRecemGerada] = useState<string | null>(null);
  const [registrarNaEvo, setRegistrarNaEvo] = useState(false);
  const [tipoEvento, setTipoEvento] = useState("");

  // Conciliação
  const [limite, setLimite] = useState("20");

  // Carga inicial
  const [previa, setPrevia] = useState<ResultadoSincronizacao | null>(null);
  const [balde, setBalde] = useState<PactoPreviewBucket>("create");
  const [confirmarCarga, setConfirmarCarga] = useState(false);

  useEffect(() => {
    if (!loading && !podeVer) navigate({ to: "/reino-central", replace: true });
  }, [loading, podeVer, navigate]);

  const aplicar = (c: ConfigEvo) => {
    setConfig(c);
    setDns(c.dns ?? "");
    setSecret("");
    setTrocandoChave(false);
    setUnidadeId(c.unidade ? String(c.unidade.id) : "");
    setSelecao(new Map(c.grupos.map((g) => [g.id, g.nome])));
    setFiltroIdadeAtivo(c.filtroIdadeAtivo);
    setIdadeMaxima(c.filtroIdadeMaxima != null ? String(c.filtroIdadeMaxima) : "");
    setIntervalo(c.polling.intervaloMinutos);
    setJanelaInicio(c.polling.janelaInicio);
    setJanelaFim(c.polling.janelaFim);
    setLimite(String(c.limiteDesativacaoPct));
  };

  /** Erro de escola trocada some da tela; o resto vira toast. Devolve true se tratou. */
  const tratar = (e: unknown) => {
    if (e instanceof ErroEvoApi && e.vendorTrocado) {
      setConfig(null);
      navigate({ to: "/integracoes", replace: true });
      return;
    }
    toast.error(e instanceof Error ? e.message : "Falha inesperada");
  };

  const carregar = async () => {
    if (!schoolId) return;
    setCarregando(true);
    setErroCarga(null);
    try {
      aplicar((await evoApi.obter(schoolId)).config);
    } catch (e) {
      if (e instanceof ErroEvoApi && e.vendorTrocado) {
        navigate({ to: "/integracoes", replace: true });
        return;
      }
      setErroCarga(e instanceof Error ? e.message : "Falha inesperada");
    } finally {
      setCarregando(false);
    }
  };

  useEffect(() => {
    setPrevia(null);
    setCatalogo(null);
    setUnidades(null);
    setUrlRecemGerada(null);
    if (podeVer && schoolId) void carregar();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [podeVer, schoolId]);

  if (loading || !podeVer) return null;

  const executar = async (chave: string, fn: (escola: string) => Promise<void>) => {
    if (ocupado || !schoolId) return;
    setOcupado(chave);
    try {
      await fn(schoolId);
    } catch (e) {
      tratar(e);
    } finally {
      setOcupado(null);
    }
  };

  // ── ações ─────────────────────────────────────────────────────────────────

  const descobrirUnidades = () =>
    executar("unidades", async (s) => {
      const r = await evoApi.descobrirUnidades(s, {
        dns: dns.trim(),
        secretKey: secret.trim() || undefined,
      });
      setUnidades(r.unidades);
      if (r.unidades.length === 1) setUnidadeId(String(r.unidades[0].id));
      toast.success(
        r.unidades.length === 0
          ? "A EVO não listou unidades — a credencial deve ser de unidade única"
          : `${r.unidades.length} unidade(s) encontrada(s)`,
      );
    });

  const salvarCredencial = () =>
    executar("salvar", async (s) => {
      const u = unidades?.find((x) => String(x.id) === unidadeId);
      const r = await evoApi.salvarCredencial(s, {
        dns: dns.trim(),
        secretKey: secret.trim() || undefined,
        branchId: unidadeId ? Number(unidadeId) : null,
        branchName: u?.nome ?? config?.unidade?.nome ?? null,
      });
      aplicar(r.config);
      setUnidades(null);
      toast.success("Credencial salva — agora teste a conexão");
    });

  const testar = () =>
    executar("testar", async (s) => {
      const r = await evoApi.testar(s);
      aplicar(r.config);
      if (r.resultado.ok) {
        const n = r.resultado.alunosVisiveis;
        toast.success(
          `Conexão ok — ${r.resultado.noTeto ? `${n}+` : n} pessoa(s) ativa(s) visíveis`,
        );
      } else {
        toast.error(r.resultado.erro);
      }
    });

  const salvarPlano = (plano: PlanoApiEvo, modo: ModoCatraca) =>
    executar("plano", async (s) => {
      aplicar((await evoApi.salvarPlano(s, plano, modo)).config);
      toast.success("Plano salvo");
    });

  const consultarConsumo = () =>
    executar("consumo", async (s) => {
      const r = await evoApi.atualizarConsumo(s);
      aplicar(r.config);
      toast.success(
        r.resultado.requisicoes != null
          ? `A EVO informa ${r.resultado.requisicoes} requisição(ões) neste mês`
          : "A EVO não informou o consumo",
      );
    });

  const buscarGrupos = () =>
    executar("grupos", async (s) => {
      const r = await evoApi.listarGrupos(s);
      setCatalogo(r.grupos);
      if (r.grupos.length === 0) toast.error("A EVO não devolveu nenhum grupo de atividade ativo");
    });

  const salvarGrupos = () =>
    executar("salvarGrupos", async (s) => {
      const grupos = [...selecao.entries()].map(([id, nome]) => ({ id, nome }));
      aplicar((await evoApi.salvarGrupos(s, grupos)).config);
      setPrevia(null);
      toast.success("Seleção salva");
    });

  const salvarFiltroIdade = () =>
    executar("idade", async (s) => {
      const n = filtroIdadeAtivo ? Number(idadeMaxima) : null;
      if (filtroIdadeAtivo && (!Number.isInteger(n) || n! < 0 || n! > 120)) {
        toast.error("Idade máxima inválida (0 a 120)");
        return;
      }
      aplicar((await evoApi.salvarFiltroIdade(s, filtroIdadeAtivo, n)).config);
      setPrevia(null);
      toast.success("Filtro de idade salvo");
    });

  const verPrevia = () =>
    executar("previa", async (s) => {
      const r = await evoApi.sincronizar(s, false);
      aplicar(r.config);
      if (r.resultado.status !== "ok" || !r.resultado.plano) {
        toast.error(r.resultado.mensagem ?? "A prévia não pôde ser montada");
        setPrevia(null);
        return;
      }
      setPrevia(r.resultado);
      setBalde(r.resultado.plano.toCreate.length > 0 ? "create" : "nochange");
    });

  const aplicarCarga = () =>
    executar("carga", async (s) => {
      setConfirmarCarga(false);
      const r = await evoApi.sincronizar(s, true);
      aplicar(r.config);
      setPrevia(null);
      if (r.resultado.status === "ok") {
        toast.success(
          `Carga aplicada — ${r.resultado.plano?.toCreate.length ?? 0} aluno(s) na fila de alocação`,
        );
      } else {
        toast.error(r.resultado.mensagem ?? `Carga terminou com status ${r.resultado.status}`);
      }
    });

  const alternar = (qual: "catraca" | "presencaAutomatica" | "reconciliacao", ativa: boolean) =>
    executar(qual, async (s) => {
      aplicar((await evoApi[qual](s, ativa)).config);
    });

  const salvarPolling = () =>
    executar("polling", async (s) => {
      aplicar(
        (await evoApi.salvarPolling(s, { intervaloMinutos: intervalo, janelaInicio, janelaFim }))
          .config,
      );
      toast.success("Leitura da catraca salva");
    });

  const lerAgora = () =>
    executar("lerAgora", async (s) => {
      const r = await evoApi.lerCatracaAgora(s);
      aplicar(r.config);
      if (r.resultado.ok) toast.success(`${r.resultado.lidas} passagem(ns) lida(s)`);
      else toast.error(r.resultado.erro ?? "A leitura falhou");
    });

  const gerarUrl = (rotacionar: boolean) =>
    executar("webhook", async (s) => {
      const r = await evoApi.gerarWebhook(s, {
        rotacionar,
        registrarNaEvo,
        eventType: registrarNaEvo ? tipoEvento.trim() || undefined : undefined,
      });
      aplicar(r.config);
      setUrlRecemGerada(r.resultado.url);
      if (r.resultado.avisoEvo) toast.warning(r.resultado.avisoEvo);
    });

  const revogar = () =>
    executar("revogar", async (s) => {
      aplicar((await evoApi.revogarWebhook(s)).config);
      setUrlRecemGerada(null);
      toast.success("Webhook revogado");
    });

  const salvarLimite = () =>
    executar("limite", async (s) => {
      aplicar((await evoApi.salvarLimite(s, Number(limite))).config);
      toast.success("Limite salvo");
    });

  const retomar = () =>
    executar("retomar", async (s) => {
      aplicar((await evoApi.retomar(s)).config);
      toast.success("Integração retomada — a próxima rodada recalcula do zero");
    });

  const copiar = async (texto: string) => {
    try {
      await navigator.clipboard.writeText(texto);
      toast.success("URL copiada");
    } catch {
      toast.error("Não foi possível copiar — selecione o texto e copie à mão");
    }
  };

  // ── estado derivado ───────────────────────────────────────────────────────

  const c = config;
  const temChave = Boolean(c?.configurada);
  const conexaoOk = c?.conexaoOk === true;
  const temEscopo = (c?.grupos.length ?? 0) > 0;
  const plus = c?.plano !== "pro";
  const pausada = Boolean(c?.pausadaEm);
  const temToken = Boolean(c?.webhook.tokenPrefixo);
  const conciliacaoPorDia = 4; // planos + 1–3 páginas de membros (estimativa da rodada incremental)
  const leiturasPorDiaFormulario = (() => {
    const [hi, mi] = janelaInicio.split(":").map(Number);
    const [hf, mf] = janelaFim.split(":").map(Number);
    const minutos = hf * 60 + mf - (hi * 60 + mi);
    return minutos > 0 ? Math.floor(minutos / intervalo) + 1 : 0;
  })();
  const estouraPlus = plus && leiturasPorDiaFormulario * 30 > 850;

  const passos: { rotulo: string; feito: boolean; ancora: string }[] = c
    ? [
        { rotulo: "Credencial testada", feito: conexaoOk, ancora: "evo-credencial" },
        { rotulo: "O que é natação", feito: temEscopo, ancora: "evo-escopo" },
        { rotulo: "Carga inicial", feito: c.alunosVinculados > 0, ancora: "evo-carga" },
        { rotulo: "Catraca em escuta", feito: c.catracaAtiva, ancora: "evo-catraca" },
        { rotulo: "Conciliação diária", feito: c.reconciliacaoAtiva, ancora: "evo-conciliacao" },
      ]
    : [];

  const vazio = (titulo: string, texto: string) => (
    <div
      style={{
        background: "#F8FAFF",
        border: `2px dashed ${AZ.border}`,
        borderRadius: 12,
        padding: "22px 18px",
        textAlign: "center",
        fontFamily: AZ.FONT_UI,
      }}
    >
      <div style={{ fontSize: 13.5, fontWeight: 600, color: AZ.navy }}>{titulo}</div>
      <div style={{ fontSize: 12, color: AZ.muted, marginTop: 4 }}>{texto}</div>
    </div>
  );

  return (
    <AppShell>
      <PageHeaderBanner
        name="Integração EVO"
        description="Conecte a academia ao sistema EVO (W12) que ela já usa"
        sectionLabel="Somente admin Azulia"
        action={
          <button
            onClick={() => navigate({ to: "/integracoes" })}
            style={{ ...btnFantasma, display: "inline-flex", alignItems: "center", gap: 6 }}
          >
            <ArrowLeft size={14} /> Trocar de sistema
          </button>
        }
      />

      {!EVO_API_URL && (
        <div style={{ ...cardStyle, background: "#FEF2F2", border: "1px solid #FECACA" }}>
          <div
            style={{
              display: "flex",
              gap: 8,
              alignItems: "center",
              fontFamily: AZ.FONT_UI,
              color: "#991B1B",
            }}
          >
            <AlertTriangle size={16} />
            <strong>A API de integração EVO não está configurada neste build.</strong>
          </div>
          <div style={{ ...textoAjuda, color: "#7F1D1D", marginTop: 6 }}>
            Defina <code>VITE_EVO_API_URL</code> com o endereço público da API e inclua a mesma
            origem no <code>connect-src</code> de <code>public/_headers</code>.
          </div>
        </div>
      )}

      {carregando && EVO_API_URL && (
        <div style={{ ...cardStyle, fontFamily: AZ.FONT_UI, fontSize: 13, color: AZ.muted }}>
          Carregando…
        </div>
      )}

      {!carregando && erroCarga && (
        <div style={{ ...cardStyle, fontFamily: AZ.FONT_UI }}>
          <div style={{ color: "#991B1B", fontSize: 13.5, fontWeight: 600 }}>{erroCarga}</div>
          <button onClick={() => void carregar()} style={{ ...btnFantasma, marginTop: 10 }}>
            Tentar de novo
          </button>
        </div>
      )}

      {!carregando && c && (
        <>
          {/* Trava B: a rotina pausou sozinha. Não existe "aplicar mesmo assim". */}
          {pausada && (
            <div style={{ ...cardStyle, background: "#FFFBEB", border: "1px solid #FCD34D" }}>
              <div
                style={{
                  display: "flex",
                  alignItems: "center",
                  gap: 8,
                  marginBottom: 8,
                  flexWrap: "wrap",
                }}
              >
                <PauseCircle size={16} color="#B45309" />
                <div
                  style={{
                    fontFamily: AZ.FONT_TITLE,
                    fontSize: 16,
                    fontWeight: 700,
                    color: "#92400E",
                  }}
                >
                  Integração pausada automaticamente
                </div>
                <span style={{ marginLeft: "auto" }}>
                  <Selo tom="aviso">nada foi alterado</Selo>
                </span>
              </div>
              <div
                style={{ fontFamily: AZ.FONT_UI, fontSize: 13, color: "#78350F", lineHeight: 1.6 }}
              >
                Pausada em <strong>{dataHora(c.pausadaEm)}</strong>, pela conciliação diária.
                <br />
                Motivo:{" "}
                <strong>
                  {c.pausadaPorque ?? "a sincronização sairia muito do padrão da academia"}
                </strong>
                <br />A conciliação não roda e a catraca não marca presença até a retomada — as
                passagens continuam sendo gravadas no log.
              </div>
              <div style={{ marginTop: 12 }}>
                <button
                  onClick={retomar}
                  disabled={ocupado === "retomar"}
                  style={{ ...btnPrimario, background: "#FAA819", color: "#4A2C00" }}
                >
                  {ocupado === "retomar" ? "Retomando…" : "Retomar integração"}
                </button>
                <div
                  style={{ fontSize: 12, color: "#92400E", marginTop: 6, fontFamily: AZ.FONT_UI }}
                >
                  Só depois de conferir com a academia. A próxima rodada recalcula do zero e pausa
                  de novo se o volume continuar anômalo.
                </div>
              </div>
            </div>
          )}

          {/* Roteiro: o que falta para a integração estar de pé. */}
          <nav
            aria-label="Passos da configuração"
            style={{
              ...cardStyle,
              display: "grid",
              gridTemplateColumns: autoGrid(150, 5, 10),
              gap: 10,
            }}
          >
            {passos.map((p, i) => (
              <a
                key={p.ancora}
                href={`#${p.ancora}`}
                style={{
                  display: "flex",
                  alignItems: "center",
                  gap: 8,
                  minHeight: 44,
                  padding: "8px 10px",
                  borderRadius: 10,
                  background: p.feito ? "#F0FDF4" : "#F8FAFF",
                  border: `0.5px solid ${p.feito ? "#BBF7D0" : AZ.border}`,
                  textDecoration: "none",
                  fontFamily: AZ.FONT_UI,
                  fontSize: 12.5,
                  color: p.feito ? "#166534" : AZ.navy,
                  fontWeight: 600,
                  minWidth: 0,
                }}
              >
                <span
                  style={{
                    flex: "0 0 auto",
                    width: 22,
                    height: 22,
                    borderRadius: "50%",
                    display: "inline-flex",
                    alignItems: "center",
                    justifyContent: "center",
                    background: p.feito ? "#16A34A" : "#E2E8F0",
                    color: p.feito ? "#FFFFFF" : AZ.muted,
                    fontSize: 11,
                  }}
                >
                  {p.feito ? <Check size={13} /> : i + 1}
                </span>
                <span style={{ minWidth: 0 }}>{p.rotulo}</span>
              </a>
            ))}
          </nav>

          {/* ─────────────────────────────────────────────── 1. Credencial */}
          <Cartao
            id="evo-credencial"
            passo={1}
            titulo="Credencial da EVO"
            icone={<KeyRound size={16} />}
            selo={
              !temChave ? (
                <Selo tom="neutro">não configurada</Selo>
              ) : conexaoOk ? (
                <Selo tom="ok">
                  conexão ok
                  {c.alunosVisiveis != null &&
                    ` · ${c.alunosVisiveis >= 500 ? "500+" : c.alunosVisiveis} ativos visíveis`}
                </Selo>
              ) : c.conexaoOk === false ? (
                <Selo tom="erro">conexão recusada</Selo>
              ) : (
                <Selo tom="aviso">nunca testada</Selo>
              )
            }
          >
            <div style={{ display: "flex", flexWrap: "wrap", gap: 12 }}>
              <div style={{ flex: "1 1 min(240px, 100%)", minWidth: 0 }}>
                <Campo
                  rotulo="DNS da academia"
                  ajuda="O identificador da academia na EVO — é o usuário da API. Não é segredo."
                >
                  <input
                    style={inputStyle}
                    value={dns}
                    autoComplete="off"
                    spellCheck={false}
                    onChange={(e) => setDns(e.target.value.trim())}
                    placeholder="ex.: minhaacademia"
                  />
                </Campo>
              </div>
              <div style={{ flex: "1 1 min(280px, 100%)", minWidth: 0 }}>
                <Campo
                  rotulo="Unidade"
                  ajuda={
                    unidades
                      ? "Lista trazida da própria EVO para esta credencial."
                      : 'Credencial de rede enxerga várias unidades — clique em "Descobrir unidades" para escolher a desta escola.'
                  }
                >
                  {unidades && unidades.length > 0 ? (
                    <select
                      style={inputStyle}
                      value={unidadeId}
                      onChange={(e) => setUnidadeId(e.target.value)}
                    >
                      <option value="">todas (credencial de unidade única)</option>
                      {unidades.map((u) => (
                        <option key={u.id} value={u.id}>
                          {u.nome} (#{u.id})
                        </option>
                      ))}
                    </select>
                  ) : (
                    <div
                      style={{
                        ...inputStyle,
                        background: "#F8FAFF",
                        color: "#475569",
                        display: "flex",
                        alignItems: "center",
                      }}
                    >
                      {c.unidade
                        ? `${c.unidade.nome ?? "Unidade"} (#${c.unidade.id})`
                        : "todas (unidade única)"}
                    </div>
                  )}
                </Campo>
              </div>
            </div>

            {temChave && !trocandoChave ? (
              <Campo
                rotulo="Secret key"
                ajuda="Gravada no cofre (vault.secrets). O banco guarda só o identificador do segredo e os quatro últimos caracteres."
              >
                <div
                  style={{
                    ...inputStyle,
                    background: "#F8FAFF",
                    color: "#475569",
                    display: "flex",
                    alignItems: "center",
                    fontFamily: "ui-monospace, monospace",
                    fontSize: 12.5,
                  }}
                >
                  Chave cadastrada ••••••••{c.chaveUltimos4 ?? ""} — desde{" "}
                  {c.chaveDesde ? new Date(c.chaveDesde).toLocaleDateString("pt-BR") : "—"}
                </div>
              </Campo>
            ) : (
              <Campo
                rotulo="Secret key"
                ajuda="Gerada no painel da EVO, nas configurações de integração/API da academia. Vai para o cofre e nunca mais volta para esta tela."
              >
                <input
                  style={inputStyle}
                  type="password"
                  autoComplete="off"
                  value={secret}
                  onChange={(e) => setSecret(e.target.value)}
                  placeholder="cole aqui a secret key"
                />
              </Campo>
            )}

            <div style={{ display: "flex", gap: 10, flexWrap: "wrap", marginTop: 4 }}>
              <button
                onClick={descobrirUnidades}
                disabled={ocupado != null || !dns || (!temChave && !secret.trim())}
                style={desabilitado(
                  btnFantasma,
                  ocupado != null || !dns || (!temChave && !secret.trim()),
                )}
              >
                {ocupado === "unidades" ? "Descobrindo…" : "Descobrir unidades"}
              </button>
              <button
                onClick={salvarCredencial}
                disabled={ocupado != null || !dns || (!temChave && !secret.trim())}
                style={desabilitado(
                  btnPrimario,
                  ocupado != null || !dns || (!temChave && !secret.trim()),
                )}
              >
                {ocupado === "salvar" ? "Salvando…" : "Salvar credencial"}
              </button>
              <button
                onClick={testar}
                disabled={ocupado != null || !temChave}
                style={desabilitado(btnFantasma, ocupado != null || !temChave)}
              >
                {ocupado === "testar" ? "Testando…" : "Testar conexão"}
              </button>
              {temChave && !trocandoChave && (
                <button onClick={() => setTrocandoChave(true)} style={btnFantasma}>
                  Substituir chave
                </button>
              )}
              {trocandoChave && (
                <button
                  onClick={() => {
                    setTrocandoChave(false);
                    setSecret("");
                  }}
                  style={btnFantasma}
                >
                  Cancelar
                </button>
              )}
            </div>

            <div style={{ ...textoAjuda, marginTop: 12 }}>
              <strong style={{ color: AZ.navy }}>O que "Testar conexão" devolve.</strong> Só o
              veredito e quantas pessoas ativas vieram numa página (a EVO não informa o total —
              "500+" quer dizer que há pelo menos isso). Nunca o corpo da resposta, que traz dados
              de aluno. Cada teste gasta 1 requisição da cota.
            </div>
          </Cartao>

          {/* ─────────────────────────────────────── Plano da API e consumo */}
          <Cartao
            titulo="Plano da API EVO e consumo"
            icone={<Gauge size={16} />}
            selo={<Selo tom={plus ? "neutro" : "ok"}>{plus ? "API Plus" : "API Pro"}</Selo>}
          >
            <div
              style={{
                display: "grid",
                gridTemplateColumns: autoGrid(240, 2, 12),
                gap: 12,
                marginBottom: 14,
              }}
            >
              {(
                [
                  {
                    id: "plus" as const,
                    titulo: "Plus",
                    texto:
                      "1.000 requisições/mês e 100/dia. Sem webhook: a catraca é lida por polling, e cada leitura gasta cota.",
                  },
                  {
                    id: "pro" as const,
                    titulo: "Pro",
                    texto:
                      "Cobrado por requisição. Tem webhook: a EVO avisa cada passagem, sem precisar perguntar.",
                  },
                ] satisfies { id: PlanoApiEvo; titulo: string; texto: string }[]
              ).map((p) => {
                const ativo = c.plano === p.id;
                return (
                  <button
                    key={p.id}
                    disabled={ocupado != null || ativo}
                    onClick={() => salvarPlano(p.id, p.id === "plus" ? "polling" : c.modoCatraca)}
                    style={{
                      textAlign: "left",
                      background: ativo ? "#EFF6FF" : "#FFFFFF",
                      border: `${ativo ? 2 : 0.5}px solid ${ativo ? AZ.blue : AZ.border}`,
                      borderRadius: 10,
                      padding: "12px 14px",
                      cursor: ativo ? "default" : "pointer",
                      fontFamily: AZ.FONT_UI,
                      minHeight: 44,
                    }}
                  >
                    <div style={{ fontSize: 14, fontWeight: 700, color: AZ.navy }}>
                      {p.titulo} {ativo && <Check size={13} style={{ verticalAlign: "-2px" }} />}
                    </div>
                    <div style={{ ...textoAjuda, marginTop: 3 }}>{p.texto}</div>
                  </button>
                );
              })}
            </div>

            <div style={{ display: "grid", gridTemplateColumns: autoGrid(220, 2, 16), gap: 16 }}>
              <Medidor rotulo="Hoje" usado={c.cota.dia} limite={c.cota.limiteDia} />
              <Medidor rotulo="Este mês" usado={c.cota.mes} limite={c.cota.limiteMes} />
            </div>

            <div style={{ ...textoAjuda, marginTop: 12 }}>
              Contagem da própria integração. Com a configuração atual, a catraca faz cerca de{" "}
              <strong>
                {c.catracaAtiva && c.modoCatraca === "polling" ? c.polling.requisicoesPorDia : 0}
              </strong>{" "}
              leitura(s) por dia e a conciliação diária ~{conciliacaoPorDia}.
              {plus &&
                " No Plus, a leitura da catraca para em 80/dia e 850/mês — o resto da cota fica reservado para a conciliação e para esta tela."}
            </div>

            <div
              style={{
                display: "flex",
                gap: 10,
                flexWrap: "wrap",
                alignItems: "center",
                marginTop: 10,
              }}
            >
              <button
                onClick={consultarConsumo}
                disabled={ocupado != null || !temChave}
                style={desabilitado(btnFantasma, ocupado != null || !temChave)}
              >
                {ocupado === "consumo" ? "Consultando…" : "Consultar o número oficial na EVO"}
              </button>
              <span style={textoAjuda}>
                {c.cota.oficialRequisicoes != null
                  ? `EVO: ${c.cota.oficialRequisicoes.toLocaleString("pt-BR")} requisição(ões) no mês, em ${dataHora(c.cota.oficialEm)}.`
                  : "Custa 1 requisição."}
              </span>
            </div>
          </Cartao>

          {/* ────────────────────────────────────────── 2. O que é natação */}
          <Cartao
            id="evo-escopo"
            passo={2}
            titulo="O que é natação"
            icone={<Waves size={16} />}
            selo={
              temEscopo ? (
                <Selo tom="ok">{c.grupos.length} grupo(s)</Selo>
              ) : (
                <Selo tom="aviso">nenhum grupo marcado</Selo>
              )
            }
          >
            {!conexaoOk ? (
              vazio(
                "Teste a conexão primeiro",
                "O catálogo de grupos de atividade vem da EVO desta academia.",
              )
            ) : (
              <>
                <div style={{ ...textoAjuda, marginBottom: 10 }}>
                  Marque os <strong>grupos de atividade</strong> da EVO que são natação. Entra na
                  integração quem tem contrato num plano que libera um desses grupos — o resto da
                  academia (musculação, lutas…) nunca chega à Azulia.
                </div>

                {catalogo === null ? (
                  <div
                    style={{
                      display: "flex",
                      gap: 8,
                      flexWrap: "wrap",
                      alignItems: "center",
                      marginBottom: 10,
                    }}
                  >
                    {c.grupos.map((g) => (
                      <Selo key={g.id} tom="neutro">
                        {g.nome}
                      </Selo>
                    ))}
                    <button
                      onClick={buscarGrupos}
                      disabled={ocupado != null}
                      style={desabilitado(btnFantasma, ocupado != null)}
                    >
                      {ocupado === "grupos"
                        ? "Buscando…"
                        : temEscopo
                          ? "Alterar seleção"
                          : "Buscar grupos de atividade na EVO"}
                    </button>
                  </div>
                ) : (
                  <>
                    <div
                      style={{
                        display: "grid",
                        gridTemplateColumns: autoGrid(220, 3, 8),
                        gap: 8,
                        marginBottom: 10,
                      }}
                    >
                      {catalogo.map((g) => {
                        const marcado = selecao.has(g.id);
                        return (
                          <label
                            key={g.id}
                            style={{
                              display: "flex",
                              gap: 10,
                              alignItems: "center",
                              minHeight: 44,
                              padding: "8px 12px",
                              borderRadius: 10,
                              border: `0.5px solid ${marcado ? AZ.blue : AZ.border}`,
                              background: marcado ? "#EFF6FF" : "#FFFFFF",
                              cursor: "pointer",
                              fontFamily: AZ.FONT_UI,
                              fontSize: 13,
                              color: AZ.navy,
                              minWidth: 0,
                            }}
                          >
                            <input
                              type="checkbox"
                              checked={marcado}
                              onChange={() => {
                                const n = new Map(selecao);
                                if (marcado) n.delete(g.id);
                                else n.set(g.id, g.nome);
                                setSelecao(n);
                              }}
                            />
                            <span style={{ minWidth: 0, flex: 1 }}>{g.nome}</span>
                            <span style={{ color: AZ.muted, fontSize: 11.5 }}>
                              {g.atividades} atividade{g.atividades === 1 ? "" : "s"}
                            </span>
                          </label>
                        );
                      })}
                    </div>
                    <div style={{ display: "flex", gap: 10, flexWrap: "wrap" }}>
                      <button
                        onClick={salvarGrupos}
                        disabled={ocupado != null}
                        style={desabilitado(btnPrimario, ocupado != null)}
                      >
                        {ocupado === "salvarGrupos" ? "Salvando…" : "Salvar seleção"}
                      </button>
                      <button
                        onClick={() => {
                          setCatalogo(null);
                          setSelecao(new Map(c.grupos.map((g) => [g.id, g.nome])));
                        }}
                        style={btnFantasma}
                      >
                        Cancelar
                      </button>
                    </div>
                  </>
                )}

                <div
                  style={{ borderTop: `0.5px solid ${AZ.border}`, marginTop: 14, paddingTop: 12 }}
                >
                  <div
                    style={{ display: "flex", gap: 12, flexWrap: "wrap", alignItems: "flex-end" }}
                  >
                    <label
                      style={{
                        display: "flex",
                        gap: 8,
                        alignItems: "center",
                        minHeight: 44,
                        fontFamily: AZ.FONT_UI,
                        fontSize: 13,
                        color: AZ.navy,
                        fontWeight: 600,
                      }}
                    >
                      <input
                        type="checkbox"
                        checked={filtroIdadeAtivo}
                        onChange={(e) => setFiltroIdadeAtivo(e.target.checked)}
                      />
                      Só trazer alunos até
                    </label>
                    <input
                      style={{ ...inputStyle, width: 90 }}
                      inputMode="numeric"
                      disabled={!filtroIdadeAtivo}
                      value={idadeMaxima}
                      onChange={(e) => setIdadeMaxima(e.target.value.replace(/\D/g, ""))}
                      placeholder="12"
                    />
                    <span
                      style={{
                        fontFamily: AZ.FONT_UI,
                        fontSize: 13,
                        color: AZ.navy,
                        minHeight: 44,
                        display: "flex",
                        alignItems: "center",
                      }}
                    >
                      anos
                    </span>
                    <button
                      onClick={salvarFiltroIdade}
                      disabled={ocupado != null}
                      style={desabilitado(btnFantasma, ocupado != null)}
                    >
                      {ocupado === "idade" ? "Salvando…" : "Salvar filtro"}
                    </button>
                  </div>
                  <div style={{ ...textoAjuda, marginTop: 6 }}>
                    Vale só para matrícula NOVA. Quem já está na Azulia nunca é desativado por ter
                    passado da idade.
                  </div>
                </div>
              </>
            )}
          </Cartao>

          {/* ───────────────────────────────────────────── 3. Carga inicial */}
          <Cartao
            id="evo-carga"
            passo={3}
            titulo="Carga inicial"
            icone={<Download size={16} />}
            selo={
              c.alunosVinculados > 0 ? (
                <Selo tom="ok">{c.alunosVinculados} aluno(s) vinculados à EVO</Selo>
              ) : (
                <Selo tom="neutro">ainda não feita</Selo>
              )
            }
          >
            {!conexaoOk || !temEscopo ? (
              vazio(
                !conexaoOk ? "Teste a conexão primeiro" : "Marque o que é natação primeiro",
                "A prévia lê os alunos da EVO dentro dos grupos de atividade marcados.",
              )
            ) : (
              <>
                <div style={{ ...textoAjuda, marginBottom: 10 }}>
                  A prévia mostra o que aconteceria, sem escrever nada. Hoje a escola tem{" "}
                  <strong>{c.alunosNaAzulia}</strong> aluno(s) ativo(s) na Azulia. Alunos novos
                  entram na turma de espera e os gestores recebem o aviso de alocação. A prévia
                  gasta algumas requisições (uma por página de 500 alunos, mais o catálogo de
                  planos).
                </div>

                <div style={{ display: "flex", gap: 10, flexWrap: "wrap" }}>
                  <button
                    onClick={verPrevia}
                    disabled={ocupado != null}
                    style={desabilitado(btnPrimario, ocupado != null)}
                  >
                    {ocupado === "previa"
                      ? "Montando prévia…"
                      : previa
                        ? "Refazer prévia"
                        : "Ver prévia"}
                  </button>
                  {previa?.plano && (
                    <button
                      onClick={() => setConfirmarCarga(true)}
                      disabled={ocupado != null}
                      style={desabilitado(
                        { ...btnPrimario, background: "#16A34A" },
                        ocupado != null,
                      )}
                    >
                      {ocupado === "carga" ? "Aplicando…" : "Aplicar carga"}
                    </button>
                  )}
                </div>

                {previa?.plano && (
                  <div style={{ marginTop: 14, minWidth: 0 }}>
                    <div style={{ ...textoAjuda, marginBottom: 4 }}>
                      {previa.plano.listed} aluno(s) de natação na EVO · {previa.requisicoes}{" "}
                      requisição(ões) gastas
                      {previa.plano.linksToFix > 0 &&
                        ` · ${previa.plano.linksToFix} aluno(s) já existentes vão ganhar vínculo com a EVO`}
                    </div>
                    <PactoReconcilePreview
                      plan={previa.plano}
                      noChangeGroupName={new Map()}
                      openBucket={balde}
                      setOpenBucket={setBalde}
                      idLabel="ID EVO"
                      ausenteLabel="não está mais na EVO"
                      motivosExtras={{ identificador_repetido: "↷ ID repetido na Azulia" }}
                    />
                  </div>
                )}
              </>
            )}
          </Cartao>

          {/* ──────────────────────────────────────────────────── 4. Catraca */}
          <Cartao
            id="evo-catraca"
            passo={4}
            titulo="Catraca e presença automática"
            icone={<Ticket size={16} />}
            selo={
              !c.catracaAtiva ? (
                <Selo tom="neutro">desligada</Selo>
              ) : c.presencaAutomaticaAtiva ? (
                <Selo tom="ok">marcando presença</Selo>
              ) : (
                <Selo tom="aviso">em escuta</Selo>
              )
            }
          >
            {!conexaoOk ? (
              vazio("Teste a conexão primeiro", "A catraca é lida com a credencial desta escola.")
            ) : (
              <>
                <Interruptor
                  ligado={c.catracaAtiva}
                  rotulo="Ler a catraca"
                  bloqueado={ocupado != null}
                  explicacao={
                    plus
                      ? "A integração pergunta à EVO pelas passagens, no intervalo e na janela abaixo, e grava cada uma no log."
                      : c.modoCatraca === "webhook"
                        ? "A EVO avisa cada passagem pela URL do webhook, e cada uma é gravada no log."
                        : "A integração pergunta à EVO pelas passagens e grava cada uma no log."
                  }
                  onChange={(v) => alternar("catraca", v)}
                />
                <Interruptor
                  ligado={c.presencaAutomaticaAtiva}
                  rotulo="Transformar passagem em presença"
                  bloqueado={ocupado != null || !c.catracaAtiva}
                  motivoBloqueio="Ligue a leitura da catraca primeiro."
                  explicacao={
                    <>
                      Desligado = <strong>fase de escuta</strong>: tudo é gravado e nada é decidido.
                      Comece assim e confira no log o que a catraca desta academia manda antes de
                      ligar. Ligado, a passagem vira presença na aula do aluno (de 30 min antes do
                      início até o fim). Pessoa que não é aluno da Azulia nunca é cadastrada pela
                      catraca.
                    </>
                  }
                  onChange={(v) => alternar("presencaAutomatica", v)}
                />

                {/* Modo da leitura */}
                {!plus && (
                  <div style={{ display: "flex", gap: 8, flexWrap: "wrap", margin: "8px 0 12px" }}>
                    {(["polling", "webhook"] as const).map((m) => (
                      <button
                        key={m}
                        disabled={ocupado != null || c.modoCatraca === m}
                        onClick={() => salvarPlano("pro", m)}
                        style={{
                          ...btnFantasma,
                          background: c.modoCatraca === m ? "#EFF6FF" : "#FFFFFF",
                          border: `${c.modoCatraca === m ? 2 : 0.5}px solid ${c.modoCatraca === m ? AZ.blue : AZ.border}`,
                        }}
                      >
                        {m === "polling" ? "Ler por polling" : "Receber por webhook"}
                      </button>
                    ))}
                  </div>
                )}

                {c.modoCatraca === "polling" ? (
                  <div style={{ borderTop: `0.5px solid ${AZ.border}`, paddingTop: 12 }}>
                    <div
                      style={{
                        display: "grid",
                        gridTemplateColumns: autoGrid(160, 3, 12),
                        gap: 12,
                      }}
                    >
                      <Campo rotulo="Ler a cada">
                        <select
                          style={inputStyle}
                          value={intervalo}
                          onChange={(e) => setIntervalo(Number(e.target.value))}
                        >
                          {INTERVALOS.map((m) => (
                            <option key={m} value={m}>
                              {m < 60 ? `${m} minutos` : m === 60 ? "1 hora" : `${m / 60} horas`}
                            </option>
                          ))}
                        </select>
                      </Campo>
                      <Campo rotulo="Das">
                        <input
                          type="time"
                          style={inputStyle}
                          value={janelaInicio}
                          onChange={(e) => setJanelaInicio(e.target.value)}
                        />
                      </Campo>
                      <Campo rotulo="Até">
                        <input
                          type="time"
                          style={inputStyle}
                          value={janelaFim}
                          onChange={(e) => setJanelaFim(e.target.value)}
                        />
                      </Campo>
                    </div>
                    <div style={{ ...textoAjuda, color: estouraPlus ? "#B91C1C" : AZ.muted }}>
                      ≈ {leiturasPorDiaFormulario} leitura(s) por dia, ~
                      {leiturasPorDiaFormulario * 30} por mês.
                      {estouraPlus &&
                        " Passa do que o plano Plus reserva para a catraca (850/mês) — aumente o intervalo ou encurte a janela."}{" "}
                      Hora de parede da academia. Fora da janela a catraca não é lida; a primeira
                      leitura do dia pega a noite inteira.
                    </div>
                    <div style={{ display: "flex", gap: 10, flexWrap: "wrap", marginTop: 10 }}>
                      <button
                        onClick={salvarPolling}
                        disabled={ocupado != null || estouraPlus}
                        style={desabilitado(btnPrimario, ocupado != null || estouraPlus)}
                      >
                        {ocupado === "polling" ? "Salvando…" : "Salvar leitura"}
                      </button>
                      <button
                        onClick={lerAgora}
                        disabled={ocupado != null}
                        style={desabilitado(btnFantasma, ocupado != null)}
                      >
                        {ocupado === "lerAgora" ? "Lendo…" : "Ler agora"}
                      </button>
                    </div>
                    <div style={{ ...textoAjuda, marginTop: 8 }}>
                      Última leitura: <strong>{dataHora(c.polling.ultimaLeitura)}</strong> ·
                      passagens lidas até <strong>{horaDeParede(c.polling.lidoAte)}</strong>
                    </div>
                  </div>
                ) : (
                  <div style={{ borderTop: `0.5px solid ${AZ.border}`, paddingTop: 12 }}>
                    {urlRecemGerada ? (
                      <div
                        style={{
                          background: "#F0FDF4",
                          border: "1px solid #BBF7D0",
                          borderRadius: 10,
                          padding: 12,
                        }}
                      >
                        <div
                          style={{
                            fontFamily: AZ.FONT_UI,
                            fontSize: 13,
                            fontWeight: 700,
                            color: "#166534",
                            marginBottom: 6,
                          }}
                        >
                          Copie agora — esta URL não volta a ser exibida
                        </div>
                        <div
                          style={{
                            fontFamily: "ui-monospace, monospace",
                            fontSize: 12,
                            background: "#FFFFFF",
                            border: `0.5px solid ${AZ.border}`,
                            borderRadius: 8,
                            padding: "10px 12px",
                            wordBreak: "break-all",
                          }}
                        >
                          {urlRecemGerada}
                        </div>
                        <button
                          onClick={() => copiar(urlRecemGerada)}
                          style={{
                            ...btnFantasma,
                            marginTop: 8,
                            display: "inline-flex",
                            gap: 6,
                            alignItems: "center",
                          }}
                        >
                          <Copy size={14} /> Copiar URL
                        </button>
                      </div>
                    ) : (
                      <div style={textoAjuda}>
                        {temToken ? (
                          <>
                            URL ativa: <code>…/webhooks/evo/{c.webhook.tokenPrefixo}••••</code>,
                            criada em {dataHora(c.webhook.tokenCriadoEm)}
                            {c.webhook.registradoNaEvo
                              ? " · registrada na EVO"
                              : " · cadastre-a no painel da EVO"}
                            .
                            {c.webhook.gracaAte &&
                              ` A URL anterior vale até ${dataHora(c.webhook.gracaAte)}.`}
                          </>
                        ) : (
                          "Nenhuma URL gerada. O endereço aparece uma única vez, na hora da geração — o banco guarda só o hash."
                        )}
                      </div>
                    )}

                    <label
                      style={{
                        display: "flex",
                        gap: 8,
                        alignItems: "center",
                        minHeight: 44,
                        marginTop: 10,
                        fontFamily: AZ.FONT_UI,
                        fontSize: 13,
                        color: AZ.navy,
                      }}
                    >
                      <input
                        type="checkbox"
                        checked={registrarNaEvo}
                        onChange={(e) => setRegistrarNaEvo(e.target.checked)}
                      />
                      Registrar a URL na EVO automaticamente
                    </label>
                    {registrarNaEvo && (
                      <Campo
                        rotulo="Tipo de evento da catraca na EVO"
                        ajuda="A EVO não documenta qual tipo de evento corresponde à passagem na catraca — confirme com o suporte da EVO. Sem isso, cadastre a URL manualmente no painel."
                      >
                        <input
                          style={inputStyle}
                          value={tipoEvento}
                          onChange={(e) => setTipoEvento(e.target.value)}
                        />
                      </Campo>
                    )}

                    <div style={{ display: "flex", gap: 10, flexWrap: "wrap", marginTop: 6 }}>
                      <button
                        onClick={() => gerarUrl(temToken)}
                        disabled={ocupado != null}
                        style={desabilitado(btnPrimario, ocupado != null)}
                      >
                        {ocupado === "webhook"
                          ? "Gerando…"
                          : temToken
                            ? "Rotacionar URL (48 h de graça)"
                            : "Gerar URL do webhook"}
                      </button>
                      {temToken && (
                        <button
                          onClick={revogar}
                          disabled={ocupado != null}
                          style={desabilitado(btnPerigo, ocupado != null)}
                        >
                          {ocupado === "revogar" ? "Revogando…" : "Revogar agora"}
                        </button>
                      )}
                    </div>
                  </div>
                )}
              </>
            )}
          </Cartao>

          {/* ──────────────────────────────────────── 5. Conciliação diária */}
          <Cartao
            id="evo-conciliacao"
            passo={5}
            titulo="Conciliação diária"
            icone={<RefreshCw size={16} />}
            selo={
              pausada ? (
                <Selo tom="aviso">pausada</Selo>
              ) : c.reconciliacaoAtiva ? (
                <Selo tom="ok">ligada</Selo>
              ) : (
                <Selo tom="neutro">desligada</Selo>
              )
            }
          >
            <Interruptor
              ligado={c.reconciliacaoAtiva}
              rotulo="Conciliar com a EVO toda madrugada"
              bloqueado={ocupado != null || !conexaoOk || !temEscopo}
              motivoBloqueio={
                !conexaoOk ? "Teste a conexão primeiro." : "Marque o que é natação primeiro."
              }
              explicacao={
                <>
                  Nos dias comuns, só quem <strong>mudou</strong> na EVO desde a véspera (é o que
                  cabe no plano Plus): aluno novo entra na turma de espera, contrato de natação
                  encerrado vira aluno inativo. Uma vez por semana a varredura é{" "}
                  <strong>completa</strong> — só ela percebe quem sumiu da EVO. A conciliação nunca
                  reativa aluno nem desativa adulto.
                </>
              }
              onChange={(v) => alternar("reconciliacao", v)}
            />

            <div
              style={{
                display: "flex",
                gap: 12,
                flexWrap: "wrap",
                alignItems: "flex-end",
                borderTop: `0.5px solid ${AZ.border}`,
                paddingTop: 12,
              }}
            >
              <div style={{ flex: "0 1 220px", minWidth: 0 }}>
                <Campo
                  rotulo="Trava de segurança (%)"
                  ajuda="Se uma rodada for desativar mais que isso dos alunos ativos, nada é aplicado e a integração pausa."
                >
                  <input
                    style={inputStyle}
                    inputMode="numeric"
                    value={limite}
                    onChange={(e) => setLimite(e.target.value.replace(/\D/g, ""))}
                  />
                </Campo>
              </div>
              <button
                onClick={salvarLimite}
                disabled={ocupado != null || !limite || Number(limite) === c.limiteDesativacaoPct}
                style={{
                  ...desabilitado(
                    btnFantasma,
                    ocupado != null || !limite || Number(limite) === c.limiteDesativacaoPct,
                  ),
                  marginBottom: 12,
                }}
              >
                {ocupado === "limite" ? "Salvando…" : "Salvar limite"}
              </button>
            </div>

            <div style={{ ...textoAjuda, marginBottom: 10 }}>
              Última conciliação: <strong>{dataHora(c.ultimaConciliacao)}</strong> · última
              varredura completa: <strong>{dataHora(c.ultimaVarreduraCompleta)}</strong>
            </div>

            {c.rodadas.length > 0 && (
              <div
                className="az-scroll-x"
                style={{ border: `0.5px solid ${AZ.border}`, borderRadius: 10 }}
              >
                <table
                  style={{
                    width: "100%",
                    minWidth: 640,
                    borderCollapse: "collapse",
                    fontFamily: AZ.FONT_UI,
                    fontSize: 12,
                  }}
                >
                  <thead style={{ background: "#F8FAFF" }}>
                    <tr>
                      {[
                        "Quando",
                        "Rodada",
                        "Situação",
                        "Novos",
                        "Desativados",
                        "Requisições",
                        "Observação",
                      ].map((h) => (
                        <th
                          key={h}
                          style={{
                            padding: "8px 10px",
                            textAlign: "left",
                            color: AZ.muted,
                            fontWeight: 600,
                          }}
                        >
                          {h}
                        </th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {c.rodadas.map((r) => (
                      <tr key={r.id} style={{ borderTop: `0.5px solid ${AZ.border}` }}>
                        <td style={{ padding: "8px 10px", whiteSpace: "nowrap" }}>
                          {dataHora(r.inicio)}
                        </td>
                        <td style={{ padding: "8px 10px" }}>{ROTULO_RODADA[r.tipo] ?? r.tipo}</td>
                        <td style={{ padding: "8px 10px" }}>
                          <Selo tom={TOM_RODADA[r.status] ?? "neutro"}>
                            {r.aplicada ? r.status : `${r.status} · não aplicada`}
                          </Selo>
                        </td>
                        <td style={{ padding: "8px 10px" }}>{r.criados}</td>
                        <td style={{ padding: "8px 10px" }}>{r.desativados}</td>
                        <td style={{ padding: "8px 10px" }}>{r.requisicoes}</td>
                        <td style={{ padding: "8px 10px", color: AZ.muted, maxWidth: 320 }}>
                          {r.mensagem ?? "—"}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </Cartao>

          {/* ─────────────────────────────────────────────────────── Log */}
          <Cartao
            titulo="Log da catraca e do webhook"
            icone={<ScrollText size={16} />}
            selo={<Selo tom="neutro">últimas 24 h: {c.eventos24h.total}</Selo>}
          >
            <div
              style={{
                display: "grid",
                gridTemplateColumns: autoGrid(120, 4, 10),
                gap: 10,
                marginBottom: 12,
              }}
            >
              {(
                [
                  ["processados", c.eventos24h.processados, "#166534"],
                  ["ignorados", c.eventos24h.ignorados, "#92400E"],
                  ["erros", c.eventos24h.erros, "#991B1B"],
                  ["total", c.eventos24h.total, AZ.navy],
                ] as const
              ).map(([rotulo, n, cor]) => (
                <div
                  key={rotulo}
                  style={{
                    background: "#F8FAFF",
                    borderRadius: 10,
                    padding: "10px 12px",
                    minWidth: 0,
                  }}
                >
                  <div
                    style={{ fontFamily: AZ.FONT_TITLE, fontSize: 22, fontWeight: 700, color: cor }}
                  >
                    {n}
                  </div>
                  <div style={{ ...textoAjuda, fontSize: 11.5 }}>{rotulo}</div>
                </div>
              ))}
            </div>

            <div style={{ ...textoAjuda, marginBottom: 10 }}>
              Na fase de escuta, espere quase tudo como <strong>ignorado</strong>: é o comportamento
              certo. Leia a coluna de detalhe — vocabulário que a integração ainda não conhece
              aparece com o texto cru da EVO.
            </div>

            {c.eventos.length === 0 ? (
              vazio(
                "Nenhum evento ainda",
                "As passagens aparecem aqui assim que a catraca for lida.",
              )
            ) : (
              <div
                className="az-scroll-x"
                style={{ border: `0.5px solid ${AZ.border}`, borderRadius: 10 }}
              >
                <table
                  style={{
                    width: "100%",
                    minWidth: 680,
                    borderCollapse: "collapse",
                    fontFamily: AZ.FONT_UI,
                    fontSize: 12,
                  }}
                >
                  <thead style={{ background: "#F8FAFF" }}>
                    <tr>
                      {["Recebido", "Origem", "Aluno", "Situação", "Detalhe"].map((h) => (
                        <th
                          key={h}
                          style={{
                            padding: "8px 10px",
                            textAlign: "left",
                            color: AZ.muted,
                            fontWeight: 600,
                          }}
                        >
                          {h}
                        </th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {c.eventos.map((e) => {
                      const st = ROTULO_STATUS_EVENTO[e.status] ?? {
                        texto: e.status,
                        tom: "neutro" as Tom,
                      };
                      return (
                        <tr key={e.id} style={{ borderTop: `0.5px solid ${AZ.border}` }}>
                          <td style={{ padding: "8px 10px", whiteSpace: "nowrap" }}>
                            {dataHora(e.recebidoEm)}
                          </td>
                          <td style={{ padding: "8px 10px" }}>
                            {e.origem === "webhook" ? `webhook · ${e.tipo}` : "polling"}
                          </td>
                          <td style={{ padding: "8px 10px", fontWeight: 600, color: AZ.ink }}>
                            {e.aluno ?? "—"}
                            {e.idExterno && (
                              <span style={{ color: AZ.muted, fontWeight: 400 }}>
                                {" "}
                                #{e.idExterno}
                              </span>
                            )}
                          </td>
                          <td style={{ padding: "8px 10px" }}>
                            <Selo tom={st.tom}>{st.texto}</Selo>
                          </td>
                          <td style={{ padding: "8px 10px", color: AZ.muted }}>
                            {e.detalhe ?? "—"}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}

            <button
              onClick={() => void carregar()}
              disabled={ocupado != null}
              style={{ ...btnFantasma, marginTop: 10 }}
            >
              Atualizar
            </button>
          </Cartao>

          {/* Confirmação da carga: os números da prévia, de novo, antes de escrever. */}
          <Dialog open={confirmarCarga} onOpenChange={setConfirmarCarga}>
            <DialogContent
              style={{
                width: "min(480px, 100%)",
                maxHeight: "calc(100dvh - 32px)",
                overflowY: "auto",
              }}
            >
              <DialogHeader>
                <DialogTitle>Aplicar a carga inicial?</DialogTitle>
                <DialogDescription>
                  {previa?.plano && (
                    <>
                      <strong>{previa.plano.toCreate.length}</strong> aluno(s) novo(s) entram na
                      turma de espera e <strong>{previa.plano.toDeactivate.length}</strong> aluno(s)
                      são desativado(s).{" "}
                      {previa.plano.linksToFix > 0 &&
                        `${previa.plano.linksToFix} aluno(s) existentes ganham vínculo com a EVO. `}
                      A EVO é consultada de novo na hora de aplicar — se algo mudou desde a prévia,
                      vale o que a EVO disser agora.
                    </>
                  )}
                </DialogDescription>
              </DialogHeader>
              <DialogFooter style={{ gap: 8, flexWrap: "wrap" }}>
                <button onClick={() => setConfirmarCarga(false)} style={btnFantasma}>
                  Cancelar
                </button>
                <button onClick={aplicarCarga} style={{ ...btnPrimario, background: "#16A34A" }}>
                  Aplicar
                </button>
              </DialogFooter>
            </DialogContent>
          </Dialog>
        </>
      )}
    </AppShell>
  );
}
