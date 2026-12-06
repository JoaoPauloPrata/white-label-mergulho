// -----------------------------------------------------------------------------
// Painel de prévia da reconciliação Pacto (cena 06 do relatório). Extraído do
// modal de importação de planilha (`ImportPlanilhaModal`) para ser reaproveitado
// também pela carga inicial via API — os dois só diferem em como `plan` chega
// até aqui, nunca em como ele é mostrado.
//
// Reaproveitado também pela integração EVO (2026-10-06): o plano que a API .NET
// devolve tem o mesmo formato de `ReconcilePlan`. Por isso o tipo aceito aqui é
// estrutural (`PlanoPrevia`) e os rótulos que só fazem sentido na Pacto
// ("Matrícula", "sumiu da planilha") são props com o valor da Pacto como padrão.
// -----------------------------------------------------------------------------

export type PactoPreviewBucket = "create" | "deactivate" | "nochange" | "ignore";

/** O mínimo que a prévia lê. `ReconcilePlan` (Pacto) e o plano da EVO satisfazem. */
export type PlanoPrevia = {
  toCreate: { matricula: number | string; full_name: string }[];
  toDeactivate: {
    external_id: string;
    full_name: string;
    motivo: string;
    situacao_raw?: string | null;
  }[];
  noChange: { matricula: number | string; full_name: string }[];
  toIgnore: { matricula: number | string | null; nome: string; motivo: string; detalhe: string }[];
};

export function PactoReconcilePreview({
  plan,
  deactivatedName = "Inativos",
  noChangeGroupName,
  openBucket,
  setOpenBucket,
  idLabel = "Matrícula",
  ausenteLabel = "sumiu da planilha",
  motivosExtras,
}: {
  plan: PlanoPrevia;
  /** Nome da turma "Inativos" desta escola/público — só rótulo, sem lógica. */
  deactivatedName?: string;
  /** external_id → nome da turma atual, para o balde "sem mudança". */
  noChangeGroupName: Map<string, string>;
  openBucket: PactoPreviewBucket;
  setOpenBucket: (b: PactoPreviewBucket) => void;
  /** Cabeçalho da coluna do identificador externo. */
  idLabel?: string;
  /** Como dizer "sumiu da origem" no balde de desativação. */
  ausenteLabel?: string;
  /** Rótulos de motivos de "ignorada" que a Pacto não tem. */
  motivosExtras?: Record<string, string>;
}) {
  const chip = (
    key: PactoPreviewBucket,
    label: string,
    count: number,
    bg: string,
    color: string,
    hidden = false,
  ) =>
    hidden ? null : (
      <button
        key={key}
        onClick={() => setOpenBucket(key)}
        style={{
          background: bg,
          color,
          padding: "4px 12px",
          borderRadius: 20,
          fontSize: 12,
          fontWeight: 600,
          border: openBucket === key ? `2px solid ${color}` : "2px solid transparent",
          cursor: "pointer",
          fontFamily: "'Source Sans 3', sans-serif",
        }}
      >
        {label} {count}
      </button>
    );

  const bucketRows: Array<{
    acao: string;
    matricula: string | number;
    nome: string;
    destino: string;
    bg: string;
    actColor: string;
  }> = (() => {
    if (openBucket === "create") {
      return plan.toCreate.map((c) => ({
        acao: "➕ Criar",
        matricula: c.matricula,
        nome: c.full_name,
        destino: "Aguardando distribuição",
        bg: "#F0FDF4",
        actColor: "#166534",
      }));
    }
    if (openBucket === "deactivate") {
      return plan.toDeactivate.map((d) => ({
        acao:
          d.motivo === "ausente"
            ? `⛔ Desativar — ${ausenteLabel}`
            : `⛔ Desativar — status: ${d.situacao_raw ?? "inativo"}`,
        matricula: d.external_id,
        nome: d.full_name,
        destino: deactivatedName,
        bg: "#FEF3C7",
        actColor: "#92400E",
      }));
    }
    if (openBucket === "nochange") {
      return plan.noChange.map((n) => ({
        acao: "= Sem mudança",
        matricula: n.matricula,
        nome: n.full_name,
        destino: noChangeGroupName.get(String(n.matricula)) ?? "—",
        bg: "#F8FAFC",
        actColor: "#475569",
      }));
    }
    const ACAO_POR_MOTIVO: Record<string, string> = {
      modalidade_fora: "↷ Modalidade fora de escopo",
      idade_acima_do_limite: "↷ Idade acima do limite",
      idade_indefinida: "↷ Sem data de nascimento",
      ...motivosExtras,
    };
    return plan.toIgnore.map((i) => ({
      acao: ACAO_POR_MOTIVO[i.motivo] ?? "↷ Novo aluno inativo",
      matricula: i.matricula ?? "—",
      nome: i.nome,
      destino: i.detalhe || "—",
      bg: "#FEFCE8",
      actColor: "#713F12",
    }));
  })();

  return (
    <div style={{ marginTop: 8 }}>
      <div style={{ display: "flex", gap: 8, marginBottom: 16, flexWrap: "wrap" }}>
        {chip("create", "➕ novos", plan.toCreate.length, "#EAF3DE", "#166534")}
        {chip("deactivate", "⛔ desativar", plan.toDeactivate.length, "#FEF3C7", "#92400E")}
        {chip("nochange", "= sem mudança", plan.noChange.length, "#F1F5F9", "#475569")}
        {chip(
          "ignore",
          "↷ ignoradas",
          plan.toIgnore.length,
          "#FEF9C3",
          "#713F12",
          plan.toIgnore.length === 0,
        )}
      </div>
      <div
        style={{
          fontSize: 12,
          color: "#64748B",
          marginBottom: 8,
          fontFamily: "'Source Sans 3', sans-serif",
        }}
      >
        Novos alunos entram em <strong>"Aguardando distribuição"</strong>; desativados vão para{" "}
        <strong>"{deactivatedName}"</strong>.
      </div>
      <div
        style={{
          maxHeight: 320,
          overflowY: "auto",
          overflowX: "auto",
          border: "1px solid #E8EEF8",
          borderRadius: 10,
        }}
      >
        <table
          style={{
            width: "100%",
            minWidth: 520,
            borderCollapse: "collapse",
            fontSize: 12,
            fontFamily: "'Source Sans 3', sans-serif",
          }}
        >
          <thead style={{ background: "#F8FAFF", position: "sticky", top: 0 }}>
            <tr>
              {["Ação", idLabel, "Nome", "Destino"].map((h) => (
                <th
                  key={h}
                  style={{
                    padding: "8px 10px",
                    textAlign: "left",
                    color: "#64748B",
                    fontWeight: 600,
                    borderBottom: "1px solid #E8EEF8",
                  }}
                >
                  {h}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {bucketRows.length === 0 ? (
              <tr>
                <td
                  colSpan={4}
                  style={{ padding: "16px 10px", textAlign: "center", color: "#94A3B8" }}
                >
                  Nenhum item neste grupo.
                </td>
              </tr>
            ) : (
              bucketRows.map((r, i) => (
                <tr key={`${openBucket}-${i}`} style={{ background: r.bg }}>
                  <td style={{ padding: "8px 10px", color: r.actColor, fontWeight: 600 }}>
                    {r.acao}
                  </td>
                  <td style={{ padding: "8px 10px" }}>{r.matricula}</td>
                  <td style={{ padding: "8px 10px", fontWeight: 600, color: "#1A1A2E" }}>
                    {r.nome}
                  </td>
                  <td style={{ padding: "8px 10px", color: "#64748B" }}>{r.destino}</td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}
