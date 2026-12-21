/**
 * UI text catalog (PT-BR). Components never hold user-facing strings: they read them from here.
 * `{productName}` is replaced with the tenant's product name once branding exists (task 011).
 */
export const messages = {
  product: {
    // Placeholder until the tenant branding is resolved by host (tasks 010/011).
    defaultName: "Plataforma",
  },
  home: {
    title: "{productName}",
    description: "Ambiente em construção.",
  },
  tenant: {
    "not-found": {
      title: "Endereço não encontrado",
      description:
        "Não há nenhuma plataforma neste endereço. Confira o link que você recebeu da sua escola.",
    },
    suspended: {
      title: "Acesso suspenso",
      description:
        "O acesso por este endereço está suspenso no momento. Fale com o responsável pela sua escola.",
    },
    unavailable: {
      title: "Serviço indisponível",
      description:
        "Não conseguimos carregar a plataforma agora. Tente novamente em alguns instantes.",
    },
  },
  login: {
    title: "Entrar",
    description: "Use o e-mail e a senha cadastrados pel{g:school|o|a} {term:school}.",
    email: "E-mail",
    password: "Senha",
    showPassword: "Mostrar senha",
    hidePassword: "Ocultar senha",
    submit: "Entrar",
    submitting: "Entrando…",
    invalidCredentials: "E-mail ou senha incorretos.",
    emailNotConfirmed: "Este e-mail ainda não foi confirmado.",
    tooManyAttempts:
      "Muitas tentativas seguidas. Aguarde alguns minutos e tente de novo.",
    notTenantMember: "Esta conta não tem acesso a este endereço.",
    sessionExpired: "Sua sessão terminou. Entre novamente.",
    noSelfSignup:
      "Não tem acesso? Peça um convite ao responsável pel{g:school|o|a} {term:school}.",
  },
  session: {
    signOut: "Sair",
    signedInAs: "Conectado como {email}",
  },
  shell: {
    skipToContent: "Pular para o conteúdo",
    expandMenu: "Expandir menu",
    collapseMenu: "Recolher menu",
    groups: {
      main: "Principal",
      content: "Conteúdo",
      school: "{Term:school}",
      admin: "Administração",
    },
    adminItems: {
      schools: "{Terms:school}",
      levels: "{Terms:level} e {terms:audience}",
      branding: "Marca e textos",
      platform: "Clientes da plataforma",
      certification: "Trilha de certificação",
      reports: "Relatórios",
    },
    schoolSwitcher: "{Term:school} ativ{g:school|o|a}",
    schoolChanged: "Agora você está em {name}.",
    userMenu: "Menu da conta",
    roles: {
      platformAdmin: "Administrador da plataforma",
      tenantAdmin: "Administrador",
      manager: "{Term:manager}",
      coordinator: "{Term:coordinator}",
      teacher: "{Term:teacher}",
    },
  },
  blocked: {
    noAccess: {
      title: "Sem acesso",
      description:
        "Sua conta ainda não está ligada a nenhum{g:school||a} {term:school} ativ{g:school|o|a}. Fale com o responsável.",
    },
    paused: {
      title: "{Term:school} pausad{g:school|o|a}",
      description:
        "{g:school|O|A} {term:school} em que você trabalha está pausad{g:school|o|a} no momento. Fale com o responsável pela plataforma.",
    },
    denied: {
      title: "Acesso negado",
      description: "Seu papel não permite abrir esta página.",
      back: "Voltar ao início",
    },
  },
  dashboard: {
    title: "{Term:school} {name}",
    welcome: "Olá! Use o menu para navegar.",
    adminWithoutSchool:
      "Nenhum{g:school||a} {term:school} cadastrad{g:school|o|a} ainda. Comece criando {g:school|o|a} primeir{g:school|o|a} {term:school}.",
  },
  branding: {
    title: "Marca e textos",
    description:
      "Como a plataforma aparece para todos d{g:school|este|esta} cliente. Campos vazios usam o padrão.",
    identity: "Identidade",
    productName: "Nome do produto",
    productNameHelp: "Aparece no título das páginas e no topo do menu. Vazio: o nome do cliente.",
    primaryColor: "Cor primária",
    primaryColorHelp:
      "Botões, links e destaques. Cores claras demais sobre o fundo branco são recusadas.",
    accentColor: "Cor de destaque",
    accentColorHelp: "Elementos secundários. Opcional.",
    sidebarColor: "Fundo da barra lateral",
    sidebarColorHelp: "Cor do menu lateral. Vazio: o fundo claro padrão.",
    sidebarForeground: "Texto da barra lateral",
    sidebarForegroundHelp:
      "Cor dos itens e títulos do menu. Vazio: branco ou preto, o que tiver mais contraste com o fundo.",
    sidebarContrastTooLow: "O texto da barra lateral precisa de contraste mínimo de 4,5:1 com o fundo.",
    previewSidebarActive: "Item selecionado",
    previewSidebarItem: "Outro item",
    colorHex: "Código hexadecimal de {field}",
    clearColor: "Usar o padrão",
    radius: "Cantos",
    radiusOptions: { square: "Retos", medium: "Médios", rounded: "Arredondados" },
    images: "Imagens",
    imageHelp: "PNG, JPEG ou WebP, até 2 MB (imagem de login: até 5 MB).",
    assets: { logo: "Logo", favicon: "Ícone da aba (favicon)", loginImage: "Imagem da tela de login" },
    upload: "Enviar",
    replace: "Trocar",
    remove: "Remover",
    uploading: "Enviando…",
    noImage: "Nenhuma imagem",
    moduleLabels: "Nomes dos módulos",
    moduleLabelsHelp: "Muda só o nome exibido no menu e nos títulos. Vazio volta ao padrão.",
    vocabulary: "Vocabulário",
    vocabularyHelp:
      "Os termos aparecem em menus, botões, mensagens e PDFs. Informe singular, plural e gênero para a concordância (\"Nova turma\" / \"Novo grupo\").",
    singular: "Singular",
    plural: "Plural",
    gender: "Gênero",
    genders: { masculine: "Masculino", feminine: "Feminino" },
    termNames: {
      student: "Aluno",
      classGroup: "Turma",
      level: "Nível",
      lesson: "Aula",
      teacher: "Professor",
      coordinator: "Coordenador",
      manager: "Gestor",
      school: "Escola",
      location: "Local",
      audience: "Público",
      evaluation: "Avaliação",
      competency: "Competência",
      guardian: "Responsável",
    },
    preview: "Pré-visualização",
    previewButton: "Botão principal",
    previewSecondary: "Botão de destaque",
    previewExample: "{g:classGroup|Novo|Nova} {term:classGroup} de {terms:student}",
    save: "Salvar alterações",
    saving: "Salvando…",
    saved: "Marca atualizada.",
    imageSaved: "Imagem atualizada.",
    imageRemoved: "Imagem removida.",
  },
  apiStatus: {
    title: "Status da API",
    checking: "Verificando conexão…",
    online: "Conectada",
    offline: "Indisponível",
    offlineDetail:
      "Não foi possível falar com o servidor. Tente novamente em instantes.",
  },
  loading: {
    label: "Carregando…",
  },
  errors: {
    unexpected: "Ocorreu um erro inesperado. Tente novamente.",
    network: "Sem conexão com o servidor.",
  },
} as const

/** Replaces `{name}` placeholders with the given values. Unknown placeholders are kept as-is. */
export function format(
  template: string,
  values: Record<string, string>,
): string {
  return template.replace(
    /\{(\w+)\}/g,
    (match, key: string) => values[key] ?? match,
  )
}
