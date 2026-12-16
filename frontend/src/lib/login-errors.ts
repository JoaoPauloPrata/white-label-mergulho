/** Reasons the app sends the user back to the login page (`/login?erro=...`). */
export const LOGIN_ERROR = {
  notTenantMember: "sem-acesso",
  sessionExpired: "sessao-expirada",
} as const
