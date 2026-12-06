import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import {
  KeyRound,
  Webhook,
  Ticket,
  RefreshCw,
  PauseCircle,
  Copy,
  AlertTriangle,
  ArrowLeft,
  Download,
  ListChecks,
  Filter,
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
import { supabase } from "@/lib/supabase";
import { useRole, isAzuliaAdmin } from "@/lib/role-context";
import { CARD_PAD } from "@/lib/responsive";
import { retomarIntegracao } from "@/lib/integracoes.functions";
import {
  getConfigPacto,
  salvarCredencialPacto,
  testarConexaoPacto,
  descobrirUnidadesPacto,
  gerarWebhookToken,
  revogarWebhookToken,
  setReconciliacao,
  setPresencaAutomatica,
  listarModalidadesPacto,
  salvarModalidadesSelecionadas,
  salvarFiltroIdadePacto,
  type ConfigPacto,
  type ModalidadePacto,
  type UnidadePacto,
} from "@/lib/pacto-credencial.functions";
import {
  buscarAlunosPacto,
  contarAlunosPactoPorModalidade,
  registrarCargaInicialPacto,
} from "@/lib/pacto-carga-inicial.functions";
import {
  reconcilePactoImport,
  type PactoImportRow,
  type ReconcilePlan,
} from "@/lib/students-bulk.functions";

export const Route = createFileRoute("/_app/integracao-pacto")({
  head: () => ({ meta: [{ title: "Integração Pacto — Azulia OS" }] }),
  component: IntegracaoPactoPage,
});

// Sem item na barra lateral, como /integracoes: o acesso é pelo cartão do
// Núcleo do Reino. Quatro dos cinco papéis nunca veriam esta tela.

const cardStyle: React.CSSProperties = {
  background: AZ.card,
  borderRadius: 12,
  padding: CARD_PAD,
  boxShadow: "0 2px 12px rgba(27,114,232,0.06)",
  border: `0.5px solid ${AZ.border}`,
  marginBottom: 16,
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

function Selo({
  tom,
  children,
}: {
  tom: "ok" | "neutro" | "aviso" | "erro";
  children: React.ReactNode;
}) {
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
  titulo,
  icone,
  selo,
  children,
}: {
  titulo: string;
  icone: React.ReactNode;
  selo?: React.ReactNode;
  children: React.ReactNode;
}) {
  return (
    <div style={cardStyle}>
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
          {titulo}
        </h2>
        {selo && <span style={{ marginLeft: "auto" }}>{selo}</span>}
      </div>
      {children}
    </div>
  );
}

function Campo({
  rotulo,
  ajuda,
  children,
}: {
  rotulo: string;
  ajuda?: string;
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
        <span
          style={{
            display: "block",
            fontSize: 11.5,
            color: AZ.muted,
            marginTop: 4,
            fontFamily: AZ.FONT_UI,
            lineHeight: 1.45,
          }}
        >
          {ajuda}
        </span>
      )}
    </label>
  );
}

const dataHora = (iso: string | null) =>
  iso ? new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" }) : "—";

const ROTULO_STATUS_EVENTO: Record<
  string,
  { texto: string; tom: "ok" | "neutro" | "aviso" | "erro" }
> = {
  processed: { texto: "processado", tom: "ok" },
  duplicate: { texto: "duplicado", tom: "neutro" },
  ignored: { texto: "ignorado", tom: "aviso" },
  error: { texto: "erro", tom: "erro" },
};

function IntegracaoPactoPage() {
  const navigate = useNavigate();
  const { role, schoolId, loading } = useRole();
  const podeVer = isAzuliaAdmin(role);

  const [config, setConfig] = useState<ConfigPacto | null>(null);
  const [carregando, setCarregando] = useState(true);
  const [ocupado, setOcupado] = useState<string | null>(null);

  // Formulário da credencial
  const [empresaId, setEmpresaId] = useState("");
  const [baseUrl, setBaseUrl] = useState("https://apigw.pactosolucoes.com.br");
  const [secret, setSecret] = useState("");
  const [trocandoChave, setTrocandoChave] = useState(false);

  // Unidades da Pacto (`unidadesEmpresa` de `/psec/validateToken`) para a chave
  // atual. Fica vazio até "Descobrir unidades" ser clicado — até lá o campo do
  // empresaId continua sendo um número livre (fallback para quem já sabe o
  // código, ou se a descoberta falhar).
  const [unidadesDisponiveis, setUnidadesDisponiveis] = useState<UnidadePacto[]>([]);

  // A URL do webhook existe em claro só nesta variável, e só até a próxima
  // navegação. Ela nunca é gravada nem relida (cena 04).
  const [urlRecemGerada, setUrlRecemGerada] = useState<string | null>(null);

  // Modalidades — o catálogo vem sempre fresco da Pacto (não fica em cache no
  // banco); só a escolha do admin é persistida. `selecaoModalidades` começa a
  // partir do que já está salvo (`c.modalidadesSelecionadas`), mesmo antes do
  // catálogo ser carregado — assim o admin vê o que já escolheu sem precisar
  // buscar de novo.
  const [modalidadesDisponiveis, setModalidadesDisponiveis] = useState<ModalidadePacto[]>([]);
  const [selecaoModalidades, setSelecaoModalidades] = useState<Set<string>>(new Set());

  // Quantos alunos a Pacto mostra dentro das modalidades salvas. Fica `null`
  // até a próxima vez que "Salvar seleção" for clicado — não é recalculado
  // sozinho (a chamada percorre turma por turma na Pacto, não é de graça).
  const [alunosVisiveisModalidade, setAlunosVisiveisModalidade] = useState<number | null>(null);

  // Filtro de idade (2026-08-25) — teto opcional por academia. `idadeMaximaTexto`
  // é texto livre (o campo aceita vazio enquanto o admin digita) e só vira
  // número na hora de salvar.
  const [filtroIdadeAtivo, setFiltroIdadeAtivo] = useState(false);
  const [idadeMaximaTexto, setIdadeMaximaTexto] = useState("");

  // Cena 06 — carga inicial via API. `pactoRows` fica em memória entre o dry-run
  // e a confirmação para não bater na Pacto duas vezes (evita drift entre o que
  // o admin viu na prévia e o que é de fato gravado).
  const [pactoRows, setPactoRows] = useState<PactoImportRow[]>([]);
  const [pactoPlan, setPactoPlan] = useState<ReconcilePlan | null>(null);
  const [noChangeGroupName, setNoChangeGroupName] = useState<Map<string, string>>(new Map());
  const [openBucket, setOpenBucket] = useState<PactoPreviewBucket>("create");
  const [modalCargaAberto, setModalCargaAberto] = useState(false);

  useEffect(() => {
    if (!loading && !podeVer) navigate({ to: "/reino-central", replace: true });
  }, [loading, podeVer, navigate]);

  const tokenDeSessao = async () => {
    const { data: sess } = await supabase.auth.getSession();
    return sess.session?.access_token ?? "";
  };

  const aplicar = (c: ConfigPacto) => {
    setConfig(c);
    setEmpresaId(c.empresaId != null ? String(c.empresaId) : "");
    setBaseUrl(c.apiBaseUrl);
    setSecret("");
    setTrocandoChave(false);
    setUnidadesDisponiveis([]);
    setSelecaoModalidades(new Set(c.modalidadesSelecionadas));
    setFiltroIdadeAtivo(c.filtroIdadeAtivo);
    setIdadeMaximaTexto(c.filtroIdadeMaxima != null ? String(c.filtroIdadeMaxima) : "");
  };

  const carregar = async () => {
    if (!schoolId) return;
    setCarregando(true);
    setAlunosVisiveisModalidade(null);
    const at = await tokenDeSessao();
    const res = await getConfigPacto({ data: { accessToken: at, school_id: schoolId } });
    setCarregando(false);
    if (!res.ok) {
      // A escola selecionada não tem a Pacto como sistema escolhido (ou foi
      // trocada no seletor global depois que esta tela já estava aberta) —
      // quem decide o sistema é /integracoes, não esta tela.
      if (res.error === "VENDOR_MISMATCH") {
        setConfig(null);
        navigate({ to: "/integracoes", replace: true });
        return;
      }
      toast.error(res.error);
      return;
    }
    aplicar(res.config);
  };

  useEffect(() => {
    if (podeVer && schoolId) void carregar();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [podeVer, schoolId]);

  if (loading || !podeVer) return null;

  const comOcupado = async (chave: string, fn: () => Promise<void>) => {
    if (ocupado) return;
    setOcupado(chave);
    try {
      await fn();
    } finally {
      setOcupado(null);
    }
  };

  // A escola pode ter sido trocada no seletor global entre o clique e a
  // resposta do servidor. Se ela não usa mais a Pacto, some desta tela em vez
  // de reclamar de um erro que o admin não vai entender.
  const falhaOuRedireciona = (error: string): boolean => {
    if (error === "VENDOR_MISMATCH") {
      setConfig(null);
      navigate({ to: "/integracoes", replace: true });
      return true;
    }
    toast.error(error);
    return false;
  };

  const salvar = () =>
    comOcupado("salvar", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await salvarCredencialPacto({
        data: {
          accessToken: at,
          school_id: schoolId,
          empresa_id: empresaId,
          api_base_url: baseUrl,
          secret,
        },
      });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      aplicar(res.config);
      toast.success("Credencial salva");
    });

  // Descobre as unidades que a chave enxerga (`unidadesEmpresa` de
  // `/psec/validateToken`), pra não pedir que o admin digite o empresaId às
  // cegas. Usa a chave sendo digitada agora, se houver; senão a que já está
  // no cofre (troca só de unidade).
  const descobrirUnidades = () =>
    comOcupado("descobrirUnidades", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await descobrirUnidadesPacto({
        data: {
          accessToken: at,
          school_id: schoolId,
          secret: secret.trim(),
          api_base_url: baseUrl,
        },
      });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      setUnidadesDisponiveis(res.unidades);
      toast.success(`${res.unidades.length} unidade(s) encontrada(s)`);
    });

  const testar = () =>
    comOcupado("testar", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await testarConexaoPacto({ data: { accessToken: at, school_id: schoolId } });
      if (!res.ok) {
        if (!falhaOuRedireciona(res.error)) await carregar();
        return;
      }
      toast.success(`Conexão ok — ${res.alunosVisiveis} aluno(s) visíveis na Pacto`);
      await carregar();
    });

  const gerarUrl = (rotacionar: boolean) =>
    comOcupado("webhook", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await gerarWebhookToken({
        data: { accessToken: at, school_id: schoolId, rotacionar },
      });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      setUrlRecemGerada(res.url);
      aplicar(res.config);
    });

  const revogar = () =>
    comOcupado("revogar", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await revogarWebhookToken({ data: { accessToken: at, school_id: schoolId } });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      setUrlRecemGerada(null);
      aplicar(res.config);
      toast.success("Webhook revogado");
    });

  const alternarReconciliacao = (ativa: boolean) =>
    comOcupado("reconciliacao", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await setReconciliacao({
        data: { accessToken: at, school_id: schoolId, ativa },
      });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      aplicar(res.config);
    });

  const alternarPresencaAutomatica = (ativa: boolean) =>
    comOcupado("presencaAutomatica", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await setPresencaAutomatica({
        data: { accessToken: at, school_id: schoolId, ativa },
      });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      aplicar(res.config);
      toast.success(ativa ? "Presença automática ligada" : "Presença automática desligada");
    });

  const carregarModalidades = () =>
    comOcupado("modalidadesListar", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await listarModalidadesPacto({ data: { accessToken: at, school_id: schoolId } });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      setModalidadesDisponiveis(res.modalidades);
      if (res.modalidades.length === 0) {
        toast.error("A Pacto não devolveu nenhuma modalidade para esta unidade");
      }
    });

  const alternarModalidade = (nome: string) => {
    setSelecaoModalidades((atual) => {
      const proxima = new Set(atual);
      if (proxima.has(nome)) proxima.delete(nome);
      else proxima.add(nome);
      return proxima;
    });
  };

  const salvarModalidades = () =>
    comOcupado("modalidadesSalvar", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await salvarModalidadesSelecionadas({
        data: {
          accessToken: at,
          school_id: schoolId,
          modalidades: [...selecaoModalidades],
        },
      });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      aplicar(res.config);
      toast.success("Seleção de modalidades salva");

      if (res.config.modalidadesSelecionadas.length === 0) {
        setAlunosVisiveisModalidade(null);
        return;
      }
      const contagem = await contarAlunosPactoPorModalidade({
        data: { accessToken: at, school_id: schoolId },
      });
      setAlunosVisiveisModalidade(contagem.ok ? contagem.quantidade : null);
    });

  // Filtro de idade (2026-08-25) — teto opcional por academia. Afeta só
  // matrícula NOVA (`reconcilePactoImport`/reconciliação diária); nunca
  // desativa quem já existe no Azulia.
  const salvarFiltroIdade = (ativo: boolean, idadeTexto: string) =>
    comOcupado("filtroIdade", async () => {
      if (!schoolId) return;
      if (ativo && idadeTexto.trim() === "") {
        toast.error("Informe a idade máxima para ativar o filtro");
        return;
      }
      const at = await tokenDeSessao();
      const res = await salvarFiltroIdadePacto({
        data: {
          accessToken: at,
          school_id: schoolId,
          ativo,
          idadeMaxima: ativo ? Number(idadeTexto) : null,
        },
      });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }
      aplicar(res.config);
      toast.success(ativo ? "Filtro de idade ativado" : "Filtro de idade desativado");
    });

  const retomar = () =>
    comOcupado("retomar", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await retomarIntegracao({ data: { accessToken: at, school_id: schoolId } });
      if (!res.ok) {
        toast.error(res.error);
        return;
      }
      toast.success("Integração retomada");
      await carregar();
    });

  // Cena 06 — busca na Pacto, monta o plano (dry-run) e abre a prévia. Reusa o
  // mesmo `reconcilePactoImport` do importador de planilha: só a origem das
  // `rows` muda.
  const trazerDaPacto = () =>
    comOcupado("cargaBuscar", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const busca = await buscarAlunosPacto({ data: { accessToken: at, school_id: schoolId } });
      if (!busca.ok) {
        falhaOuRedireciona(busca.error);
        return;
      }
      if (busca.rows.length === 0) {
        toast.success("Nenhum aluno encontrado na Pacto para esta unidade");
        return;
      }
      const plano = await reconcilePactoImport({
        data: {
          accessToken: at,
          school_id: schoolId,
          rows: busca.rows,
          apply: false,
          variant: "child",
          skipAudienceGate: true,
        },
      });
      if (!plano.ok) {
        falhaOuRedireciona(plano.error);
        return;
      }
      setPactoRows(busca.rows);
      setPactoPlan(plano.plan);

      // Turma atual de quem já existe ("sem mudança"), pro admin ver na prévia.
      const extList = plano.plan.noChange.map((n) => String(n.matricula));
      if (extList.length > 0) {
        const { data: stuData } = await supabase
          .from("students")
          .select("external_id, enrollments(status, class_groups(name))")
          .eq("school_id", schoolId)
          .in("external_id", extList);
        type LinhaTurmaAtual = {
          external_id: string | null;
          enrollments: Array<{
            status: string | null;
            class_groups: { name: string | null } | Array<{ name: string | null }> | null;
          }> | null;
        };
        const mapa = new Map<string, string>();
        for (const s of (stuData ?? []) as unknown as LinhaTurmaAtual[]) {
          const ativa = (s.enrollments ?? []).find((e) => e.status === "active");
          const grupo = ativa?.class_groups;
          const nome = Array.isArray(grupo) ? grupo[0]?.name : grupo?.name;
          if (s.external_id) mapa.set(String(s.external_id), nome ?? "—");
        }
        setNoChangeGroupName(mapa);
      } else {
        setNoChangeGroupName(new Map());
      }

      setOpenBucket(
        plano.plan.toCreate.length > 0
          ? "create"
          : plano.plan.toDeactivate.length > 0
            ? "deactivate"
            : "nochange",
      );
      setModalCargaAberto(true);
    });

  // Confirma com os MESMOS `rows` já buscados — não bate na Pacto de novo, pra
  // não abrir espaço entre o que o admin viu na prévia e o que é gravado.
  const confirmarCargaInicial = () =>
    comOcupado("cargaAplicar", async () => {
      if (!schoolId) return;
      const at = await tokenDeSessao();
      const res = await reconcilePactoImport({
        data: {
          accessToken: at,
          school_id: schoolId,
          rows: pactoRows,
          apply: true,
          variant: "child",
          skipAudienceGate: true,
        },
      });
      if (!res.ok) {
        falhaOuRedireciona(res.error);
        return;
      }

      const registro = await registrarCargaInicialPacto({
        data: {
          accessToken: at,
          school_id: schoolId,
          listed_count: pactoRows.length,
          plan: res.plan,
          applied: true,
          errors: res.errors,
        },
      }).catch((e) => ({ ok: false as const, error: String(e) }));
      if (!registro.ok) {
        console.error("[integracao-pacto] registrar carga inicial:", registro.error);
      }

      toast.success(
        `Pacto: ${res.plan.toCreate.length} novo(s) · ${res.plan.toDeactivate.length} desativado(s) · ` +
          `${res.plan.toIgnore.length} ignorado(s)`,
      );
      if (res.errors.length > 0) {
        toast.error(`${res.errors.length} erro(s) durante a importação — veja o console`);
        console.warn("[integracao-pacto] erros da carga inicial:", res.errors);
      }

      setModalCargaAberto(false);
      setPactoPlan(null);
      setPactoRows([]);
      await carregar();
    });

  const copiar = async (texto: string) => {
    try {
      await navigator.clipboard.writeText(texto);
      toast.success("URL copiada");
    } catch {
      toast.error("Não foi possível copiar — selecione o texto e copie à mão");
    }
  };

  const c = config;
  const pausada = Boolean(c?.pausadaEm);
  const temChave = Boolean(c?.chaveUltimos4);
  const conexaoOk = c?.conexaoOk === true;
  const temToken = Boolean(c?.tokenPrefixo);

  return (
    <AppShell>
      <PageHeaderBanner
        name="Integração Pacto"
        description="Conecte a academia ao sistema que ela já usa"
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

      {carregando && (
        <div style={{ ...cardStyle, fontFamily: AZ.FONT_UI, fontSize: 13, color: AZ.muted }}>
          Carregando…
        </div>
      )}

      {!carregando && c && (
        <>
          {/*
            Cena 07 — a trava B agiu sozinha. Nenhum aluno foi alterado e não
            existe, aqui nem em lugar nenhum, um "aplicar mesmo assim": o plano
            da rodada fica em pacto_sync_runs, para quem for apurar.
          */}
          {pausada && (
            <div
              style={{
                ...cardStyle,
                background: "#FFFBEB",
                border: "1px solid #FCD34D",
              }}
            >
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
                style={{
                  fontFamily: AZ.FONT_UI,
                  fontSize: 13,
                  color: "#78350F",
                  lineHeight: 1.6,
                }}
              >
                Pausada em <strong>{dataHora(c.pausadaEm)}</strong>, pela própria rotina noturna.
                <br />
                Motivo:{" "}
                <strong>
                  {c.pausadaPorque ?? "a sincronização sairia muito do padrão da academia"}
                </strong>
                .
                <br />A reconciliação diária não roda e o webhook fica em espera — os eventos que
                chegarem continuam sendo gravados e entram assim que a integração for retomada.
              </div>
              <div style={{ marginTop: 12 }}>
                <button
                  onClick={retomar}
                  disabled={ocupado === "retomar"}
                  style={{ ...btnPrimario, background: "#FAA819", color: "#4A2C00" }}
                >
                  {ocupado === "retomar" ? "Retomando…" : "Retomar integração"}
                </button>
                <div style={{ fontSize: 12, color: "#92400E", marginTop: 6 }}>
                  Só depois de conferir com a academia.
                </div>
              </div>
            </div>
          )}

          {/* ---------------------------------------------------- Cena 02/03 */}
          <Cartao
            titulo="Credencial da Pacto"
            icone={<KeyRound size={16} />}
            selo={
              !temChave ? (
                <Selo tom="neutro">não configurada</Selo>
              ) : conexaoOk ? (
                <Selo tom="ok">
                  conexão ok{c.alunosVisiveis != null && ` · ${c.alunosVisiveis} alunos visíveis`}
                </Selo>
              ) : c.conexaoOk === false ? (
                <Selo tom="erro">conexão recusada</Selo>
              ) : (
                <Selo tom="aviso">nunca testada</Selo>
              )
            }
          >
            <div style={{ display: "flex", flexWrap: "wrap", gap: 12 }}>
              <div style={{ flex: "1 1 min(220px, 100%)", minWidth: 0 }}>
                <Campo
                  rotulo="Código da unidade (empresaId)"
                  ajuda={
                    unidadesDisponiveis.length > 0
                      ? "Lista trazida da própria Pacto para esta chave."
                      : 'ex.: 1 — ou cole a Secret Key abaixo e clique em "Descobrir unidades".'
                  }
                >
                  {unidadesDisponiveis.length > 0 ? (
                    <select
                      style={inputStyle}
                      value={empresaId}
                      onChange={(e) => setEmpresaId(e.target.value)}
                    >
                      <option value="">selecione a unidade</option>
                      {unidadesDisponiveis.map((u) => (
                        <option key={u.id} value={u.id}>
                          {u.nome} (#{u.id})
                        </option>
                      ))}
                    </select>
                  ) : (
                    <input
                      style={inputStyle}
                      inputMode="numeric"
                      value={empresaId}
                      onChange={(e) => setEmpresaId(e.target.value.replace(/\D/g, ""))}
                      placeholder="1"
                    />
                  )}
                </Campo>
                {unidadesDisponiveis.length > 0 && (
                  <button
                    onClick={() => setUnidadesDisponiveis([])}
                    style={{
                      background: "none",
                      border: "none",
                      padding: 0,
                      marginTop: 4,
                      fontSize: 12,
                      color: AZ.muted,
                      textDecoration: "underline",
                      cursor: "pointer",
                      fontFamily: AZ.FONT_UI,
                    }}
                  >
                    digitar o código manualmente
                  </button>
                )}
              </div>
              <div style={{ flex: "1 1 min(280px, 100%)", minWidth: 0 }}>
                <Campo
                  rotulo="Base da API"
                  ajuda="Autenticação: Bearer — definida pelo conector da Pacto, não é escolha do admin."
                >
                  <input
                    style={inputStyle}
                    value={baseUrl}
                    onChange={(e) => setBaseUrl(e.target.value.trim())}
                  />
                </Campo>
              </div>
            </div>

            {temChave && !trocandoChave ? (
              <Campo
                rotulo="Secret Key"
                ajuda="Gravada no cofre (vault.secrets). O banco de aplicação guarda só o identificador do segredo e os quatro últimos dígitos."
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
                  Chave cadastrada ••••••••{c.chaveUltimos4} — desde{" "}
                  {c.chaveDesde ? new Date(c.chaveDesde).toLocaleDateString("pt-BR") : "—"}
                </div>
              </Campo>
            ) : (
              <Campo
                rotulo="Secret Key"
                ajuda="Painel Pacto → Configurações → Integrações → ADM → API Sistema Pacto. A chave é gravada no cofre e nunca mais volta para esta tela."
              >
                <input
                  style={inputStyle}
                  type="password"
                  autoComplete="off"
                  value={secret}
                  onChange={(e) => setSecret(e.target.value)}
                  placeholder="cole aqui a chave gerada no painel Pacto"
                />
              </Campo>
            )}

            <div style={{ display: "flex", gap: 10, flexWrap: "wrap", marginTop: 4 }}>
              <button
                onClick={descobrirUnidades}
                disabled={ocupado != null || (!temChave && !secret.trim())}
                style={{
                  ...btnFantasma,
                  opacity: ocupado != null || (!temChave && !secret.trim()) ? 0.6 : 1,
                }}
              >
                {ocupado === "descobrirUnidades" ? "Descobrindo…" : "Descobrir unidades"}
              </button>
              <button
                onClick={salvar}
                disabled={ocupado != null || (!temChave && !secret.trim()) || !empresaId}
                style={{
                  ...btnPrimario,
                  background:
                    ocupado != null || (!temChave && !secret.trim()) || !empresaId
                      ? "#CBD5E1"
                      : AZ.blue,
                }}
              >
                {ocupado === "salvar" ? "Salvando…" : "Salvar credencial"}
              </button>
              <button
                onClick={testar}
                disabled={ocupado != null || !temChave}
                style={{ ...btnFantasma, opacity: !temChave ? 0.6 : 1 }}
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

            <div
              style={{
                marginTop: 12,
                fontSize: 12,
                color: AZ.muted,
                fontFamily: AZ.FONT_UI,
                lineHeight: 1.5,
              }}
            >
              <strong style={{ color: AZ.navy }}>O que "Testar conexão" devolve.</strong> Apenas o
              veredito e quantos alunos a chave enxerga nesta unidade. Nunca o corpo da resposta da
              Pacto — ele poderia ecoar dados de aluno ou o próprio cabeçalho de autenticação para
              dentro do navegador.
            </div>
          </Cartao>

          {/* ------------------------------------------------- Cena 04/05 */}
          <Cartao
            titulo="Webhook de cadastro"
            icone={<Webhook size={16} />}
            selo={
              c.webhookAtivo && temToken ? (
                <Selo tom="ok">ativo</Selo>
              ) : (
                <Selo tom="neutro">desligado</Selo>
              )
            }
          >
            {!temChave || !conexaoOk ? (
              <div
                style={{
                  background: "#F8FAFF",
                  border: `2px dashed ${AZ.border}`,
                  borderRadius: 12,
                  padding: "24px 18px",
                  textAlign: "center",
                  fontFamily: AZ.FONT_UI,
                }}
              >
                <div style={{ fontSize: 13.5, fontWeight: 600, color: AZ.navy }}>
                  {temChave ? "Teste a conexão primeiro" : "Cadastre a credencial primeiro"}
                </div>
                <div style={{ fontSize: 12, color: AZ.muted, marginTop: 4 }}>
                  A URL do webhook só é gerada depois que a conexão for testada com sucesso.
                </div>
              </div>
            ) : (
              <>
                {/* A URL em claro vive só neste render. Recarregou, sumiu. */}
                {urlRecemGerada && (
                  <div
                    style={{
                      background: "#F0FDF4",
                      border: "1px solid #BBF7D0",
                      borderRadius: 10,
                      padding: "13px 15px",
                      marginBottom: 14,
                    }}
                  >
                    <div
                      style={{
                        fontSize: 11,
                        fontWeight: 700,
                        color: "#166534",
                        textTransform: "uppercase",
                        letterSpacing: 0.5,
                        marginBottom: 7,
                        fontFamily: AZ.FONT_UI,
                      }}
                    >
                      ✓ URL gerada — copie agora
                    </div>
                    <div
                      style={{ display: "flex", gap: 8, flexWrap: "wrap", alignItems: "stretch" }}
                    >
                      <div
                        style={{
                          flex: "999 1 min(320px, 100%)",
                          minWidth: 0,
                          background: "#FFFFFF",
                          border: "1px solid #BBF7D0",
                          borderRadius: 8,
                          padding: "9px 11px",
                          fontFamily: "ui-monospace, monospace",
                          fontSize: 11.5,
                          color: "#14532D",
                          overflowWrap: "anywhere",
                        }}
                      >
                        {urlRecemGerada}
                      </div>
                      <button
                        onClick={() => copiar(urlRecemGerada)}
                        style={{
                          ...btnPrimario,
                          display: "inline-flex",
                          alignItems: "center",
                          gap: 6,
                        }}
                      >
                        <Copy size={14} /> Copiar
                      </button>
                    </div>
                    <div
                      style={{
                        fontSize: 11.5,
                        color: "#92400E",
                        background: "#FFFBEB",
                        border: "1px solid #FDE68A",
                        borderRadius: 7,
                        padding: "8px 10px",
                        marginTop: 9,
                        fontFamily: AZ.FONT_UI,
                        lineHeight: 1.5,
                      }}
                    >
                      <strong>Esta URL não será exibida de novo.</strong> Cole no painel da Pacto
                      agora: Configurações → Integrações → Webhooks → evento “Cadastro realizado”.
                      Guardamos apenas <code>sha256(token)</code> — nem o suporte da Azulia consegue
                      recuperá-la depois. O token identifica esta academia; nenhum outro dado do
                      corpo do evento é usado para decidir de quem é o aluno.
                    </div>
                  </div>
                )}

                {temToken ? (
                  <>
                    <div
                      style={{
                        display: "flex",
                        flexWrap: "wrap",
                        gap: 16,
                        fontFamily: AZ.FONT_UI,
                        fontSize: 13,
                        color: AZ.muted,
                        marginBottom: 12,
                      }}
                    >
                      <div style={{ minWidth: 0 }}>
                        <div style={{ fontSize: 11.5, color: AZ.muted }}>Endereço</div>
                        <div
                          style={{
                            fontFamily: "ui-monospace, monospace",
                            fontSize: 12,
                            color: AZ.navy,
                            overflowWrap: "anywhere",
                          }}
                        >
                          …/pacto-webhook/{c.tokenPrefixo}••••
                        </div>
                      </div>
                      <div>
                        <div style={{ fontSize: 11.5 }}>Criada em</div>
                        <div style={{ color: AZ.navy }}>{dataHora(c.tokenCriadoEm)}</div>
                      </div>
                      <div>
                        <div style={{ fontSize: 11.5 }}>Último evento</div>
                        <div style={{ color: AZ.navy }}>
                          {dataHora(c.eventos[0]?.received_at ?? null)}
                        </div>
                      </div>
                      <div>
                        <div style={{ fontSize: 11.5 }}>Últimas 24 h</div>
                        <div style={{ color: AZ.navy }}>
                          {c.eventos24h.total} evento(s) · {c.eventos24h.processados} processado(s)
                          · {c.eventos24h.ignorados} ignorado(s) · {c.eventos24h.erros} com erro
                        </div>
                      </div>
                    </div>

                    {c.gracaAte && new Date(c.gracaAte).getTime() > Date.now() && (
                      <div
                        style={{
                          background: "#FFFBEB",
                          border: "1px solid #FDE68A",
                          borderRadius: 8,
                          padding: "9px 11px",
                          fontSize: 12,
                          color: "#78350F",
                          marginBottom: 12,
                          fontFamily: AZ.FONT_UI,
                        }}
                      >
                        Rotação em curso: o endereço anterior continua aceito até{" "}
                        <strong>{dataHora(c.gracaAte)}</strong>. Cole o novo no painel da Pacto
                        antes disso e nenhum cadastro se perde no intervalo.
                      </div>
                    )}

                    <div style={{ display: "flex", gap: 10, flexWrap: "wrap", marginBottom: 14 }}>
                      <button
                        onClick={() => gerarUrl(true)}
                        disabled={ocupado != null}
                        style={{
                          ...btnFantasma,
                          display: "inline-flex",
                          alignItems: "center",
                          gap: 6,
                        }}
                      >
                        <RefreshCw size={14} />
                        {ocupado === "webhook" ? "Gerando…" : "Rotacionar"}
                      </button>
                      <button onClick={revogar} disabled={ocupado != null} style={btnPerigo}>
                        {ocupado === "revogar" ? "Revogando…" : "Revogar"}
                      </button>
                    </div>

                    {c.eventos.length > 0 ? (
                      <div
                        className="az-scroll-x"
                        style={{
                          border: `1px solid ${AZ.border}`,
                          borderRadius: 10,
                        }}
                      >
                        <table
                          style={{
                            width: "100%",
                            borderCollapse: "collapse",
                            fontSize: 11.5,
                            minWidth: 560,
                            fontFamily: AZ.FONT_UI,
                          }}
                        >
                          <thead>
                            <tr>
                              {["Hora", "Tipo", "Matrícula", "Aluno", "Status", "Observação"].map(
                                (h) => (
                                  <th
                                    key={h}
                                    style={{
                                      background: "#F8FAFF",
                                      color: AZ.muted,
                                      fontWeight: 600,
                                      textAlign: "left",
                                      padding: "7px 9px",
                                      borderBottom: `1px solid ${AZ.border}`,
                                      whiteSpace: "nowrap",
                                    }}
                                  >
                                    {h}
                                  </th>
                                ),
                              )}
                            </tr>
                          </thead>
                          <tbody>
                            {c.eventos.map((e) => {
                              const st = ROTULO_STATUS_EVENTO[e.status] ?? {
                                texto: e.status,
                                tom: "neutro" as const,
                              };
                              return (
                                <tr key={e.id}>
                                  <td
                                    style={{
                                      padding: "7px 9px",
                                      borderBottom: "1px solid #F0F4FB",
                                      whiteSpace: "nowrap",
                                    }}
                                  >
                                    {new Date(e.received_at).toLocaleTimeString("pt-BR", {
                                      hour: "2-digit",
                                      minute: "2-digit",
                                    })}
                                  </td>
                                  <td
                                    style={{
                                      padding: "7px 9px",
                                      borderBottom: "1px solid #F0F4FB",
                                    }}
                                  >
                                    {e.event_type}
                                  </td>
                                  <td
                                    style={{
                                      padding: "7px 9px",
                                      borderBottom: "1px solid #F0F4FB",
                                    }}
                                  >
                                    {e.external_id ?? "—"}
                                  </td>
                                  <td
                                    style={{
                                      padding: "7px 9px",
                                      borderBottom: "1px solid #F0F4FB",
                                    }}
                                  >
                                    {e.student_name ?? "—"}
                                  </td>
                                  <td
                                    style={{
                                      padding: "7px 9px",
                                      borderBottom: "1px solid #F0F4FB",
                                    }}
                                  >
                                    <Selo tom={st.tom}>{st.texto}</Selo>
                                  </td>
                                  <td
                                    style={{
                                      padding: "7px 9px",
                                      borderBottom: "1px solid #F0F4FB",
                                      color: AZ.muted,
                                    }}
                                  >
                                    {e.detail ?? "—"}
                                  </td>
                                </tr>
                              );
                            })}
                          </tbody>
                        </table>
                      </div>
                    ) : (
                      <div style={{ fontSize: 12.5, color: AZ.muted, fontFamily: AZ.FONT_UI }}>
                        Nenhum evento recebido ainda.
                      </div>
                    )}

                    <div
                      style={{
                        marginTop: 10,
                        fontSize: 12,
                        color: AZ.muted,
                        fontFamily: AZ.FONT_UI,
                        lineHeight: 1.5,
                      }}
                    >
                      A tabela mostra campos selecionados. O corpo bruto do evento — que contém PII
                      — fica numa tabela fechada e nunca chega ao navegador.
                    </div>
                  </>
                ) : (
                  <div>
                    <p
                      style={{
                        margin: "0 0 12px",
                        fontFamily: AZ.FONT_UI,
                        fontSize: 13,
                        color: AZ.muted,
                        lineHeight: 1.55,
                      }}
                    >
                      Ao ativar, a Azulia gera uma URL exclusiva desta academia. Você cola essa URL
                      no painel da Pacto, no evento <strong>cadastro realizado</strong>.
                    </p>
                    <button
                      onClick={() => gerarUrl(false)}
                      disabled={ocupado != null}
                      style={btnPrimario}
                    >
                      {ocupado === "webhook" ? "Gerando…" : "Ativar e gerar URL"}
                    </button>
                  </div>
                )}
              </>
            )}
          </Cartao>

          {/* ------------------------------------------------- Modalidades */}
          <Cartao
            titulo="Modalidades"
            icone={<ListChecks size={16} />}
            selo={
              c.modalidadesSelecionadas.length > 0 ? (
                <Selo tom="ok">
                  {c.modalidadesSelecionadas.length} selecionada
                  {c.modalidadesSelecionadas.length > 1 ? "s" : ""}
                </Selo>
              ) : (
                <Selo tom="neutro">nenhuma selecionada</Selo>
              )
            }
          >
            {!temChave || !conexaoOk ? (
              <div
                style={{
                  background: "#F8FAFF",
                  border: `2px dashed ${AZ.border}`,
                  borderRadius: 12,
                  padding: "24px 18px",
                  textAlign: "center",
                  fontFamily: AZ.FONT_UI,
                }}
              >
                <div style={{ fontSize: 13.5, fontWeight: 600, color: AZ.navy }}>
                  {temChave ? "Teste a conexão primeiro" : "Cadastre a credencial primeiro"}
                </div>
                <div style={{ fontSize: 12, color: AZ.muted, marginTop: 4 }}>
                  A lista de modalidades só pode ser buscada depois que a conexão for testada com
                  sucesso.
                </div>
              </div>
            ) : (
              <>
                <p
                  style={{
                    margin: "0 0 12px",
                    fontFamily: AZ.FONT_UI,
                    fontSize: 13,
                    color: AZ.muted,
                    lineHeight: 1.55,
                  }}
                >
                  Marque as modalidades que contam como alunos desta área. Elas aparecem exatamente
                  como estão cadastradas na Pacto — inclusive quando uma turma combina duas
                  atividades (ex. "Natação e Judô"). Se isso trouxer aluno de fora, remova-o à mão
                  depois: não tentamos separar a turma por código.
                </p>

                {modalidadesDisponiveis.length === 0 ? (
                  <>
                    {c.modalidadesSelecionadas.length > 0 && (
                      <>
                        <div
                          style={{
                            display: "flex",
                            flexWrap: "wrap",
                            gap: 8,
                            marginBottom: 8,
                          }}
                        >
                          {c.modalidadesSelecionadas.map((nome) => (
                            <label
                              key={nome}
                              style={{
                                display: "inline-flex",
                                alignItems: "center",
                                gap: 8,
                                cursor: "pointer",
                                fontFamily: AZ.FONT_UI,
                                fontSize: 13,
                                color: AZ.navy,
                                background: "#F8FAFF",
                                border: `1px solid ${AZ.border}`,
                                borderRadius: 8,
                                padding: "8px 12px",
                                minHeight: 44,
                              }}
                            >
                              <input
                                type="checkbox"
                                checked={selecaoModalidades.has(nome)}
                                onChange={() => alternarModalidade(nome)}
                                style={{ width: 16, height: 16 }}
                              />
                              {nome}
                            </label>
                          ))}
                        </div>
                        <p
                          style={{
                            margin: "0 0 12px",
                            fontFamily: AZ.FONT_UI,
                            fontSize: 12,
                            color: AZ.muted,
                          }}
                        >
                          Esta é a seleção salva da última vez. Desmarque o que não vale mais e
                          salve, ou busque o catálogo completo para adicionar outras modalidades.
                        </p>
                      </>
                    )}
                    <div style={{ display: "flex", gap: 10, flexWrap: "wrap" }}>
                      {c.modalidadesSelecionadas.length > 0 && (
                        <button
                          onClick={salvarModalidades}
                          disabled={ocupado != null}
                          style={{
                            ...btnPrimario,
                            background: ocupado != null ? "#CBD5E1" : AZ.blue,
                          }}
                        >
                          {ocupado === "modalidadesSalvar" ? "Salvando…" : "Salvar seleção"}
                        </button>
                      )}
                      <button
                        onClick={carregarModalidades}
                        disabled={ocupado != null}
                        style={btnFantasma}
                      >
                        {ocupado === "modalidadesListar"
                          ? "Buscando…"
                          : c.modalidadesSelecionadas.length > 0
                            ? "Buscar catálogo completo na Pacto"
                            : "Buscar modalidades na Pacto"}
                      </button>
                    </div>
                  </>
                ) : (
                  <>
                    <div
                      style={{
                        display: "flex",
                        flexWrap: "wrap",
                        gap: 8,
                        marginBottom: 14,
                      }}
                    >
                      {modalidadesDisponiveis.map((m) => (
                        <label
                          key={m.id}
                          style={{
                            display: "inline-flex",
                            alignItems: "center",
                            gap: 8,
                            cursor: "pointer",
                            fontFamily: AZ.FONT_UI,
                            fontSize: 13,
                            color: AZ.navy,
                            background: "#F8FAFF",
                            border: `1px solid ${AZ.border}`,
                            borderRadius: 8,
                            padding: "8px 12px",
                            minHeight: 44,
                          }}
                        >
                          <input
                            type="checkbox"
                            checked={selecaoModalidades.has(m.nome)}
                            onChange={() => alternarModalidade(m.nome)}
                            style={{ width: 16, height: 16 }}
                          />
                          {m.nome}
                        </label>
                      ))}
                    </div>
                    <div style={{ display: "flex", gap: 10, flexWrap: "wrap" }}>
                      <button
                        onClick={salvarModalidades}
                        disabled={ocupado != null}
                        style={{
                          ...btnPrimario,
                          background: ocupado != null ? "#CBD5E1" : AZ.blue,
                        }}
                      >
                        {ocupado === "modalidadesSalvar" ? "Salvando…" : "Salvar seleção"}
                      </button>
                      <button
                        onClick={carregarModalidades}
                        disabled={ocupado != null}
                        style={{
                          ...btnFantasma,
                          display: "inline-flex",
                          alignItems: "center",
                          gap: 6,
                        }}
                      >
                        <RefreshCw size={14} />
                        Atualizar lista
                      </button>
                    </div>
                  </>
                )}
              </>
            )}
          </Cartao>

          {/* ---------------------------------------------- Filtro de idade */}
          <Cartao
            titulo="Filtro de idade"
            icone={<Filter size={16} />}
            selo={
              c.filtroIdadeAtivo ? (
                <Selo tom="ok">
                  até {c.filtroIdadeMaxima} ano{c.filtroIdadeMaxima === 1 ? "" : "s"}
                </Selo>
              ) : (
                <Selo tom="neutro">sem limite</Selo>
              )
            }
          >
            <p
              style={{
                margin: "0 0 12px",
                fontFamily: AZ.FONT_UI,
                fontSize: 13,
                color: AZ.muted,
                lineHeight: 1.55,
              }}
            >
              Idade máxima para quem entra pela integração — vale para a carga inicial ("Trazer
              alunos da Pacto") e para a reconciliação diária. Só afeta matrícula nova: quem já está
              na Azulia nunca é desativado por causa deste filtro.
            </p>

            <label
              style={{
                display: "inline-flex",
                alignItems: "center",
                gap: 10,
                cursor: "pointer",
                fontFamily: AZ.FONT_UI,
                fontSize: 13,
                color: AZ.navy,
                minHeight: 44,
                marginBottom: filtroIdadeAtivo ? 12 : 0,
              }}
            >
              <input
                type="checkbox"
                checked={filtroIdadeAtivo}
                disabled={ocupado != null || !temChave}
                onChange={(e) => {
                  const ativo = e.target.checked;
                  setFiltroIdadeAtivo(ativo);
                  if (ativo) return; // espera a idade e o clique em "Salvar filtro"
                  setIdadeMaximaTexto("");
                  void salvarFiltroIdade(false, "");
                }}
                style={{ width: 18, height: 18 }}
              />
              Ativar filtro de idade máxima
            </label>

            {!temChave && (
              <div style={{ fontSize: 12, color: AZ.muted, marginTop: 6, fontFamily: AZ.FONT_UI }}>
                Cadastre a credencial primeiro.
              </div>
            )}

            {filtroIdadeAtivo && (
              <div style={{ display: "flex", gap: 10, alignItems: "flex-end", flexWrap: "wrap" }}>
                <div style={{ width: 160 }}>
                  <Campo rotulo="Idade máxima (anos)">
                    <input
                      type="number"
                      min={0}
                      max={120}
                      value={idadeMaximaTexto}
                      onChange={(e) => setIdadeMaximaTexto(e.target.value)}
                      placeholder="ex.: 12"
                      style={inputStyle}
                    />
                  </Campo>
                </div>
                <button
                  onClick={() => salvarFiltroIdade(true, idadeMaximaTexto)}
                  disabled={ocupado != null}
                  style={{
                    ...btnPrimario,
                    background: ocupado != null ? "#CBD5E1" : AZ.blue,
                    marginBottom: 12,
                  }}
                >
                  {ocupado === "filtroIdade" ? "Salvando…" : "Salvar filtro"}
                </button>
              </div>
            )}
          </Cartao>

          {/* ------------------------------------------------- Presença automática */}
          <Cartao
            titulo="Presença automática"
            icone={<Ticket size={16} />}
            selo={
              c.presencaAutomaticaAtiva ? (
                <Selo tom="ok">ativa</Selo>
              ) : (
                <Selo tom="neutro">desligada</Selo>
              )
            }
          >
            <label
              style={{
                display: "inline-flex",
                alignItems: "center",
                gap: 10,
                cursor: "pointer",
                fontFamily: AZ.FONT_UI,
                fontSize: 13,
                color: AZ.navy,
                minHeight: 44,
              }}
            >
              <input
                type="checkbox"
                checked={c.presencaAutomaticaAtiva}
                disabled={ocupado != null || !conexaoOk || pausada || !c.webhookAtivo || !temToken}
                onChange={(e) => alternarPresencaAutomatica(e.target.checked)}
                style={{ width: 18, height: 18 }}
              />
              Passagem na catraca marca presença
            </label>

            <div
              style={{
                marginTop: 12,
                fontFamily: AZ.FONT_UI,
                fontSize: 13,
                color: AZ.muted,
                lineHeight: 1.55,
              }}
            >
              {!c.webhookAtivo || !temToken ? (
                <>
                  O evento da catraca chega pela <strong style={{ color: AZ.navy }}>mesma URL
                  do webhook</strong> — ligue o webhook acima primeiro.
                </>
              ) : (
                <>
                  A Pacto avisa a cada passagem (<code>operacao: &quot;ACESSO&quot;</code>) e a
                  entrada vira presença na aula do aluno naquele horário. Vale de{" "}
                  <strong style={{ color: AZ.navy }}>30 minutos antes do início até o fim da
                  aula</strong>; entre duas aulas possíveis, ganha a de início mais próximo.
                </>
              )}
            </div>

            <div
              style={{
                marginTop: 12,
                background: "#FFF7ED",
                border: "1px solid #FDE2B8",
                borderRadius: 10,
                padding: "11px 13px",
                fontFamily: AZ.FONT_UI,
                fontSize: 12.5,
                color: "#8A5200",
                lineHeight: 1.55,
              }}
            >
              <strong>Só marca quem tem aula.</strong> Aluno na fila de alocação, ou em turma sem
              horário cadastrado, não ganha presença — a passagem fica registrada no log de eventos
              abaixo, com o motivo. Ninguém é marcado ausente pela catraca: a chamada continua
              sendo fechada por uma pessoa na Maré do Dia.
            </div>
          </Cartao>

          {/* ------------------------------------------------------- Cena 06 */}
          <Cartao
            titulo="Sincronização"
            icone={<RefreshCw size={16} />}
            selo={
              c.reconciliacaoAtiva ? (
                <Selo tom="ok">reconciliação ligada</Selo>
              ) : (
                <Selo tom="neutro">reconciliação desligada</Selo>
              )
            }
          >
            <label
              style={{
                display: "inline-flex",
                alignItems: "center",
                gap: 10,
                cursor: "pointer",
                fontFamily: AZ.FONT_UI,
                fontSize: 13,
                color: AZ.navy,
                minHeight: 44,
              }}
            >
              <input
                type="checkbox"
                checked={c.reconciliacaoAtiva}
                disabled={ocupado != null || !conexaoOk || pausada}
                onChange={(e) => alternarReconciliacao(e.target.checked)}
                style={{ width: 18, height: 18 }}
              />
              Reconciliação diária (03h20)
            </label>

            <div
              style={{
                marginTop: 12,
                fontFamily: AZ.FONT_UI,
                fontSize: 13,
                color: AZ.muted,
                lineHeight: 1.55,
              }}
            >
              A academia tem <strong style={{ color: AZ.navy }}>{c.alunosNaAzulia}</strong> aluno(s)
              ativo(s) na Azulia
              {c.modalidadesSelecionadas.length > 0 && alunosVisiveisModalidade != null && (
                <>
                  {" "}
                  e <strong style={{ color: AZ.navy }}>{alunosVisiveisModalidade}</strong> novo(s) —
                  já descontando quem a Pacto mostra mas já foi importado — nas modalidades
                  selecionadas
                </>
              )}
              .
              {c.modalidadesSelecionadas.length > 0 && alunosVisiveisModalidade == null && (
                <div style={{ marginTop: 4 }}>
                  Salve a seleção de modalidades acima para ver quantos alunos novos dá pra trazer.
                </div>
              )}
            </div>

            {/*
              Cena 06 — decidido em 2026-08-21: a carga inicial vem da API, não
              da planilha. Reusa o mesmo `reconcilePactoImport` e o mesmo painel
              de prévia do importador de planilha em Pequenos Azulianos — só a
              origem das linhas muda. O público (só infantil — FUNC-29) já vem
              filtrado pelas modalidades marcadas no cartão acima, via
              `/gestao-turma(s)/...`; por isso `skipAudienceGate: true`.
            */}
            <div style={{ marginTop: 12 }}>
              <button
                onClick={trazerDaPacto}
                disabled={ocupado != null || !conexaoOk || c.modalidadesSelecionadas.length === 0}
                style={{
                  ...btnPrimario,
                  display: "inline-flex",
                  alignItems: "center",
                  gap: 6,
                  background:
                    ocupado != null || !conexaoOk || c.modalidadesSelecionadas.length === 0
                      ? "#CBD5E1"
                      : AZ.blue,
                }}
              >
                <Download size={14} />
                {ocupado === "cargaBuscar" ? "Buscando…" : "Trazer alunos da Pacto"}
              </button>
              {!conexaoOk && (
                <div
                  style={{ fontSize: 12, color: AZ.muted, marginTop: 6, fontFamily: AZ.FONT_UI }}
                >
                  Teste a conexão com sucesso antes de trazer os alunos.
                </div>
              )}
              {conexaoOk && c.modalidadesSelecionadas.length === 0 && (
                <div
                  style={{ fontSize: 12, color: AZ.muted, marginTop: 6, fontFamily: AZ.FONT_UI }}
                >
                  Selecione ao menos uma modalidade acima antes de trazer os alunos.
                </div>
              )}
            </div>
          </Cartao>
        </>
      )}

      <Dialog open={modalCargaAberto} onOpenChange={(v) => !v && setModalCargaAberto(false)}>
        <DialogContent style={{ maxWidth: 720, width: "min(720px, calc(100vw - 24px))" }}>
          <DialogHeader>
            <DialogTitle>Carga inicial — prévia</DialogTitle>
            <DialogDescription>
              Nada foi gravado ainda. Confira os grupos abaixo antes de confirmar.
            </DialogDescription>
          </DialogHeader>
          {pactoPlan && (
            <PactoReconcilePreview
              plan={pactoPlan}
              noChangeGroupName={noChangeGroupName}
              openBucket={openBucket}
              setOpenBucket={setOpenBucket}
            />
          )}
          <DialogFooter>
            <button
              onClick={() => setModalCargaAberto(false)}
              disabled={ocupado != null}
              style={btnFantasma}
            >
              Cancelar
            </button>
            <button
              onClick={confirmarCargaInicial}
              disabled={ocupado != null}
              style={{ ...btnPrimario, background: ocupado != null ? "#CBD5E1" : AZ.blue }}
            >
              {ocupado === "cargaAplicar" ? "Importando…" : "Confirmar importação"}
            </button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AppShell>
  );
}
