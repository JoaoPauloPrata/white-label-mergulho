# 085 · Conteúdo para famílias (desafios e campanhas)

| Campo | Valor |
|---|---|
| Área | Conteúdo para famílias |
| Escopo | Além do orçamento (decisão 2026-12-05) |
| Depende de | 080 |
| Ref. Azulia | `azulia:src/routes/_app.desafios.tsx` (Câmara dos Desafios); guia 03 §3.6; guia 04 §2.6 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Biblioteca de conteúdo para alunos e famílias, separada da biblioteca da equipe.

## O que fazer

- [x] Pastas com categoria (no Azulia: Desafios e Campanhas; aqui configuráveis), título, descrição, faixa etária, mês/ano de referência, capa, rascunho/publicado
- [x] Materiais: vídeo por URL ou PDF, com opção de permitir download
- [x] Busca por título
- [x] Acesso: equipe das escolas e licenciados (086)

## Critérios de aceite

- Material sem permissão de download não oferece download

## Pontos em aberto

Nenhum.

## Notas de execução

- Seção `family` do módulo de conteúdo (080), página `/family-content`, com faixa etária, mês/ano e categorias próprias
  (Desafios, Campanhas etc. cadastradas pelo cliente).
- "Permitir download" é guardado por material. **Limitação:** PDF aberto no navegador sempre pode ser salvo; sem
  permissão a tela não mostra o botão de baixar, mas não há como impedir de fato (anotado na revisão).
