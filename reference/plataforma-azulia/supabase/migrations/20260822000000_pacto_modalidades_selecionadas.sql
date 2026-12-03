-- Modalidades da Pacto que o admin marcou como parte desta escola (picker na tela
-- /integracao-pacto, depois do teste de conexão). A Pacto não expõe id de modalidade
-- na listagem de turmas (`GET /psec/turmas` só devolve `modalidade.nome`), então o
-- cruzamento da carga inicial compara por nome — por isso a coluna guarda nome, não id.
--
-- Decisão do dono (2026-08-22): modalidades entram como a Pacto devolve, sem tentar
-- separar uma modalidade combinada (ex. "NATAÇÃO E JUDÔ"). Falso positivo (aluno de
-- outra atividade importado porque a turma é combinada) é resolvido manualmente pelo
-- admin depois, não por regra de código.
ALTER TABLE public.school_pacto_sync
  ADD COLUMN IF NOT EXISTS modalidades_selecionadas text[] NOT NULL DEFAULT '{}';

COMMENT ON COLUMN public.school_pacto_sync.modalidades_selecionadas IS
  'Nomes de modalidade (exatamente como a Pacto devolve em GET /psec/modalidades/all) que contam para a carga inicial. Comparado contra turma.modalidade.nome, não contra id — a Pacto não expõe id de modalidade na listagem de turmas.';
