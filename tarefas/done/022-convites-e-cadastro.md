# 022 · Pré-cadastro, convite e completar cadastro

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.6 (Equipe, convites) |
| Depende de | 020, 005 |
| Ref. Azulia | Guia 02 §5; `azulia:src/routes/completar-cadastro.tsx`; `azulia:src/lib/signup.functions.ts`; guardioes-do-reino (pré-cadastro) |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Membro entra só por convite: gestor pré-cadastra, o convidado completa o cadastro em etapas.

## O que fazer

- [x] Pré-cadastro: nome, e-mail, papel, uma ou mais escolas; convite com código e validade (14 dias no Azulia)
- [x] Editar e cancelar pré-cadastro; copiar código do convite
- [x] Completar cadastro: localizar convite pelo e-mail → dados pessoais (nome, CPF com dígito verificador, nascimento, senha ≥ 8) → código do convite
- [x] Criação transacional de usuário + perfil + vínculos, consumindo o convite (status `pending`/`completed`)
- [x] Notificações "membro convidado" e "membro entrou" (110)

## Critérios de aceite

- Convite expirado ou já usado é recusado
- Membro convidado para duas escolas entra com os dois vínculos

## Pontos em aberto

- Envio do convite por e-mail está fora do escopo (§4): o código é repassado pelo gestor

## Notas de execução

- Tabelas `invitations` e `invitation_schools` (migration `0007`, **não aplicada**). O código do convite (8 caracteres sem
  ambíguos) é guardado só como hash SHA-256 (guia 06 R1): aparece uma vez para quem convidou. "Copiar código" virou
  "Gerar novo código" (invalida o anterior e renova os 14 dias).
- Ordem do cadastro mudou por segurança: e-mail **e código** primeiro (evita descobrir e-mails da equipe), depois
  dados pessoais (nome, CPF com dígito verificador, telefone, nascimento) e senha (≥ 8). Rate limit de 10 tentativas por
  IP a cada 5 minutos nos endpoints anônimos.
- Conta criada pela Admin API do Supabase (`IIdentityProvider`, plugin; fake nos testes). E-mail que já tem conta
  (membro de outro cliente): a senha digitada precisa ser a dessa conta e ela é vinculada. Falha depois de criar a conta
  apaga a conta (compensação).
- Gestor convida para as escolas onde tem `ManageTeam`; só admin convida licenciado. Convite para duas escolas dá os
  dois vínculos (teste). O e-mail da conta passou a ficar em `profiles.email` (localiza a conta na redefinição).
- Telas: `/signup` (pública), convites na tela da equipe (`/team`), links no login.
- Notificações "membro convidado/entrou" ficam para a 110.
- Pendência do usuário: configurar `Auth__ServiceKey` (service_role) na API para criar contas.
