# 03 · Catálogo de módulos e funcionalidades

> Fonte: `src/routes/_app.*` e `analise/02-funcionamento/funcionamento.md` §2. Escrito aqui como
> **especificação do que o produto faz** (para orientar a reconstrução), não como lista de bugs — os
> defeitos conhecidos de cada módulo, e o que evitar repetir, estão em `06-seguranca-licoes-aprendidas.md`
> e `07-desempenho-licoes-aprendidas.md`.

Nomenclatura de marca ("Reino Central", "Pequenos Azulianos" etc.) é específica da Azulia — ver
`08-identidade-visual-design-tokens.md` para a proposta de generalizar nomes de módulo por tenant.

---

## 3.1 Autenticação e onboarding
Ver detalhe completo em `02-papeis-e-permissoes.md` §5. Resumo funcional: login por e-mail/senha,
cadastro só por convite (3 passos), redefinição de senha mediada pelo gestor, troca de senha obrigatória
no primeiro acesso, telas de bloqueio (sem vínculo / escola pausada).

## 3.2 Dashboard inicial (4 visões por papel)
Uma única rota, conteúdo inteiramente diferente por papel — **não são 4 telas, é 1 tela com 4 modos**:

- Filtro universal de período no topo: Este mês / 30 dias / Este ano / Período de avaliação ativo /
  Tudo / Personalizado — todo o dashboard reage a esse filtro.
- **Admin (visão de rede):** KPIs agregados de todas as escolas, alunos por escola, mapa do Brasil
  (`react-simple-maps`) com localização de cada escola (geocodada por CEP), crescimento acumulado,
  insights automáticos.
- **Manager (visão da escola):** 5 KPIs (alunos ativos, turmas + % de ocupação, avaliações pendentes,
  matrículas a vencer em ≤10 dias, professores certificados), distribuição de alunos por nível, ocupação
  por turma, **tabela de desempenho por professor**, crescimento da escola, insights. Ao abrir, dispara
  o encerramento automático de períodos de avaliação vencidos e o alerta de renovação de matrícula.
- **Coordinator:** mesmo tipo de dado, escopado às turmas sob sua supervisão (`sees_all_classes` ou
  vínculo em `class_group_coordinators`) — frequência por turma, desempenho dos professores dessas turmas.
- **Teacher:** só as próprias turmas — alunos sem avaliação no período, frequência por turma, alunos por
  fase/nível, lista de alunos com frequência abaixo de 60%.

## 3.3 Alunos e turmas ("Pequenos Azulianos")
- **Navegação em funil:** Níveis → Turmas (dentro do nível) → Alunos (dentro da turma), com badges de
  nível, indicador de ocupação, aviso de "rematrícula em N dias" e de aluno inativo.
- **Cadastro manual de aluno:** nome, nascimento, gênero, dados do responsável (nome/telefone/e-mail),
  nível, turma — cria o registro do aluno **e** a matrícula (`enrollments`) numa única operação lógica
  (RPC `create_student_with_enrollment`, transacional).
- **Importação em planilha** com detecção automática de formato:
  1. Modelo próprio da plataforma (cadastro em massa);
  2. Exportação do ERP Pacto, com **reconciliação** (compara o que já existe e classifica cada linha em
     criar / desativar / sem mudança / ignorar, com **modo simulação (dry-run)** antes de aplicar);
  3. Planilha de exclusão em massa (coluna "Ação" = "EXCLUIR").
- **Relatórios exportáveis:** frequência (PDF), progressões de nível (PDF), alunos ativos (PDF), alunos
  excluídos (Excel).
- **Gestão de turmas:** CRUD de turma (nome, nível, professor responsável, capacidade, raia da piscina,
  grade de horários semanais, coordenadores designados), desativação de turma, matrícula/desmatrícula de
  aluno, painel de "alunos aguardando troca de turma" (quando o nível do aluno diverge do nível da turma
  atual) com fluxo de realocação assistido.
- **Ficha do aluno:** dados pessoais; dados do responsável (ocultos para o professor — ver
  `canSeeStudentPrivateData`); data de matrícula/rematrícula; histórico de avaliações com download do
  PDF de cada uma; histórico de frequência por bimestre; linha do tempo de progressões de nível;
  observações internas.
- **Turmas "especiais" (holding classes):** cada escola tem turmas de retenção fixas —
  "Aguardando distribuição", "Excluídos", "Inativos" (e as variantes para o público adulto) — que servem
  de vitrine para alunos que precisam de ação humana antes de entrar numa turma normal.
- **Ciclo de vida do aluno inativo:** aluno desativado (manualmente ou pela reconciliação do ERP) vai
  para a turma "Inativos"; se ninguém o realocar em 6 meses, uma rotina diária apaga o registro (e, em
  cascata, todo o histórico ligado a ele — matrículas, presenças, avaliações). Isso é uma decisão de
  produto explícita (retenção de dado por tempo limitado), não um bug — mas **precisa ser parametrizável
  por tenant** num white label (retenção de dado é frequentemente definida por contrato/LGPD do cliente).

## 3.4 Agenda e chamada ("Maré do Dia")
- Agenda semanal/diária em grade de 30 minutos, com filtro por período do dia, busca e navegação entre
  semanas.
- Mapa de ocupação: turmas cheias / com vagas / vagas em aberto, agregado por nível.
- Painel lateral (drawer) da turma: capacidade, vagas restantes, horários, lista de alunos matriculados.
- **Fazer chamada:** todos os alunos marcados como presentes por padrão; alterna presença/ausência por
  aluno; grava sessão de aula + presenças (idempotente — refazer a chamada do mesmo dia/horário
  sobrescreve em vez de duplicar).
- **Relatório de frequência** (semanal/mensal) com indicador visual (semáforo) e alerta de faltas
  consecutivas, exportável em PDF.

## 3.5 Avaliação pedagógica e progressão de nível ("Portal de Nível")
Este é o motor pedagógico/gamificado do produto:

- **Períodos de avaliação:** cada escola tem um período ativo por vez (bimestre, por exemplo); criar um
  novo período encerra o anterior.
- **Fluxo de status da avaliação:** não avaliado → rascunho → enviado → aguardando aprovação → aprovado
  / rejeitado → concluído. Filtros por turma/status/nome; ação contextual muda conforme o status
  (Avaliar / Continuar / Aprovar / Ver / Refazer).
- **Painéis de fila:** aguardando aprovação, aguardando promoção de nível, rascunhos pendentes,
  avaliações enviadas (visão do professor).
- **Ficha de avaliação:** pontuação por competência específica do nível (3 graus: Em Desenvolvimento =
  1pt, Desenvolvido Bem = 2pts, Desenvolvido Muito Bem = 4pts), pontuação de frequência (0/10/15/20 pts
  conforme faixa de presença no período), 2 notas de atitude (escala 0/1/5/10/20), campo de observações;
  o sistema calcula pontuação total, percentual e a **fase de evolução (1, 2 ou 3)** dentro do nível.
- **Aprovação:** quem aprova pode ser o próprio professor autor (decisão de produto confirmada — ver
  `analise/02-funcionamento/decisoes-de-negocio.md`, item A1) ou coordenador/gestor; rejeitar exige
  motivo obrigatório e notifica o avaliador. Aprovar fase 3 gera e armazena o PDF da avaliação e pode
  promover o aluno de nível.
- **Promoção de nível:** quando aprovada por coordenador/gestor, promove imediatamente e oferece
  realocação de turma; quando auto-aprovada por um professor, fica pendente de confirmação por
  coordenador/gestor (mudar aluno de turma é privilégio de gestão, não de quem avaliou).
- **PDF da avaliação:** gerado sob demanda (`jsPDF`, paisagem), com histórico acessível pela ficha do
  aluno.

## 3.6 Conteúdo — "Câmara dos Desafios"
Biblioteca de conteúdo recreativo/motivacional para os alunos e famílias, organizada em pastas:
- Duas categorias: Desafios Mágicos e Campanhas.
- Cada pasta tem título, descrição, faixa etária, mês/ano de referência, capa e status
  publicado/rascunho.
- Materiais dentro da pasta: vídeo (por URL — YouTube/Drive/link direto) ou PDF (upload), com opção de
  permitir download.
- Único módulo acessível ao papel `licenciado`.

## 3.7 Conteúdo pedagógico — "Biblioteca Encantada" (4 abas)
O módulo de capacitação e material de apoio para a equipe pedagógica:

1. **Biblioteca & Videoteca:** pastas por nível/mascote, busca global por título, duas categorias (Plano
   de Aula / Agenda Pedagógica).
2. **Ferramentas:** calendário mensal (12 PDFs, um por mês), checklists por nível, template de plano de
   aula, downloads avulsos.
3. **Atualização:** pastas de "novidades"/atualização de metodologia, com os mesmos materiais
   (vídeo/PDF).
4. **Certificação:** trilha de capacitação **sequencial com desbloqueio progressivo** — módulos com
   aulas (vídeo/PDF), quiz de encerramento de módulo (nota mínima para desbloquear o próximo), barra de
   progresso e carga horária acumulada, e **emissão de certificado em PDF** (com CPF do aluno-professor
   e código de referência único) ao concluir a trilha, armazenado em bucket privado com link assinado
   temporário.

Toda a biblioteca tem um seletor **Crianças / Adultos** (audiência) — a infraestrutura de dados já
suporta conteúdo para público adulto (`audience` em várias tabelas), mas o lançamento comercial dessa
linha está deliberadamente pausado (ver decisão de produto A3 em `decisoes-de-negocio.md`) — relevante
para um white label decidir habilitar por tenant.

⚠️ **Ponto de atenção arquitetural para a v2 (não repetir):** hoje a correção do quiz acontece **no
navegador**, com o gabarito (`is_correct`) chegando ao cliente — permite forjar aprovação e certificado.
Na reconstrução, a correção do quiz **deve rodar no servidor**, e o cliente nunca deve receber a
resposta certa antes de responder.

## 3.8 Administração de rede — "Guardiões do Reino"
Módulo com três audiências dentro da mesma rota:

- **Admin, sem escola selecionada (visão de rede):** lista de todas as Escolas e Licenciados, busca,
  **pausar/reativar** uma escola-cliente, **criar escola ou licenciado novo** — fluxo que inclui criar o
  gestor, geocodificar o endereço por CEP, gerar senha temporária e criar automaticamente as turmas de
  retenção padrão (Aguardando distribuição / Excluídos / Inativos) para a escola nova.
- **Manager (visão da própria escola):** métricas da equipe, busca/filtro de membros, **pré-cadastrar**
  novo membro (coordenador/professor, podendo vincular a múltiplas escolas de uma vez), editar/cancelar
  pré-cadastro, copiar o código de convite, gerar código de redefinição de senha, editar configurações do
  membro (`sees_all_classes`, `attends_adults`).
- **Mural do Reino (todos os papéis com acesso ao módulo):** feed social interno por mês — publicar
  (texto + imagem), curtir, comentar. É o único canal de comunicação assíncrona nativo da plataforma.

## 3.9 Configuração da escola — "Núcleo do Reino" (manager/admin)
- Identidade básica da escola (nome, cidade, UF).
- Gestão de **períodos de avaliação** (criar — o que encerra o período anterior — e encerrar
  manualmente).
- Preferências de notificação (toggles) — ver ressalva em `06-seguranca-licoes-aprendidas.md`/achados de
  funcionamento sobre isso ainda não estar conectado a um motor de notificação de fato.
- Cartão de **integração com ERP externo** (ver `05-integracoes-externas.md`).

## 3.10 Funcionalidades transversais
- **Notificações em tempo real** (Supabase Realtime): 27 tipos catalogados (avaliação enviada/aprovada/
  rejeitada/atrasada, aluno criado, alunos importados, baixa frequência de aluno/turma, sequência de
  faltas, fase 3 atingida, progressão de nível, módulo concluído, certificado emitido, publicações no
  mural, convite/entrada de membro, período de avaliação iniciando/terminando, matrícula a vencer, etc.)
  — cada tipo tem ícone e cor próprios; marcar como lida (individual ou "marcar todas").
- **Seletor de escola ativa** (para usuários com múltiplos vínculos) na barra superior.
- **Menu de perfil**, **sidebar retrátil** com badge de contagem de avaliações pendentes.
- **Toasts** de feedback (`sonner`) em toda ação de escrita.

## 3.11 O que fica de fora do escopo funcional atual (gaps conhecidos, úteis para o roadmap do white label)
- Não há **cobrança/billing** nativo — não existe conceito de plano, assinatura ou limite de uso por
  cliente. Um white label comercial precisa adicionar essa camada (ver `09-multi-tenancy-e-whitelabel-gaps.md`
  e `11-roadmap-de-construcao.md`).
- Não há **API pública** documentada para integração de terceiros além do fluxo específico com a Pacto.
- Não há **app mobile** nem PWA — é uma aplicação web responsiva (ver seção 6 do `AGENTS.md` do
  código-fonte sobre a estratégia de responsividade via `style` inline).
- Não há **motor de notificação por e-mail/SMS/WhatsApp** — hoje é só realtime in-app.
