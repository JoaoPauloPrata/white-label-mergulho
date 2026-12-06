/**
 * Catálogo dos sistemas de gestão com que uma academia pode conversar.
 *
 * Antes de pedir qualquer credencial, a tela pergunta com quem vamos falar
 * (cena 01 do relatório). É essa escolha que decide o resto: quais campos
 * aparecem, qual é a forma de autenticação, se existe webhook. Sem esse passo,
 * cada sistema novo viraria uma tela nova.
 *
 * No banco é a coluna `schools.integration_vendor` — o mesmo gate por academia
 * que substituiu a constante global `PACTO_INTEGRATION_ENABLED`.
 */

export type IntegrationVendor = "none" | "pacto" | "sagas" | "evo" | "tecnofit" | "nextfit";

export type VendorStatus = "disponivel" | "em-breve" | "padrao";

export type VendorSpec = {
  id: IntegrationVendor;
  /** Nome como a academia o conhece. */
  nome: string;
  /** Inicial usada no quadradinho de logo — não temos as marcas. */
  sigla: string;
  descricao: string;
  status: VendorStatus;
  /** Rota do conector. `null` enquanto o conector não existir. */
  rota: string | null;
  /**
   * Forma de autenticação. Pertence ao **conector**, não ao admin: deixá-la
   * escolhível na tela só criaria um jeito de configurar errado.
   */
  autenticacao: string | null;
};

/**
 * Catálogo na ordem de escrita. A tela não usa esta ordem diretamente: ver
 * `VENDORS` abaixo, que ordena por status.
 */
const CATALOGO: VendorSpec[] = [
  {
    id: "pacto",
    nome: "Pacto",
    sigla: "P",
    descricao: "Alunos, turmas e webhook de cadastro.",
    status: "disponivel",
    rota: "/integracao-pacto",
    autenticacao: "Bearer — a secret key vai no cabeçalho Authorization.",
  },
  {
    id: "sagas",
    nome: "Sagas",
    sigla: "S",
    descricao: "Conector ainda não escrito.",
    status: "em-breve",
    rota: null,
    autenticacao: null,
  },
  {
    id: "evo",
    nome: "EVO",
    sigla: "E",
    descricao: "Alunos de natação, catraca (polling ou webhook) e conciliação diária.",
    status: "disponivel",
    rota: "/integracao-evo",
    autenticacao: "Basic — DNS da academia como usuário e a secret key como senha.",
  },
  {
    id: "tecnofit",
    nome: "Tecnofit",
    sigla: "T",
    descricao: "Alunos de natação, catraca (polling) e conciliação diária.",
    status: "disponivel",
    rota: "/integracao-tecnofit",
    autenticacao: "Bearer — login com a API_KEY e a API_SECRET geradas em Gerencial → API ABERTA.",
  },
  {
    id: "nextfit",
    nome: "Next Fit",
    sigla: "N",
    descricao: "Alunos de natação e conciliação diária (sem catraca: a API não tem acessos).",
    status: "disponivel",
    rota: "/integracao-nextfit",
    autenticacao: "Api Key — vai no cabeçalho X-Api-Key de cada consulta.",
  },
  {
    id: "none",
    nome: "Nenhum",
    sigla: "—",
    descricao: "A academia cadastra alunos direto na Azulia.",
    status: "padrao",
    rota: null,
    autenticacao: null,
  },
];

/** Disponíveis primeiro, depois os que ainda virão, e "Nenhum" por último. */
const ORDEM_STATUS: Record<VendorStatus, number> = { disponivel: 0, "em-breve": 1, padrao: 2 };

/**
 * A ordem da tela: os sistemas que dá para conectar hoje vêm antes. Ordenação
 * estável — dentro do mesmo status vale a ordem do catálogo — e automática:
 * quando um conector novo virar "disponível", ele sobe sozinho. `none` fica por
 * último por ser o padrão de quem não integra com nada — não é uma opção
 * "pior", é a mais comum hoje.
 */
export const VENDORS: VendorSpec[] = [...CATALOGO].sort(
  (a, b) => ORDEM_STATUS[a.status] - ORDEM_STATUS[b.status],
);

const POR_ID = new Map(VENDORS.map((v) => [v.id, v]));

export function getVendor(id: string | null | undefined): VendorSpec {
  return POR_ID.get((id ?? "none") as IntegrationVendor) ?? POR_ID.get("none")!;
}

export const ROTULO_STATUS: Record<VendorStatus, string> = {
  disponivel: "disponível",
  "em-breve": "em breve",
  padrao: "padrão",
};
