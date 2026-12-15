# 082 · Cadastro da trilha de certificação

| Campo | Valor |
|---|---|
| Área | Biblioteca |
| Escopo | Orçamento §2.6 (Biblioteca e trilha de certificação) |
| Depende de | 080 |
| Ref. Azulia | `azulia:src/lib/certifications.functions.ts`; guia 04 §2.7 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Montar a trilha de capacitação da equipe: módulos, aulas e quiz.

## O que fazer

- [x] Módulos ordenados com aulas (vídeo/PDF) e carga horária
- [x] Quiz por módulo: perguntas, opções e gabarito (gabarito só no servidor)
- [x] Nota mínima para concluir o módulo
- [x] Publicar/despublicar módulo; notificação de módulo publicado

## Critérios de aceite

- Nenhuma resposta da API para a equipe contém o gabarito

## Pontos em aberto

Nenhum.

## Notas de execução

- Migration `0017_create_certification` (**não aplicada**): módulos com aulas e quiz em jsonb, tentativas e certificados.
- Cadastro em `/certification` para quem tem `ManageLibrary` (administrador do cliente/plataforma): módulos ordenáveis,
  aulas (vídeo ou PDF por link https), quiz com 2 a 6 opções e nota mínima. Módulo publicado exige quiz.
- O gabarito só é lido pela API: a trilha da equipe devolve perguntas e opções, sem a resposta (teste confere).
- Publicar notifica a equipe das escolas (sem licenciados), uma vez por módulo.
- **Decisão:** aula em PDF entra por link (pode ser o link de um material da biblioteca); sem upload próprio.
