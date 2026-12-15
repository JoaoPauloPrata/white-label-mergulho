# 080 · Biblioteca de materiais

| Campo | Valor |
|---|---|
| Área | Biblioteca |
| Escopo | Orçamento §2.6 (Biblioteca e trilha de certificação) |
| Depende de | 021 |
| Ref. Azulia | `azulia:src/routes/_app.biblioteca.tsx` (aba Biblioteca & Videoteca); guia 03 §3.7; guia 04 §2.7 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Materiais de apoio da equipe organizados em pastas, com busca.

## O que fazer

- [x] Pastas com título, descrição, capa, nível, público, categoria (no Azulia: Plano de Aula, Agenda Pedagógica) e rascunho/publicado
- [x] Materiais: vídeo por URL (YouTube, Drive, Vimeo, link direto) ou PDF (upload ou URL)
- [x] Busca global por título
- [x] Cadastro e edição para quem gerencia conteúdo (administrador do cliente/plataforma)
- [x] Storage privado com link temporário (no Azulia os buckets eram públicos: SEG-01)
- [x] Categorias configuráveis por cliente

## Critérios de aceite

- Material em rascunho não aparece para a equipe
- Arquivo não abre sem sessão válida do tenant

## Pontos em aberto

- Conteúdo compartilhado entre escolas do cliente ou por escola

## Notas de execução

- Um modelo só para todo o conteúdo (migration `0016_create_content_library`, **não aplicada**): seções `library`,
  `tools`, `updates` e `family`; categorias por seção e cliente; pastas (título, descrição, categoria, nível, público,
  faixa etária, mês/ano, rascunho/publicada); materiais em vídeo por URL https ou PDF (upload até 20 MB, conferido pela
  assinatura `%PDF`, ou URL https).
- PDF enviado fica em storage privado (`{tenant}/content/{pasta}/{id}.pdf`) e abre por link assinado de 10 min (SEG-01).
- **Decisão:** biblioteca é da rede (não por escola), como no Azulia; editar exige `ManageLibrary` (administrador do
  cliente/plataforma); rascunho e seus arquivos só para quem gerencia.
- **Decisão:** sem capa de pasta nesta versão (anotado na revisão); a busca olha o título da pasta e dos materiais.
- Teste: rascunho invisível para a equipe, link do PDF publicado funciona, professor não cria pasta.
