-- -----------------------------------------------------------------------------
-- FUNC-33 (continuação) — chave de dedup mais robusta que `matricula`.
--
-- `pacto_student_map.pacto_matricula_zw` (= `students.external_id`, mesmo
-- valor — ver auditoria) é a matrícula/contrato do aluno na Pacto
-- (`matriculaZW`/`codigoExterno` de `/psec/alunos`). Ela está amarrada a um
-- período de contrato (`inicioMatri`/`fimMatri`, visto ao vivo em
-- `/gestao-turmas/alunos`) — não confirmado se sobrevive a uma renovação.
--
-- `codigo` (documentado como `codigoCliente`, "Código do cliente") é a
-- identidade da PESSOA na Pacto, e foi confirmado ao vivo como constante
-- entre turmas/horários/dias da semana do mesmo aluno (ver achado FUNC-33 e
-- `evidencias/requisicoes/20260826-pacto-gestao-turmas-alunos-schema-divergente.md`).
-- É a chave certa pra evitar duplicar aluno numa importação futura.
--
-- Não repopulamos `students.external_id`/`pacto_matricula_zw` com esse valor
-- — em 2026-08-26 há 690 alunos reais em produção já mapeados por matrícula
-- (importador de planilha, em uso desde 2026-07-16). Trocar o que já existe
-- faria a próxima reconciliação não reconhecer nenhum deles como já
-- importado — precisaria recriar todo mundo. Em vez disso, o código passa a
-- gravar as DUAS chaves lado a lado nas importações novas, e casa por
-- `pacto_codigo_cliente` quando disponível, com fallback pra matrícula
-- (ver `reconcilePactoImport`, `students-bulk.functions.ts`). Alunos antigos
-- ganham `pacto_codigo_cliente` na primeira vez que reaparecerem numa
-- importação via API (auto-cura, sem precisar de backfill em massa agora).
-- -----------------------------------------------------------------------------

ALTER TABLE public.pacto_student_map
  ADD COLUMN IF NOT EXISTS pacto_codigo_cliente text;

CREATE UNIQUE INDEX IF NOT EXISTS pacto_student_map_school_codigo_cliente_key
  ON public.pacto_student_map (school_id, pacto_codigo_cliente)
  WHERE pacto_codigo_cliente IS NOT NULL;
