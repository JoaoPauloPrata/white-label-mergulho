# 022 · Pré-cadastro, convite e completar cadastro

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.6 (Equipe, convites) |
| Depende de | 020, 005 |
| Ref. Azulia | Guia 02 §5; `azulia:src/routes/completar-cadastro.tsx`; `azulia:src/lib/signup.functions.ts`; guardioes-do-reino (pré-cadastro) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | — |

## Objetivo

Membro entra só por convite: gestor pré-cadastra, o convidado completa o cadastro em etapas.

## O que fazer

- [ ] Pré-cadastro: nome, e-mail, papel, uma ou mais escolas; convite com código e validade (14 dias no Azulia)
- [ ] Editar e cancelar pré-cadastro; copiar código do convite
- [ ] Completar cadastro: localizar convite pelo e-mail → dados pessoais (nome, CPF com dígito verificador, nascimento, senha ≥ 8) → código do convite
- [ ] Criação transacional de usuário + perfil + vínculos, consumindo o convite (status `pending`/`completed`)
- [ ] Notificações "membro convidado" e "membro entrou" (110)

## Critérios de aceite

- Convite expirado ou já usado é recusado
- Membro convidado para duas escolas entra com os dois vínculos

## Pontos em aberto

- Envio do convite por e-mail está fora do escopo (§4): o código é repassado pelo gestor

## Notas de execução

_Preencher durante a execução._
