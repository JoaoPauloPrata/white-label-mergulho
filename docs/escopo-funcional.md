# Escopo funcional

> **Fonte da verdade:** orçamento nº 2026-11-001 (`docs/guia-whitelabel/orcamento-plataforma-white-label.pdf`).
> Funcionalidades do Azulia fora do orçamento entram por decisão de 2026-12-05 (seções 5 e 8).
>
> O catálogo do Azulia (`docs/guia-whitelabel/03-modulos-e-funcionalidades.md`) serve só como
> **referência de comportamento** de cada módulo. A identidade da marca Azulia (mascotes, a metáfora
> "Reino", cores e ilustrações) **não entra**; regras específicas de natação viram configuração
> genérica (seções 5, 7 e 8).
>
> Última revisão: 2026-12-08.

## 1. Objeto

Plataforma SaaS **white label** de gestão de escolas. Cada cliente opera com **marca, cores, logo e
domínio próprios** sobre uma única base de código, com **dados isolados entre clientes**.

### Termos

| Termo | Significado |
|---|---|
| Plataforma | Este produto, operado por nós |
| Cliente (tenant) | Quem contrata o white label e tem marca e domínio próprios. Tem uma ou mais escolas |
| Escola | Unidade operacional do cliente, com alunos, turmas e equipe |

## 2. Escopo incluído

Cada item abaixo corresponde a uma linha do orçamento. "Ref. Azulia" aponta onde está descrito como o
Azulia fazia, para consulta.

### 2.1 Fundação de segurança e desempenho

- Isolamento real entre clientes e entre escolas: todo dado de cliente tem `tenant_id`, e todo acesso
  filtra pelo tenant resolvido no servidor, nunca por valor enviado pelo navegador (skill
  `clean-architecture-dapper`, seção Multi-tenancy).
- RLS habilitado em todas as tabelas, para que nada fique exposto pela API pública do Supabase.
- Correção, já no desenho, dos achados da auditoria do Azulia (docs 06 e 07 do guia), traduzidos para
  esta stack.
- Índices nas colunas pivô, começando por `tenant_id`.
- Segredos por cliente (credenciais de integração) guardados no Vault, nunca em coluna legível.

### 2.2 Camada de tenant e marca

Cadastro de clientes com identidade visual própria: paleta, tipografia, logo, favicon, imagem de login,
nome do produto, **rótulos de módulo** e **vocabulário** (os termos do domínio, como aluno, turma,
nível e aula; ver seção 6). O mecanismo está em
`docs/guia-whitelabel/08-identidade-visual-design-tokens.md`. A identidade do produto-base ainda não
está definida.

### 2.3 Tema em tempo de execução

Tokens de design carregados por cliente, em vez de CSS fixo, aplicados **já no primeiro carregamento**
(sem flash da marca errada). Doc 08, seção 8.

### 2.4 Domínio por cliente

Resolução do cliente pelo host da requisição: subdomínio da plataforma ou domínio próprio do cliente
via CNAME.

### 2.5 Papéis e permissões

| Papel | Alcance |
|---|---|
| Administrador da plataforma | Todos os clientes. Cria e suspende clientes |
| Administrador do cliente | Todas as escolas de um cliente |
| Gestor | Uma escola |
| Coordenador | As turmas que supervisiona |
| Professor | As próprias turmas |

As regras valem **no servidor** (API e isolamento por tenant no banco), não só na tela. Esconder um botão
nunca é a única proteção. Ref. Azulia: doc 02.

### 2.6 Módulos da plataforma

#### Dashboard por papel
Uma tela com conteúdo diferente para cada papel, filtrada por período. Indicadores da rede (admin), da
escola (gestor), das turmas supervisionadas (coordenador) e das próprias turmas (professor).
Ref. Azulia: 03 §3.2.

#### Alunos e turmas, com importação de planilhas
- Cadastro de aluno com matrícula numa turma, em uma operação só.
- Turmas: cadastro, professor responsável, capacidade, grade de horários, coordenadores, desativação,
  matrícula e desmatrícula.
- Ficha do aluno: dados pessoais, responsável (oculto para o professor), histórico de avaliações,
  frequência e progressões.
- Importação de planilha com prévia (simulação) antes de aplicar.
- Ref. Azulia: 03 §3.3.

#### Agenda e chamada
- Agenda semanal e diária das turmas, com ocupação e vagas.
- Chamada da aula. Refazer a chamada do mesmo dia e horário sobrescreve em vez de duplicar.
- Relatório de frequência com alerta de faltas consecutivas.
- Ref. Azulia: 03 §3.4.

#### Avaliação pedagógica com progressão de nível
- Níveis, com competências avaliadas por nível.
- Períodos de avaliação (um ativo por escola).
- Fluxo de status da avaliação, com aprovação e rejeição com motivo.
- Promoção de nível e realocação de turma (mudar aluno de turma é ação de gestão).
- PDF da avaliação.
- Ref. Azulia: 03 §3.5. O modelo de pontuação do Azulia (graus, pontos, fases 1–3) **não** é
  premissa: ver seção 6.

#### Biblioteca de conteúdo e trilha de certificação
- Biblioteca de materiais (vídeo por URL, PDF) organizada em pastas, com busca.
- Trilha de certificação da equipe: módulos sequenciais com desbloqueio, quiz **corrigido no servidor**
  (o gabarito nunca chega ao navegador), carga horária e certificado em PDF com código único, guardado
  em storage privado com link temporário.
- Ref. Azulia: 03 §3.7.

#### Equipe, convites e mural
- Pré-cadastro de membro (coordenador, professor) com convite e vínculo a uma ou mais escolas.
- Redefinição de senha e troca obrigatória no primeiro acesso.
- Mural interno: publicação (texto e imagem), curtidas e comentários.
- Ref. Azulia: 03 §3.8 e doc 02 §5.

#### Configurações da escola
Dados da escola, períodos de avaliação, preferências de notificação e a configuração de integração.
Ref. Azulia: 03 §3.9.

#### Notificações em tempo real
Notificações dentro da plataforma, com marcar como lida (uma ou todas). O catálogo de tipos é definido
por módulo conforme forem construídos. Ref. Azulia: 03 §3.10.

### 2.7 Aplicativo PWA

Instalável no celular e no computador pelo navegador, com **nome, ícone e cores de cada cliente**
(manifest gerado por tenant) e layout responsivo em todas as telas.

### 2.8 Provisionamento de clientes

O administrador da plataforma cria um cliente novo, que já nasce com uma escola, um gestor e a marca
padrão.

### 2.9 Entrega e implantação

Publicação em produção e repasse do código e da documentação:

| Peça | Onde |
|---|---|
| Banco PostgreSQL e storage | Supabase |
| Frontend Next.js | Vercel |
| API .NET | Fly.io |

## 3. Integrações com ERP

O orçamento exclui só as **integrações novas**. As que já existem no Azulia entram, adaptadas às regras
deste repositório:

| Integração | Situação |
|---|---|
| Pacto | Código de referência em `reference/plataforma-azulia/` |
| EVO (W12) | Código de referência em `reference/azulia-integracao-evo/` |
| Tecnofit | Idem |
| Next Fit | Idem (só cadastro, sem catraca) |

Nenhuma delas tem linha própria na tabela de escopo do orçamento. **Decisão de 2026-12-08:** as quatro
fazem parte desta entrega (tarefas 120 a 126).

## 4. Fora do escopo

Do orçamento (podem ser orçados à parte):

- Cobrança e planos dentro da plataforma (gateway de pagamento, assinaturas e limites de uso).
- Cadastro self-service de clientes.
- E-mail transacional e notificações por SMS/WhatsApp. Se o e-mail entrar no futuro, os textos usam o
  vocabulário do cliente (018).
- Aplicativo nativo publicado nas lojas.
- Integrações novas com ERP.
- Custos de infraestrutura e domínios.

## 5. O que existe no Azulia e não entra

**Decisão de 2026-12-05:** toda **funcionalidade** do Reino de Azulia existe no white label, com nome
neutro e sem a identidade visual de lá. O que fica de fora é só o que é **identidade da marca Azulia**:

| Elemento do Azulia | Motivo |
|---|---|
| Mascotes por nível, gamificação visual e o personagem Speck | Identidade da marca Azulia |
| Nomes de módulo da metáfora "Reino" | Identidade da marca Azulia. Aqui os nomes são neutros (seção 7), e o cliente pode renomeá-los pelos rótulos de módulo |
| Cores, fontes, ilustrações e cenas (oceano, bolhas) do Azulia | Identidade da marca Azulia |

Os itens que antes estavam listados aqui como "não entram" viraram funcionalidade genérica (seção 8).

## 6. A definir

### Decididos

| Data | Ponto | Decisão | Tarefas |
|---|---|---|---|
| 2026-12-08 | Integrações com ERP (seção 3) | Pacto, EVO, Tecnofit e Next Fit entram nesta entrega | 120–126 |
| 2026-12-08 | Vocabulário e regras do mergulho | Não há vocabulário nem regra própria de mergulho. O produto é **genérico** (gestão de escolas), com termos neutros por padrão, e **cada cliente pode personalizar o vocabulário** (aluno, turma, nível, aula etc.), além dos rótulos de módulo. Vale também para PDFs e e-mails | 018, 013, 040, 041, 060, 070 |
| 2026-12-08 | PDFs (avaliação e certificado) | Há um modelo padrão do produto, personalizável por cliente | 019, 074, 084 |

### Em aberto

| Ponto | Onde impacta |
|---|---|
| Modelo de pontuação da avaliação: fixo para todos ou configurável por cliente | Avaliação pedagógica |
| Formatos de planilha aceitos na importação, além do modelo próprio | Alunos e turmas |
| Onde o aluno cai quando entra por importação ou integração (o Azulia usa turmas de espera) | Alunos e turmas, integrações |
| Tecnologia do tempo real (a API é .NET, sem o Realtime do Supabase no navegador) | Notificações |
| Identidade visual do produto-base | Tema padrão (doc 08) |

## 7. Correspondência de nomes com o Azulia

O nome do módulo é o da coluna "White label" (padrão do produto); cada cliente pode renomear pelos
rótulos de módulo (2.2). Os termos do domínio (aluno, turma, nível, aula, local, público...) seguem a
mesma ideia: padrão neutro, personalizável por cliente pelo vocabulário (tarefa 018).

| Azulia | White label | O quê |
|---|---|---|
| Reino Central | Painel | Dashboard por papel |
| Pequenos Azulianos | Alunos e turmas | Cadastro, turmas, ficha, importação, relatórios |
| Maré do Dia | Agenda | Agenda de aulas, ocupação e chamada |
| Portal de Nível / Jornada de Evolução | Avaliações | Avaliação pedagógica e progressão de nível |
| Biblioteca Encantada | Biblioteca | Materiais da equipe e trilha de certificação |
| Câmara dos Desafios | Conteúdo para famílias | Desafios e campanhas para alunos e famílias |
| Guardiões do Reino | Equipe | Membros, convites e, para o administrador, escolas |
| Mural do Reino | Mural | Publicações internas |
| Núcleo do Reino | Configurações | Configurações da escola |
| Licenciado | Licenciado | Escola parceira que só acessa o conteúdo para famílias |
| Raia (da piscina) | Local | Onde a turma acontece |
| Crianças / Adultos | Público | Segmento de público da turma, do conteúdo e do membro |
| Speck (selo de neurodivergência) | Selo de atenção especial | Aluno que exige atenção maior |
| Turmas "Aguardando distribuição / Excluídos / Inativos" | Turmas de espera | Mesma função, nomes configuráveis |
| Filtro "o que é natação" nas integrações | Filtro de modalidade | Quais planos/modalidades do ERP viram aluno da escola |

## 8. Funcionalidades do Azulia além das linhas do orçamento

Trazidas pela decisão de 2026-12-05. Não têm linha própria no orçamento: **confirmar com o cliente se
entram no preço atual ou se são orçadas à parte**. Cada uma tem tarefa em `tarefas/`.

| Funcionalidade | Tarefa |
|---|---|
| Completar perfil (CPF, telefone, nascimento) | 024 |
| Turmas de espera e painel de alunos aguardando alocação | 042, 044 |
| Rematrícula com alerta de vencimento | 047 |
| Selo de atenção especial (aluno neurodivergente) | 048 |
| Exclusão em massa por planilha | 050 |
| Relatórios exportáveis (frequência, progressões, ativos, excluídos) | 051 |
| Ciclo do aluno inativo com retenção configurável por cliente | 052 |
| Seções Ferramentas e Atualizações da biblioteca | 081 |
| Conteúdo para famílias (desafios e campanhas) | 085 |
| Papel e escola licenciada | 086 |
| Mapa das escolas com geocodificação por CEP | 105 |
| Presença automática pela catraca | 126 |
| Público configurável (no lugar de criança/adulto) e local da turma | 041 |
