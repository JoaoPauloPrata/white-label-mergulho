import { grade, numericScale, type ScalePreset } from "@/lib/evaluation-scale"

/** UI texts of the evaluation scale editor (task 075). Term markers use the tenant vocabulary. */
export const scaleMessages = {
  title: "Escala de {term:evaluation}",
  description: "Os graus que {g:teacher|o|a} {term:teacher} marca em cada item da ficha. Os pontos somam no total, e o percentual do total define a fase.",
  competencies: "{Terms:competency}",
  competenciesHelp: "Escala usada em cada {term:competency} d{g:level|o|a} {term:level}.",
  attitudes: "Atitudes",
  attitudesHelp: "Escala usada nas atitudes (ex.: participação, comportamento).",
  presetsTitle: "Começar de um modelo pronto",
  currentScale: "Escala selecionada:",
  customScale: "Personalizada (nenhum modelo pronto)",
  selected: "Selecionado",
  presetApplied: "Modelo \"{name}\" aplicado. Revise e salve.",
  numericTitle: "Nota numérica",
  numericFrom: "De",
  numericTo: "Até",
  numericApply: "Gerar notas",
  gradesTitle: "Graus, do menor para o maior",
  label: "Nome do grau",
  points: "Pontos",
  descriptionLabel: "O que significa (opcional)",
  descriptionPlaceholder: "Ex.: realiza a habilidade sem ajuda",
  addGrade: "Adicionar grau",
  removeGrade: "Remover o grau {name}",
  moveUp: "Subir o grau {name}",
  moveDown: "Descer o grau {name}",
  preview: "Como aparece na ficha",
  previewItem: "Exemplo de item",
  save: "Salvar escala",
  saving: "Salvando…",
  discard: "Desfazer alterações",
  saved: "Escala salva.",
  unsaved: "Alterações não salvas",
  appliesTo: "Vale para {g:evaluation|os|as} {terms:evaluation} iniciad{g:evaluation|os|as} depois de salvar. {g:evaluation|Os|As} já iniciad{g:evaluation|os|as} mantêm a escala com que começaram.",
  problems: {
    count: "Use de 2 a 11 graus.",
    label: "Todo grau precisa de nome (até 60 caracteres).",
    labelRepeated: "Há graus com o mesmo nome.",
    points: "Pontos devem ser números inteiros de 0 a 1000.",
    description: "A descrição tem no máximo 200 caracteres.",
  },
  presets: {
    development: { name: "Desenvolvimento (padrão)", help: "3 graus, com peso maior para quem desenvolveu muito bem." },
    mastery: { name: "Domínio: ainda não / domina", help: "Avaliação por desempenho, como nos cursos de mergulho." },
    rubric4: { name: "Rubrica de 4 níveis", help: "Ainda não, em desenvolvimento, proficiente e avançado." },
    performance5: { name: "Desempenho de 1 a 5", help: "Do \"não realiza\" ao \"com facilidade\", com descrição de cada nível." },
    concepts5: { name: "Conceitos: ruim a ótimo", help: "Ruim, regular, bom, muito bom e ótimo." },
    letters: { name: "Conceitos A a E", help: "Letras da escola, de E (insuficiente) a A (excelente)." },
    numeric10: { name: "Nota de 0 a 10", help: "Uma nota por item, como no boletim." },
    attitudeDefault: { name: "Frequência (padrão)", help: "Em desenvolvimento, às vezes e sempre." },
    frequency5: { name: "Frequência de 5 pontos", help: "Nunca, raramente, às vezes, frequentemente e sempre." },
  } as Record<string, { name: string; help: string }>,
} as const

const g = grade

/**
 * Ready-made scales from usual assessment methods. Names and help texts are in `scaleMessages.presets`.
 * Order is always from the lowest to the highest grade.
 */
export const COMPETENCY_PRESETS: ScalePreset[] = [
  // Default of the product (Azulia model).
  { id: "development", options: [g("ED", "Em desenvolvimento", 1), g("DB", "Desenvolvido bem", 2), g("DMB", "Desenvolvido muito bem", 4)] },
  // Mastery / performance-based: the skill is done or not yet (diving courses work this way).
  {
    id: "mastery",
    options: [
      g("NY", "Ainda não", 0, "Ainda não realiza a habilidade com segurança e sem ajuda."),
      g("OK", "Domina", 1, "Realiza a habilidade com segurança, sem ajuda."),
    ],
  },
  // Standards-based rubric with four proficiency levels.
  {
    id: "rubric4",
    options: [
      g("NY", "Ainda não", 1, "Não demonstra a habilidade, mesmo com ajuda."),
      g("DEV", "Em desenvolvimento", 2, "Demonstra com ajuda ou com erros importantes."),
      g("PRO", "Proficiente", 3, "Demonstra corretamente e sem ajuda."),
      g("ADV", "Avançado", 4, "Demonstra com controle e consegue explicar ou ajudar um colega."),
    ],
  },
  // Skill performance in five points, like the instructor-evaluation scales used in diving.
  {
    id: "performance5",
    options: [
      g("P1", "Não realiza", 1, "Não consegue executar o exercício."),
      g("P2", "Com dificuldade", 2, "Executa com dificuldade ou com erro importante."),
      g("P3", "Correto", 3, "Executa corretamente, mas com pressa ou pouco controle."),
      g("P4", "Correto e controlado", 4, "Executa corretamente, no ritmo certo e com controle."),
      g("P5", "Com facilidade", 5, "Executa com facilidade e pode servir de exemplo."),
    ],
  },
  // Qualitative concepts (Likert-like).
  {
    id: "concepts5",
    options: [g("RU", "Ruim", 1), g("RE", "Regular", 2), g("BO", "Bom", 3), g("MB", "Muito bom", 4), g("OT", "Ótimo", 5)],
  },
  // Letter grades used in Brazilian schools.
  {
    id: "letters",
    options: [
      g("E", "E", 1, "Insuficiente"),
      g("D", "D", 2, "Abaixo do esperado"),
      g("C", "C", 3, "Satisfatório"),
      g("B", "B", 4, "Bom"),
      g("A", "A", 5, "Excelente"),
    ],
  },
  { id: "numeric10", options: numericScale(0, 10) },
]

export const ATTITUDE_PRESETS: ScalePreset[] = [
  { id: "attitudeDefault", options: [g("ED", "Em desenvolvimento", 1), g("AV", "Às vezes", 5), g("S", "Sempre", 10)] },
  // Frequency scale (Likert).
  {
    id: "frequency5",
    options: [g("NU", "Nunca", 0), g("RA", "Raramente", 1), g("AV", "Às vezes", 2), g("FR", "Frequentemente", 3), g("SE", "Sempre", 4)],
  },
  ...COMPETENCY_PRESETS.filter((p) => p.id !== "development" && p.id !== "performance5"),
]

