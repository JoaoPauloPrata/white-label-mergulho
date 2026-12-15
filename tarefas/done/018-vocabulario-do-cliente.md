# 018 · Vocabulário personalizável por cliente

| Campo | Valor |
|---|---|
| Área | Clientes e marca |
| Escopo | Orçamento §2.2 (decisão 2026-12-08, escopo §6) |
| Depende de | 011, 013 |
| Ref. Azulia | `docs/escopo-funcional.md` §6 e §7; guia 08 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

O produto é genérico: não tem vocabulário de mergulho nem de natação. Os termos do domínio têm um padrão
neutro e cada cliente pode renomeá-los (ex.: "turma" vira "grupo", "nível" vira "certificação"), e o novo
termo aparece em toda a plataforma daquele cliente.

## O que fazer

- [x] Catálogo de chaves de termo com o padrão neutro: aluno, turma, nível, aula, professor, coordenador,
      escola, local, público, avaliação (lista final revisada na execução)
- [x] Cada termo com singular, plural e gênero gramatical, para concordância nos textos ("Nova turma" /
      "Novo grupo")
- [x] Armazenar sobrescritas por tenant (mesmo mecanismo dos rótulos de módulo, 013)
- [x] Frontend: catálogo de textos PT-BR (003) com marcadores de termo resolvidos pelo vocabulário do tenant
- [x] API: mensagens do catálogo de erros (`ErrorMessages.pt-BR.json`) com os mesmos marcadores,
      resolvidos pelo tenant da requisição
- [x] PDFs (074, 084, modelos da 019) com os mesmos marcadores, resolvidos pelo tenant do documento
- [x] Tela de edição junto da marca e dos rótulos de módulo (011, 013)

## Critérios de aceite

- Renomear um termo muda menus, títulos, botões, mensagens de validação e de erro e os PDFs só daquele cliente
- Termo vazio volta ao padrão
- A concordância de gênero e número fica correta com o termo personalizado

## Pontos em aberto

- Lista final de termos personalizáveis

Decidido em 2026-12-08: PDFs e e-mails também usam o vocabulário do cliente. E-mail transacional está
fora do escopo (escopo §4); se entrar, o mecanismo de marcadores desta tarefa já deve servir a ele.

## Notas de execução

- Termos: aluno, turma, nível, aula, professor, coordenador, gestor, escola, local, público, avaliação,
  competência e responsável (singular, plural e gênero). Sobrescritas em `tenant_branding.terms`.
- Marcadores iguais na API (`Domain/Branding/Vocabulary.cs`) e no frontend (`lib/vocabulary.ts`): `{term:x}`,
  `{terms:x}`, `{Term:x}`, `{Terms:x}`, `{g:x|masc|fem}`.
- Mensagens de erro da API renderizadas com o vocabulário do tenant da requisição (teste: "Base não encontrada.").
- PDFs: o mesmo `Vocabulary` será usado pelos modelos da 019/074/084.
