# 06 · Lições de segurança (aplicar desde o primeiro commit da v2)

> Fonte: `analise/01-seguranca/correcoes-aplicadas.md`, `analise/02-funcionamento/funcionamento.md` §4,
> `codigo-fonte/plataformaazulia/AGENTS.md` §2 e §5. A plataforma atual já passou por uma auditoria de
> segurança real (com prova dinâmica de vários achados) e por rodadas de correção. Este documento
> converte "o que foi encontrado quebrado" em **regras de construção** para não reintroduzir os mesmos
> defeitos na versão white label — que terá **mais clientes** e portanto mais superfície de dano por
> vazamento entre tenants.

## Regra-mestra

> **"O que a tela esconde, o banco também tem que recusar."**
> Toda autorização real vive no RLS (ou em `createServerFn` com revalidação de identidade contra o
> banco). Componente React só reflete o que o servidor permite — nunca é a única barreira.

A causa raiz de ~2/3 dos achados de funcionamento e boa parte dos de segurança da auditoria foi exatamente
o inverso disso: regra de autorização implementada só no cliente, ou implementada em 2-3 lugares
(helper de UI, RLS, comentário no código) que **divergiam entre si**.

## 10 regras derivadas de incidentes reais (não regredir)

| # | Regra | Nasceu de | Como aplicar na v2 |
|---|---|---|---|
| R1 | Segredo nunca fica em coluna legível por `anon`/`authenticated` — só `service_role` | Um `teacher` conseguiu ler o `reset_token` de colegas via API e tomar a conta do gestor (takeover confirmado dinamicamente) | Toda coluna de segredo/token nasce com `REVOKE SELECT/UPDATE/INSERT (coluna) FROM anon, authenticated` explícito — não confie só na policy de linha |
| R2 | Bucket novo nasce **privado**, com limite de tamanho, MIME permitido e as 4 policies (SELECT/INSERT/UPDATE/DELETE) escopadas por tenant. Leitura por `createSignedUrl`, nunca `getPublicUrl` | Uma conta sem escola alguma listou pastas de 14 escolas e fez upload num bucket sem policy de DELETE (lixo irremovível) | Grave sempre o **caminho** do arquivo no banco, nunca a URL pública — isso é o que permite tornar um bucket privado depois sem quebrar nada |
| R3 | `INSERT` sempre com `WITH CHECK` amarrando o registro ao tenant do autor — nunca `WITH CHECK (true)` | Policy de notificação aceitava qualquer usuário autenticado inserindo notificação para qualquer `user_id` | Todo `WITH CHECK` deve provar que o recurso criado pertence a uma escola/tenant do próprio usuário |
| R4 | Escrita sensível escopada por **autoria ou papel**, não só por "é membro da mesma escola" | Qualquer membro de uma escola podia alterar nota, status e observações de avaliação de aluno de colega | Ao desenhar policy de UPDATE, pergunte sempre "qualquer membro, ou só quem criou / quem tem papel de gestão?" |
| R5 | Resultado e permissão calculados **no servidor** — o cliente nunca recebe o que não pode ver | Gabarito do quiz de certificação ia para o navegador e a nota era calculada lá — auto-aprovação e certificado forjável em minutos | Toda correção/pontuação que define aprovação/certificado roda em RPC ou server function; o cliente só manda a resposta, nunca recebe a chave |
| R6 | A fronteira de acesso vive no RLS; a tela só esconde — e o que a tela oferece, o banco tem que aceitar (as duas direções do erro) | Escola pausada e papel `licenciado` restrito só no client (RLS não sabia disso); e o inverso — UI liberava ação para coordenador que o RLS recusava | Toda vez que uma tela ganha uma condição de acesso nova, replicar a mesma condição na policy correspondente no mesmo commit |
| R7 | Função nova roda com `search_path` fixo e volatilidade explícita (`STABLE`/`VOLATILE` correto); trigger com `EXECUTE` revogado de quem não precisa | `search_path` mutável é vetor de sequestro de função SECURITY DEFINER | Todo `CREATE FUNCTION` novo declara `SET search_path = public` (ou equivalente) e a volatilidade certa desde a primeira versão |
| R8 | Cabeçalhos HTTP (`public/_headers` ou equivalente) não afrouxam por padrão — toda origem nova (fonte, CDN, embed) se adiciona **conscientemente**, com CSP e X-Frame-Options desde o dia 1 | Front sem CSP nem X-Frame-Options durante boa parte do desenvolvimento inicial | Definir a política de cabeçalhos junto com o primeiro deploy, não como retrofit |
| R9 | Cadastro público fica **fechado** por padrão (`disable_signup`); quem entra é sempre por convite | Enquanto o self-signup ficou aberto, qualquer pessoa da internet virava `authenticated` e podia explorar tudo que dependesse só de "estar logado" — foi classificado como a correção de maior alavancagem de toda a auditoria | Deixe o signup público desligado por padrão em todo tenant novo; se algum plano comercial exigir self-signup, isso é uma decisão explícita e isolada, não o padrão |
| R10 | Consulte as `CHECK`/`UNIQUE` do banco **antes** de escrever a tela que grava naquela tabela | Sete defeitos distintos vieram de UI que permitia um valor que o banco rejeitava (ou não rejeitava um valor que deveria) | Gerar tipos TypeScript a partir do schema (`supabase gen types typescript`) e validar no formulário com o mesmo enum/`CHECK` do banco — nunca reescrever a regra à mão em dois lugares |

## Duas armadilhas específicas do Postgres/Supabase (custaram incidente real)

1. **Nunca revogar `EXECUTE` de uma função usada dentro de uma policy.** A expressão de uma policy roda
   com o privilégio de **quem consulta**, então revogar `EXECUTE` de `anon`/`authenticated` numa função
   helper de RLS derruba a policy inteira (`42501: permission denied for function`) — chegou a derrubar
   35 policies por ~1 hora em produção. As funções helper de escopo (equivalentes a
   `is_azulia_admin`/`get_my_role`/`get_my_school_ids` na v2) **têm** que continuar executáveis por
   `anon`/`authenticated`; os warnings do advisor sobre isso são esperados, não regressão.
2. **`REVOKE SELECT (coluna)` não funciona sozinho.** O privilégio concedido no nível da **tabela** vale
   para todas as colunas. Para esconder uma coluna específica: revogue no nível da tabela e reconceda
   coluna a coluna — e note que a lista de colunas se liga a **um privilégio por vez**
   (`GRANT SELECT, INSERT, UPDATE (cols)` concede SELECT/INSERT de tabela inteira e só UPDATE por
   coluna).
3. **Supabase concede `EXECUTE` a `anon`/`authenticated` por padrão em função nova**, mesmo sem
   `GRANT` explícito no seu SQL. `REVOKE EXECUTE ... FROM PUBLIC` não é suficiente para uma função que
   toca segredo — confira o grant efetivo (achado real: `pacto_get_credential` devolvia uma chave de
   API em claro para chamada sem login, porque só o `REVOKE FROM PUBLIC` tinha sido aplicado).

## Problema estrutural sem solução por RLS — decidir a arquitetura na v2, não remendar depois

**RLS filtra linha, não coluna.** Se uma tabela mistura dado sensível (CPF, telefone, data de
nascimento) com dado que todo colega de escola precisa ler (nome, avatar), não existe policy que
esconda só a coluna sensível sem também esconder do próprio dono ou exigir uma segunda tabela/view.
**Decisão de arquitetura para a v2:** separar dado de identificação básica (visível a todo membro da
escola) de dado sensível/PII (visível só ao próprio usuário e a papéis de gestão) em tabelas ou views
diferentes, desde o desenho inicial do schema — refatorar isso depois que o produto tem clientes reais
é caro (é exatamente o estado em que a Azulia está hoje, adiado por ser "severidade baixa, mas caro de
corrigir depois").

## Decisões de negócio que são risco aceito conscientemente — não "corrigir" por conta própria, mas revisitar no desenho do white label

Estas são escolhas explícitas do dono do produto atual, registradas para não serem confundidas com
descuido — mas que um white label comercial, com clientes diferentes e possivelmente requisitos de
compliance diferentes, deveria tornar **configuráveis por tenant** em vez de fixas para toda a
plataforma:

- **Senha padrão compartilhada** para toda conta nova/resetada (mitigada por exigir troca no primeiro
  login, mas essa exigência hoje só é aplicada no cliente). Um white label deveria permitir o tenant
  escolher entre "senha padrão + troca obrigatória" e "senha aleatória enviada por canal seguro".
  **Se optar por manter senha padrão em algum plano, exigir de fato a troca no servidor** (bloquear
  chamadas autenticadas até `must_change_password=false`), não só no client.
- **Buckets de conteúdo público** (biblioteca/desafios/mural) — aceitável para um app de conteúdo
  institucional, mas questionável se o tenant lida com imagens de menores de idade sob um regime de
  proteção de dados mais estrito. Desenhar o white label já usando `createSignedUrl` desde o dia 1 evita
  ter que migrar depois (como a Azulia precisa fazer agora).
- **Proteção contra senha vazada (HIBP) e MFA para admin** — hoje desligadas/inexistentes. Num produto
  vendido a múltiplos clientes, isso deveria ser o padrão de fábrica, não uma opção a ativar depois.

## Checklist de lançamento de tenant (derivado desta seção)

Antes de um cliente novo entrar em produção no white label, confirmar:
- [ ] Self-signup desligado (ou explicitamente decidido como aberto, por plano)
- [ ] RLS testado por impersonação de cada papel (não só leitura de código)
- [ ] Nenhum segredo do tenant (API key de integração, credencial de pagamento) em coluna legível por
      `anon`/`authenticated`
- [ ] Buckets do tenant nascem privados com política de tamanho/MIME
- [ ] MFA disponível (e recomendado) para o papel de administrador do tenant
