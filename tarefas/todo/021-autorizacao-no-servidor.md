# 021 · Autorização por papel e escopo no servidor

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.1, §2.5 |
| Depende de | 020, 002 |
| Ref. Azulia | Guia 02 §2–4 (matriz de acesso); guia 06 (R4, R5, R6); `azulia:src/lib/role-context.tsx` |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Toda regra de acesso vale na API; a tela só esconde. O que a tela oferece, a API aceita.

## O que fazer

- [ ] Políticas por papel: plataforma (tudo), cliente (todas as escolas do tenant), gestor (uma escola), coordenador (turmas supervisionadas ou todas, se `vê todas as turmas`), professor (as próprias turmas)
- [ ] Escopo de escola ativa validado contra os vínculos do usuário em toda requisição
- [ ] Professor vê só os próprios alunos e não vê dados do responsável (SEG-04 e `canSeeStudentPrivateData` do Azulia)
- [ ] Escrita escopada por autoria ou papel, não só por escola (R4)
- [ ] Matriz de acesso documentada em `docs/` e espelhada no frontend (só para esconder)
- [ ] Testes de impersonação: cada papel × cada endpoint, entre escolas e entre tenants

## Critérios de aceite

- Suíte de testes de autorização verde e rodando no CI
- Nenhum endpoint de dados sem política explícita

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
