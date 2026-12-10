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
    description: "Use o e-mail e a senha cadastrados pela sua escola.",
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
      "Não tem acesso? Peça um convite ao responsável pela sua escola.",
  },
  session: {
    signOut: "Sair",
    signedInAs: "Conectado como {email}",
  },
  apiStatus: {
    title: "Status da API",
    checking: "Verificando conexão…",
    online: "Conectada",
    offline: "Indisponível",
    offlineDetail:
      "Não foi possível falar com o servidor. Tente novamente em instantes.",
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
