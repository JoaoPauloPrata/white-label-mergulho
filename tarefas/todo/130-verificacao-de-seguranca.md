# 130 · Verificação de segurança e isolamento

| Campo | Valor |
|---|---|
| Área | Qualidade |
| Escopo | Orçamento §2.1 |
| Depende de | 021, 010 |
| Ref. Azulia | Guia 06 (regras R1–R10, checklist de lançamento de tenant); `azulia:docs/auditoria/criterios-seguranca.md` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Antes de ir para produção, provar que nada vaza entre clientes e escolas.

## O que fazer

- [ ] Revisar todas as tabelas: `tenant_id`, RLS habilitado, índice pivô
- [ ] Testes de impersonação entre tenants e entre escolas para todos os papéis
- [ ] Advisor de segurança do Supabase sem alerta novo
- [ ] Headers de segurança no frontend (CSP, etc.) e CORS da API
- [ ] Segredos: nenhum no repositório; todos por ambiente ou Vault
- [ ] Checklist de lançamento de tenant em `docs/`

## Critérios de aceite

- Relatório da verificação registrado nas notas desta tarefa

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
