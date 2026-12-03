# 11 · Roadmap sugerido de construção

> Síntese acionável dos documentos 01–10. Ordem pensada para nunca depender de algo que ainda não foi
> construído, e para adiar o trabalho mais caro (billing, provisionamento self-service) para depois de o
> núcleo multi-marca estar validado com clientes reais.

## Fase 0 — Decisões que travam tudo o resto (antes de escrever código)

1. **Herdar código ou reescrever?** Decidir, módulo a módulo, se a v2 parte do código-fonte atual
   (`codigo-fonte/plataformaazulia`) como fork, ou se é um projeto novo que reaproveita só o desenho
   (schema, regras de negócio, catálogo de telas). Ver `01-visao-geral-e-stack.md` para o inventário do
   que existe.
2. **Estratégia de isolamento de tenant:** A (banco compartilhado), B (projeto por tenant) ou C
   (híbrido) — decisão de `09-multi-tenancy-e-whitelabel-gaps.md` §3.2. Recomendação: A para o MVP.
3. **Escopo de generalização de marca:** vale a pena manter a metáfora "Reino" como um tema **opcional**
   entre outros, ou o produto passa a ser neutro por padrão e a Azulia vira só o primeiro tenant? Ver
   `08-identidade-visual-design-tokens.md` §6.
4. **Modelo comercial do white label:** quem são os clientes — donos de rede de escolas de natação
   (mesmo vertical de hoje) ou qualquer negócio de aulas/cursos com turma+professor+aluno (vertical mais
   ampla)? Isso decide se a modelagem pedagógica (níveis, mascotes, competências) é o produto central ou
   um "plugin" de vertical.

## Fase 1 — Fechar a fundação de segurança e desempenho (pré-requisito, não opcional)

Antes de multiplicar tenants sobre a base atual, aplicar o essencial de `06-seguranca-licoes-aprendidas.md`
e `07-desempenho-licoes-aprendidas.md`:
- RLS completo (escola pausada bloqueia de verdade, papel `licenciado` restrito no banco, escrita de
  avaliação/notificação escopada corretamente).
- Funções de RLS `STABLE` + índices nas colunas pivô (`school_id`, `user_id`, `is_active`).
- Correção do achado de higiene de segredo do `.env` (ver `10-infraestrutura-e-variaveis-de-ambiente.md` §3).
- `.env`/segredo nunca versionado; segredo por tenant sempre no Vault.

**Por quê primeiro:** qualquer lacuna aqui, multiplicada por N clientes de negócio (não só N escolas de
um cliente), é um incidente de confiança entre clientes diferentes — o pior tipo de incidente para um
produto white label vender a outras empresas.

## Fase 2 — Camada de tenant e branding (o que faz virar "white label" de fato)

1. Criar `tenants` + `tenant_branding` + escopar `organizations` a um `tenant_id`
   (`09-multi-tenancy-e-whitelabel-gaps.md` §3.1).
2. Middleware/SSR de resolução de tenant por domínio (§3.3 do mesmo documento).
3. Migrar tokens de tema de CSS estático para dado carregado em runtime a partir do `tenant_branding`
   (`08-identidade-visual-design-tokens.md` §8).
4. Papel `azulia_admin` (global) vira `tenant_admin` (escopado a um tenant) + um novo papel
   `platform_admin` (o dono do software white label, acima de todos os tenants) — só este último enxerga
   todos os tenants.
5. Provisionamento manual de tenant novo (ainda por um operador do time do white label, sem
   self-service) — reaproveitar o fluxo de criação de escola já existente (`createSchoolWithManager`),
   estendido para criar o tenant + branding padrão.

## Fase 3 — Validar com 2-3 clientes piloto de marcas diferentes

Antes de investir em self-service e billing, rodar o produto com um punhado de clientes reais, cada um
com sua marca, para validar:
- O mecanismo de resolução de domínio/tema funciona em produção (certificado TLS, cache de CDN por
  tenant, etc.).
- Nenhum dado vaza entre tenants (repetir os testes de impersonação por papel da auditoria original,
  agora também **entre tenants diferentes**, não só entre escolas do mesmo tenant).
- O catálogo de módulos (`03-modulos-e-funcionalidades.md`) atende o pitch de vendas sem gambiarra por
  cliente (se cada cliente pedir uma customização funcional própria, é sinal de que falta um mecanismo
  de configuração genérico, não um fork por cliente).

## Fase 4 — Billing, planos e self-service (só depois da Fase 3 validada)

1. Modelo de plano (`tenants.plan_id`) com limites (nº de escolas, alunos, armazenamento) e feature
   flags por módulo.
2. Integração com gateway de pagamento; enforcement automático de suspensão (`schools.is_active`/
   equivalente em `tenants.status`) por inadimplência.
3. Fluxo de cadastro self-service do tenant (nome, domínio, plano, trial) — reaproveitando e
   automatizando o que hoje é manual.
4. E-mail transacional (boas-vindas, confirmação, cobrança) — hoje inexistente na plataforma.

## Fase 5 — Operação em escala

1. Pipeline de CI/CD para migration de banco em todos os tenants (estratégia A) ou em N projetos
   (estratégia B/híbrida) — hoje migrations são 100% manuais.
2. Observabilidade por tenant (logs, métricas de uso, alerta de erro) — inexistente hoje.
3. Runbook de suporte: como o time do white label diagnostica um problema de UM tenant sem acessar dado
   de outros (fronteira operacional, não só de produto).
4. Reavaliar a estratégia de isolamento por tenant (A → híbrido/B) para clientes que cresceram ou que
   exigem isolamento físico por contrato/compliance.

## Onde consultar cada assunto

| Preciso decidir/entender... | Documento |
|---|---|
| Stack e por que manter/trocar cada peça | `01-visao-geral-e-stack.md` |
| Quem pode fazer o quê hoje, e como isso deveria virar RBAC multi-tenant | `02-papeis-e-permissoes.md` |
| O que cada módulo faz, para orçar a reconstrução tela por tela | `03-modulos-e-funcionalidades.md` |
| Tabelas, constraints e RPCs para desenhar o schema novo | `04-modelo-de-dados.md` |
| Como plugar um ERP/CRM externo por cliente | `05-integracoes-externas.md` |
| Regras de segurança para não repetir os mesmos incidentes | `06-seguranca-licoes-aprendidas.md` |
| Práticas de performance para não acumular o mesmo débito técnico | `07-desempenho-licoes-aprendidas.md` |
| Como parametrizar marca/tema por cliente | `08-identidade-visual-design-tokens.md` |
| A decisão arquitetural central do projeto (isolamento de tenant) | `09-multi-tenancy-e-whitelabel-gaps.md` |
| Variáveis de ambiente, segredos, cron jobs, deploy | `10-infraestrutura-e-variaveis-de-ambiente.md` |
