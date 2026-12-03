# Escopo funcional

> **Fonte da verdade:** orçamento nº 2026-11-001 (`docs/guia-whitelabel/orcamento-plataforma-white-label.pdf`).
> O que não está no orçamento não está no escopo, mesmo que exista no Reino de Azulia.
>
> O catálogo do Azulia (`docs/guia-whitelabel/03-modulos-e-funcionalidades.md`) serve só como
> **referência de comportamento** de cada módulo. Elementos próprios do Azulia (mascotes, a metáfora
> "Reino", regras específicas de natação) **não entram** até decisão explícita de trazê-los (seção 5).
>
> Última revisão: 2026-12-03.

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
nome do produto e **rótulos de módulo**. O mecanismo está em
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

Nenhuma delas tem linha própria na tabela de escopo do orçamento. **Confirmar com o cliente** que
fazem parte desta entrega.

## 4. Fora do escopo

Do orçamento (podem ser orçados à parte):

- Cobrança e planos dentro da plataforma (gateway de pagamento, assinaturas e limites de uso).
- Cadastro self-service de clientes.
- E-mail transacional e notificações por SMS/WhatsApp.
- Aplicativo nativo publicado nas lojas.
- Integrações novas com ERP.
- Custos de infraestrutura e domínios.

## 5. O que existe no Azulia e não entra (até decisão em contrário)

| Elemento do Azulia | Motivo |
|---|---|
| Mascotes por nível e gamificação | Identidade da marca Azulia |
| Nomes de módulo da metáfora "Reino" | Identidade da marca Azulia. Aqui os nomes são neutros, e o cliente pode renomeá-los pelos rótulos de módulo |
| Papel `licenciado` e a "Câmara dos Desafios" (conteúdo para alunos e famílias) | Fora da lista de papéis do orçamento |
| Regras de natação (raia da piscina, separação de público criança/adulto, filtro "o que é natação" nas integrações) | Específicas do vertical do Azulia |
| Mapa do Brasil com geocodificação por CEP no dashboard | Não citado no orçamento |
| Exclusão definitiva de aluno inativo após 6 meses | Política de retenção do Azulia. Aqui seria parâmetro por cliente, ainda sem definição |

Trazer qualquer um desses é decisão de produto, registrada aqui quando for tomada.

## 6. A definir

| Ponto | Onde impacta |
|---|---|
| Vocabulário e regras do mergulho: o que é "nível", "turma" e "aula" para uma escola ou operadora de mergulho | Alunos e turmas, agenda, avaliação |
| Modelo de pontuação da avaliação: fixo para todos ou configurável por cliente | Avaliação pedagógica |
| Formatos de planilha aceitos na importação, além do modelo próprio | Alunos e turmas |
| Onde o aluno cai quando entra por importação ou integração (o Azulia usa turmas de espera) | Alunos e turmas, integrações |
| Tecnologia do tempo real (a API é .NET, sem o Realtime do Supabase no navegador) | Notificações |
| Identidade visual do produto-base | Tema padrão (doc 08) |
