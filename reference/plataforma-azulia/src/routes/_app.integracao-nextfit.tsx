import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { useEffect, useRef, useState } from "react";
import {
  KeyRound,
  Waves,
  Download,
  RefreshCw,
  PauseCircle,
  ArrowLeft,
  Check,
  AlertTriangle,
  Loader2,
  Search,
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
  nextFitApi,
  acompanharRodada,
  ErroNextFitApi,
  NEXTFIT_API_URL,
  type AcompanhamentoRodada,
  type ConfigNextFit,
  type PlanoNextFit,
} from "@/lib/nextfit-api";

export const Route = createFileRoute("/_app/integracao-nextfit")({
  head: () => ({ meta: [{ title: "Integração Next Fit — Azulia OS" }] }),
  component: IntegracaoNextFitPage,
});

// -----------------------------------------------------------------------------
// Integração Next Fit — o análogo de /integracao-tecnofit, desenhado para o que a
// Next Fit tem de diferente:
//
//   • Credencial é uma Api Key só (cabeçalho X-Api-Key), de uma academia — não há
//     unidade a escolher. O endereço da API não está no swagger: vem preenchido com
//     um valor provisório e pode ser trocado (só para *.nextfit.com.br).
//   • "O que é natação" é por PLANO da Next Fit: o contrato do aluno traz o código da
//     modalidade, mas a API não tem endpoint que dê o nome dela.
//   • Sem catraca: a API Pública da Next Fit não tem acessos. Só cadastro (carga
//     inicial com prévia e conciliação diária).
//   • Sem responsável: o aluno entra com o placeholder, por decisão do dono.
//
// A tela fala com a API .NET (`src/lib/nextfit-api.ts`), não com server function.
// Sem item na barra lateral, como /integracao-tecnofit: o acesso é por /integracoes.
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

const dataHora = (iso: string | null | undefined) =>
  iso ? new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" }) : "—";

const ROTULO_RODADA: Record<string, string> = {
  preview: "prévia",
  initial_load: "carga inicial",
  full_sweep: "diária (completa)",
  manual: "manual",
};

const TOM_RODADA: Record<string, Tom> = {
  ok: "ok",
  partial: "aviso",
  paused: "aviso",
  error: "erro",
  running: "neutro",
};

/** Comparação de busca: minúsculas e sem acento ("natacao" acha "NATAÇÃO"). */
const semAcento = (s: string) =>
  s
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .toLowerCase();

const URL_PADRAO = "https://api.nextfit.com.br";

function IntegracaoNextFitPage() {
  const navigate = useNavigate();
  const { role, schoolId, loading } = useRole();
  const podeVer = isAzuliaAdmin(role);

  const [config, setConfig] = useState<ConfigNextFit | null>(null);
  const [carregando, setCarregando] = useState(true);
  const [erroCarga, setErroCarga] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState<string | null>(null);

  // Credencial
  const [apiKey, setApiKey] = useState("");
  const [apiBaseUrl, setApiBaseUrl] = useState(URL_PADRAO);
  const [trocandoChave, setTrocandoChave] = useState(false);

  // Escopo
  const [catalogo, setCatalogo] = useState<PlanoNextFit[] | null>(null);
  const [busca, setBusca] = useState("");
  const [selecao, setSelecao] = useState<Map<number, string>>(new Map());
  const [filtroIdadeAtivo, setFiltroIdadeAtivo] = useState(false);
  const [idadeMaxima, setIdadeMaxima] = useState("");

  // Conciliação
  const [limite, setLimite] = useState("20");

  // Carga inicial — a rodada roda em segundo plano na API.
  const [previa, setPrevia] = useState<AcompanhamentoRodada | null>(null);
  const [balde, setBalde] = useState<PactoPreviewBucket>("create");
  const [confirmarCarga, setConfirmarCarga] = useState(false);
  const [emAndamento, setEmAndamento] = useState<{
    tipo: "previa" | "carga";
    progresso: string | null;
  } | null>(null);
  const acompanhamento = useRef<AbortController | null>(null);

  useEffect(() => {
    if (!loading && !podeVer) navigate({ to: "/reino-central", replace: true });
  }, [loading, podeVer, navigate]);

  const aplicar = (c: ConfigNextFit) => {
    setConfig(c);
    setApiKey("");
    setApiBaseUrl(c.apiBaseUrl || URL_PADRAO);
    setTrocandoChave(false);
    setSelecao(new Map(c.planos.map((p) => [p.id, p.nome])));
    setFiltroIdadeAtivo(c.filtroIdadeAtivo);
    setIdadeMaxima(c.filtroIdadeMaxima != null ? String(c.filtroIdadeMaxima) : "");
    setLimite(String(c.limiteDesativacaoPct));
  };

  /** Erro de escola trocada some da tela; o resto vira toast. */
  const tratar = (e: unknown) => {
    if (e instanceof ErroNextFitApi && e.vendorTrocado) {
      setConfig(null);
      navigate({ to: "/integracoes", replace: true });
      return;
    }
    toast.error(e instanceof Error ? e.message : "Falha inesperada");
  };

  /**
   * Acompanha uma rodada até terminar. A prévia guarda o plano para desenhar; a
   * carga só avisa o desfecho. Fechar a tela não interrompe a rodada na API.
   */
  const acompanhar = async (s: string, rodadaId: string, tipo: "previa" | "carga") => {
    acompanhamento.current?.abort();
    const ctl = new AbortController();
    acompanhamento.current = ctl;
    setEmAndamento({ tipo, progresso: null });

    try {
      const fim = await acompanharRodada(
        s,
        rodadaId,
        (progresso) => {
          if (!ctl.signal.aborted) setEmAndamento({ tipo, progresso });
        },
        ctl.signal,
      );
      if (!fim || ctl.signal.aborted) return;

      aplicar((await nextFitApi.obter(s)).config);

      if (tipo === "previa") {
        if (fim.status !== "ok" || !fim.plano) {
          toast.error(fim.mensagem ?? "A prévia não pôde ser montada");
          setPrevia(null);
          return;
        }
        setPrevia(fim);
        setBalde(fim.plano.toCreate.length > 0 ? "create" : "nochange");
      } else if (fim.status === "ok") {
        toast.success(
          `Carga aplicada — ${fim.plano?.toCreate.length ?? 0} aluno(s) na fila de alocação`,
        );
      } else {
        toast.error(fim.mensagem ?? `Carga terminou com status ${fim.status}`);
      }
    } catch (e) {
      if (!ctl.signal.aborted) tratar(e);
    } finally {
      if (acompanhamento.current === ctl) {
        acompanhamento.current = null;
        setEmAndamento(null);
      }
    }
  };

  const carregar = async () => {
    if (!schoolId) return;
    setCarregando(true);
    setErroCarga(null);
    try {
      const { config: c } = await nextFitApi.obter(schoolId);
      aplicar(c);
      // Uma rodada que já estava rodando (a tela foi recarregada no meio): retomar o acompanhamento.
      if (c.rodadaEmAndamento && !acompanhamento.current) {
        void acompanhar(
          schoolId,
          c.rodadaEmAndamento.id,
          c.rodadaEmAndamento.tipo === "preview" ? "previa" : "carga",
        );
      }
    } catch (e) {
      if (e instanceof ErroNextFitApi && e.vendorTrocado) {
        navigate({ to: "/integracoes", replace: true });
        return;
      }
      setErroCarga(e instanceof Error ? e.message : "Falha inesperada");
    } finally {
      setCarregando(false);
    }
  };

  useEffect(() => {
    acompanhamento.current?.abort();
    acompanhamento.current = null;
    setEmAndamento(null);
    setPrevia(null);
    setCatalogo(null);
    if (podeVer && schoolId) void carregar();
    return () => acompanhamento.current?.abort();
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

  const salvarCredencial = () =>
    executar("salvar", async (s) => {
      const r = await nextFitApi.salvarCredencial(s, {
        apiKey: apiKey.trim() || undefined,
        apiBaseUrl: apiBaseUrl.trim() || URL_PADRAO,
      });
      aplicar(r.config);
      toast.success("Credencial salva — agora teste a conexão");
    });

  const testar = () =>
    executar("testar", async (s) => {
      const r = await nextFitApi.testar(s);
      aplicar(r.config);
      if (r.resultado.ok) {
        toast.success(`Conexão ok — ${r.resultado.alunosVisiveis} cliente(s) ativo(s) visíveis`);
      } else {
        toast.error(r.resultado.erro);
      }
    });

  const buscarPlanos = () =>
    executar("planos", async (s) => {
      const r = await nextFitApi.listarPlanos(s);
      setCatalogo(r.planos);
      setBusca("");
      if (r.planos.length === 0) toast.error("A Next Fit não devolveu nenhum plano");
    });

  const salvarPlanos = () =>
    executar("salvarPlanos", async (s) => {
      const planos = [...selecao.entries()].map(([id, nome]) => ({ id, nome }));
      aplicar((await nextFitApi.salvarPlanos(s, planos)).config);
      setCatalogo(null);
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
      aplicar((await nextFitApi.salvarFiltroIdade(s, filtroIdadeAtivo, n)).config);
      setPrevia(null);
      toast.success("Filtro de idade salvo");
    });

  const disparar = (tipo: "previa" | "carga") =>
    executar(tipo, async (s) => {
      setConfirmarCarga(false);
      setPrevia(null);
      const r = await nextFitApi.sincronizar(s, tipo === "carga");
      aplicar(r.config);
      void acompanhar(s, r.resultado.rodadaId, tipo);
    });

  const alternarConciliacao = (ativa: boolean) =>
    executar("reconciliacao", async (s) => {
      aplicar((await nextFitApi.reconciliacao(s, ativa)).config);
    });

  const salvarLimite = () =>
    executar("limite", async (s) => {
      aplicar((await nextFitApi.salvarLimite(s, Number(limite))).config);
      toast.success("Limite salvo");
    });

  const retomar = () =>
    executar("retomar", async (s) => {
      aplicar((await nextFitApi.retomar(s)).config);
      toast.success("Integração retomada — a próxima rodada recalcula do zero");
    });

  // ── estado derivado ───────────────────────────────────────────────────────

  const c = config;
  const temChave = Boolean(c?.configurada);
  const conexaoOk = c?.conexaoOk === true;
  const temEscopo = (c?.planos.length ?? 0) > 0;
  const pausada = Boolean(c?.pausadaEm);
  const rodando = emAndamento != null;
  const pedeChave = !temChave || trocandoChave;
  const urlMudou = Boolean(c) && apiBaseUrl.trim().replace(/\/+$/, "") !== c!.apiBaseUrl;
  const podeSalvarCredencial = pedeChave ? apiKey.trim().length > 0 : urlMudou;

  const termo = semAcento(busca.trim());
  const catalogoVisivel = catalogo?.filter((p) => !termo || semAcento(p.nome).includes(termo));

  const passos: { rotulo: string; feito: boolean; ancora: string }[] = c
    ? [
        { rotulo: "Credencial testada", feito: conexaoOk, ancora: "nextfit-credencial" },
        { rotulo: "O que é natação", feito: temEscopo, ancora: "nextfit-escopo" },
        { rotulo: "Carga inicial", feito: c.alunosVinculados > 0, ancora: "nextfit-carga" },
        { rotulo: "Conciliação diária", feito: c.reconciliacaoAtiva, ancora: "nextfit-conciliacao" },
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
        name="Integração Next Fit"
        description="Conecte a academia ao sistema Next Fit que ela já usa"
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

      {!NEXTFIT_API_URL && (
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
            <strong>A API de integração não está configurada neste build.</strong>
          </div>
          <div style={{ ...textoAjuda, color: "#7F1D1D", marginTop: 6 }}>
            Defina <code>VITE_EVO_API_URL</code> com o endereço público da API (a mesma da EVO).
          </div>
        </div>
      )}

      {carregando && NEXTFIT_API_URL && (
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
                <br />A conciliação não roda até a retomada.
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
              gridTemplateColumns: autoGrid(150, 4, 10),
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
            id="nextfit-credencial"
            passo={1}
            titulo="Chave da API Next Fit"
            icone={<KeyRound size={16} />}
            selo={
              !temChave ? (
                <Selo tom="neutro">não configurada</Selo>
              ) : conexaoOk ? (
                <Selo tom="ok">
                  conexão ok
                  {c.alunosVisiveis != null && ` · ${c.alunosVisiveis} ativos visíveis`}
                </Selo>
              ) : c.conexaoOk === false ? (
                <Selo tom="erro">conexão recusada</Selo>
              ) : (
                <Selo tom="aviso">nunca testada</Selo>
              )
            }
          >
            <div style={{ ...textoAjuda, marginBottom: 12 }}>
              A academia gera a <strong>Api Key</strong> da API Pública no sistema Next Fit e a
              entrega à Azulia. A chave é de uma academia só — não há unidade a escolher.
            </div>

            {pedeChave ? (
              <Campo rotulo="Api Key" ajuda="Vai no cabeçalho X-Api-Key de cada consulta.">
                <input
                  style={inputStyle}
                  type="password"
                  autoComplete="off"
                  spellCheck={false}
                  value={apiKey}
                  onChange={(e) => setApiKey(e.target.value.trim())}
                  placeholder="cole a chave aqui"
                />
              </Campo>
            ) : (
              <Campo
                rotulo="Chave cadastrada"
                ajuda="A chave fica no cofre (vault.secrets). O banco guarda só o identificador do segredo e os quatro últimos caracteres."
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
                    overflowWrap: "anywhere",
                  }}
                >
                  ••••••••{c.chaveUltimos4 ?? ""} — desde{" "}
                  {c.chaveDesde ? new Date(c.chaveDesde).toLocaleDateString("pt-BR") : "—"}
                </div>
              </Campo>
            )}

            <Campo
              rotulo="Endereço da API"
              ajuda="O swagger da Next Fit não informa o endereço de produção: confirme com a Next Fit. Só endereços https de nextfit.com.br são aceitos — a chave nunca é enviada para outro lugar."
            >
              <input
                style={inputStyle}
                type="url"
                inputMode="url"
                autoComplete="off"
                spellCheck={false}
                value={apiBaseUrl}
                onChange={(e) => setApiBaseUrl(e.target.value)}
                placeholder={URL_PADRAO}
              />
            </Campo>

            <div style={{ display: "flex", gap: 10, flexWrap: "wrap", marginTop: 4 }}>
              <button
                onClick={salvarCredencial}
                disabled={ocupado != null || !podeSalvarCredencial}
                style={desabilitado(btnPrimario, ocupado != null || !podeSalvarCredencial)}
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
                    setApiKey("");
                  }}
                  style={btnFantasma}
                >
                  Cancelar
                </button>
              )}
            </div>

            <div style={{ ...textoAjuda, marginTop: 12 }}>
              <strong style={{ color: AZ.navy }}>O que "Testar conexão" devolve.</strong> Só o
              veredito e quantos clientes ativos a chave enxerga — nunca o corpo da resposta, que traz
              dados de aluno. A integração sempre fala com os dados reais da academia, e só lê — não
              altera nada na Next Fit.
            </div>
          </Cartao>

          {/* ────────────────────────────────────────── 2. O que é natação */}
          <Cartao
            id="nextfit-escopo"
            passo={2}
            titulo="O que é natação"
            icone={<Waves size={16} />}
            selo={
              temEscopo ? (
                <Selo tom="ok">{c.planos.length} plano(s)</Selo>
              ) : (
                <Selo tom="aviso">nenhum plano marcado</Selo>
              )
            }
          >
            {!conexaoOk ? (
              vazio("Teste a conexão primeiro", "O catálogo de planos vem da Next Fit desta academia.")
            ) : (
              <>
                <div style={{ ...textoAjuda, marginBottom: 10 }}>
                  Marque os <strong>planos</strong> da Next Fit que são natação. Entra na integração
                  quem tem contrato num desses planos. Marque também os planos que a academia não
                  vende mais (aparecem como <strong>inativo</strong>): eles ainda podem ser o contrato
                  de quem já é aluno. O resto da academia (musculação, lutas…) nunca chega à Azulia.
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
                    {c.planos.map((p) => (
                      <Selo key={p.id} tom="neutro">
                        {p.nome}
                      </Selo>
                    ))}
                    <button
                      onClick={buscarPlanos}
                      disabled={ocupado != null}
                      style={desabilitado(btnFantasma, ocupado != null)}
                    >
                      {ocupado === "planos"
                        ? "Buscando…"
                        : temEscopo
                          ? "Alterar seleção"
                          : "Buscar planos na Next Fit"}
                    </button>
                  </div>
                ) : (
                  <>
                    <div
                      style={{
                        display: "flex",
                        gap: 10,
                        flexWrap: "wrap",
                        alignItems: "center",
                        marginBottom: 10,
                      }}
                    >
                      <div style={{ position: "relative", flex: "1 1 min(280px, 100%)", minWidth: 0 }}>
                        <Search
                          size={14}
                          aria-hidden
                          style={{
                            position: "absolute",
                            left: 12,
                            top: "50%",
                            transform: "translateY(-50%)",
                            color: AZ.muted,
                          }}
                        />
                        <input
                          style={{ ...inputStyle, paddingLeft: 34 }}
                          type="search"
                          aria-label="Filtrar planos pelo nome"
                          value={busca}
                          onChange={(e) => setBusca(e.target.value)}
                          placeholder="Filtrar planos (ex.: natação)"
                        />
                      </div>
                      <span style={{ ...textoAjuda, whiteSpace: "nowrap" }} aria-live="polite">
                        {selecao.size} marcado(s) · {catalogoVisivel?.length ?? 0} de{" "}
                        {catalogo.length}
                      </span>
                    </div>

                    {catalogoVisivel && catalogoVisivel.length === 0 ? (
                      vazio("Nenhum plano com esse nome", "Limpe o filtro para ver todos.")
                    ) : (
                      <div
                        style={{
                          display: "grid",
                          gridTemplateColumns: autoGrid(240, 3, 8),
                          gap: 8,
                          marginBottom: 10,
                        }}
                      >
                        {catalogoVisivel?.map((p) => {
                          const marcado = selecao.has(p.id);
                          return (
                            <label
                              key={p.id}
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
                                  if (marcado) n.delete(p.id);
                                  else n.set(p.id, p.nome);
                                  setSelecao(n);
                                }}
                              />
                              <span style={{ minWidth: 0, flex: 1, overflowWrap: "anywhere" }}>
                                {p.nome}
                              </span>
                              {p.inativo && <Selo tom="neutro">inativo</Selo>}
                            </label>
                          );
                        })}
                      </div>
                    )}
                    <div style={{ display: "flex", gap: 10, flexWrap: "wrap" }}>
                      <button
                        onClick={salvarPlanos}
                        disabled={ocupado != null}
                        style={desabilitado(btnPrimario, ocupado != null)}
                      >
                        {ocupado === "salvarPlanos" ? "Salvando…" : "Salvar seleção"}
                      </button>
                      <button
                        onClick={() => {
                          setCatalogo(null);
                          setSelecao(new Map(c.planos.map((p) => [p.id, p.nome])));
                        }}
                        style={btnFantasma}
                      >
                        Cancelar
                      </button>
                    </div>
                    {selecao.size === 0 && temEscopo && (
                      <div style={{ ...textoAjuda, color: "#92400E", marginTop: 8 }}>
                        Salvar sem nenhum plano marcado desliga a conciliação diária.
                      </div>
                    )}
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
                      aria-label="Idade máxima"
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
            id="nextfit-carga"
            passo={3}
            titulo="Carga inicial"
            icone={<Download size={16} />}
            selo={
              rodando ? (
                <Selo tom="neutro">rodando</Selo>
              ) : c.alunosVinculados > 0 ? (
                <Selo tom="ok">{c.alunosVinculados} aluno(s) vinculados à Next Fit</Selo>
              ) : (
                <Selo tom="neutro">ainda não feita</Selo>
              )
            }
          >
            {!conexaoOk || !temEscopo ? (
              vazio(
                !conexaoOk ? "Teste a conexão primeiro" : "Marque o que é natação primeiro",
                "A prévia lê os alunos da Next Fit com contrato nos planos marcados.",
              )
            ) : (
              <>
                <div style={{ ...textoAjuda, marginBottom: 10 }}>
                  A prévia mostra o que aconteceria, sem escrever nada. Hoje a escola tem{" "}
                  <strong>{c.alunosNaAzulia}</strong> aluno(s) ativo(s) na Azulia. Alunos novos
                  entram na turma de espera, com o responsável como "não informado" (a Next Fit não é
                  consultada sobre ele), e os gestores recebem o aviso de alocação. A rodada continua
                  na API mesmo se esta tela for fechada.
                </div>

                <div style={{ display: "flex", gap: 10, flexWrap: "wrap" }}>
                  <button
                    onClick={() => disparar("previa")}
                    disabled={ocupado != null || rodando}
                    style={desabilitado(btnPrimario, ocupado != null || rodando)}
                  >
                    {emAndamento?.tipo === "previa"
                      ? "Montando prévia…"
                      : previa
                        ? "Refazer prévia"
                        : "Ver prévia"}
                  </button>
                  {previa?.plano && (
                    <button
                      onClick={() => setConfirmarCarga(true)}
                      disabled={ocupado != null || rodando}
                      style={desabilitado(
                        { ...btnPrimario, background: "#16A34A" },
                        ocupado != null || rodando,
                      )}
                    >
                      Aplicar carga
                    </button>
                  )}
                </div>

                {rodando && (
                  <div
                    role="status"
                    style={{
                      display: "flex",
                      gap: 8,
                      alignItems: "center",
                      marginTop: 12,
                      padding: "10px 12px",
                      borderRadius: 10,
                      background: "#F8FAFF",
                      border: `0.5px solid ${AZ.border}`,
                      fontFamily: AZ.FONT_UI,
                      fontSize: 12.5,
                      color: AZ.navy,
                      minWidth: 0,
                    }}
                  >
                    <Loader2 size={14} className="animate-spin" style={{ flex: "0 0 auto" }} />
                    <span style={{ minWidth: 0 }}>
                      {emAndamento?.tipo === "carga" ? "Aplicando a carga" : "Montando a prévia"}
                      {emAndamento?.progresso ? ` — ${emAndamento.progresso}` : "…"}
                    </span>
                  </div>
                )}

                {previa?.plano && !rodando && (
                  <div style={{ marginTop: 14, minWidth: 0 }}>
                    <div style={{ ...textoAjuda, marginBottom: 4 }}>
                      {previa.plano.listed} aluno(s) de natação na Next Fit · {previa.requisicoes}{" "}
                      requisição(ões)
                      {previa.plano.linksToFix > 0 &&
                        ` · ${previa.plano.linksToFix} aluno(s) já existentes vão ganhar vínculo com a Next Fit`}
                    </div>
                    <PactoReconcilePreview
                      plan={previa.plano}
                      noChangeGroupName={new Map()}
                      openBucket={balde}
                      setOpenBucket={setBalde}
                      idLabel="ID Next Fit"
                      ausenteLabel="sem contrato de natação na Next Fit"
                      motivosExtras={{ identificador_repetido: "↷ ID repetido na Azulia" }}
                    />
                  </div>
                )}
              </>
            )}
          </Cartao>

          {/* ──────────────────────────────────────── 4. Conciliação diária */}
          <Cartao
            id="nextfit-conciliacao"
            passo={4}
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
              rotulo="Conciliar com a Next Fit toda madrugada"
              bloqueado={ocupado != null || !conexaoOk || !temEscopo}
              motivoBloqueio={
                !conexaoOk ? "Teste a conexão primeiro." : "Marque o que é natação primeiro."
              }
              explicacao={
                <>
                  Toda madrugada a base inteira é conferida: aluno novo entra na turma de espera,
                  contrato de natação cancelado ou encerrado vira aluno inativo. Contrato suspenso
                  (trancamento) ou agendado não desativa ninguém; bloqueado, sim. A conciliação nunca
                  reativa aluno nem desativa adulto.
                </>
              }
              onChange={alternarConciliacao}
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
              Última conciliação: <strong>{dataHora(c.ultimaConciliacao)}</strong>
            </div>

            {c.rodadas.length === 0 ? (
              vazio("Nenhuma rodada ainda", "As prévias, a carga e as rodadas diárias aparecem aqui.")
            ) : (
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
                            {r.status === "running"
                              ? "rodando"
                              : r.aplicada
                                ? r.status
                                : `${r.status} · não aplicada`}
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

            <button
              onClick={() => void carregar()}
              disabled={ocupado != null}
              style={desabilitado({ ...btnFantasma, marginTop: 10 }, ocupado != null)}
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
                        `${previa.plano.linksToFix} aluno(s) existentes ganham vínculo com a Next Fit. `}
                      A Next Fit é consultada de novo na hora de aplicar — se algo mudou desde a
                      prévia, vale o que a Next Fit disser agora.
                    </>
                  )}
                </DialogDescription>
              </DialogHeader>
              <DialogFooter style={{ gap: 8, flexWrap: "wrap" }}>
                <button onClick={() => setConfirmarCarga(false)} style={btnFantasma}>
                  Cancelar
                </button>
                <button
                  onClick={() => disparar("carga")}
                  style={{ ...btnPrimario, background: "#16A34A" }}
                >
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
