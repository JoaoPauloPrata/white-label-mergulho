import type { Term, TermKey } from "./branding"

/**
 * Renders the term markers of a PT-BR text with the vocabulary of the tenant (task 018). Same grammar as the
 * API (Domain/Branding/Vocabulary.cs):
 * - `{term:student}` singular, `{terms:student}` plural
 * - `{Term:student}`, `{Terms:student}` with the first letter uppercase
 * - `{g:student|o|a}` masculine or feminine option, following the gender of the term
 * Unknown markers are kept as they are.
 */
export function renderTerms(
  template: string,
  terms: Record<TermKey, Term>,
): string {
  return template.replace(
    /\{([Tt]erms?|g):([a-zA-Z]+)(?:\|([^|}]*)\|([^|}]*))?\}/g,
    (match, kind: string, key: string, masculine?: string, feminine?: string) => {
      const term = terms[key as TermKey]
      if (!term) return match
      switch (kind) {
        case "term":
          return term.singular
        case "terms":
          return term.plural
        case "Term":
          return capitalize(term.singular)
        case "Terms":
          return capitalize(term.plural)
        case "g":
          return (term.gender === "masculine" ? masculine : feminine) ?? match
        default:
          return match
      }
    },
  )
}

function capitalize(value: string): string {
  return value.charAt(0).toLocaleUpperCase("pt-BR") + value.slice(1)
}
