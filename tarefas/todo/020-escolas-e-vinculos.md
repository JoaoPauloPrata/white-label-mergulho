# 020 · Escolas e vínculos de membros

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | Orçamento §2.5 |
| Depende de | 010 |
| Ref. Azulia | Guia 02 §1 e §6; guia 04 §2.1 (`organizations`, `schools`, `school_members`) |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Modelar escolas do cliente e o vínculo usuário × escola × papel.

## O que fazer

- [ ] Migration `schools` (tenant, nome, cidade, UF, CEP, tipo: padrão/licenciada, ativa/pausada)
- [ ] Migration `school_members` (usuário, escola, papel, vê todas as turmas, públicos atendidos, ativo)
- [ ] Papéis: administrador da plataforma, administrador do cliente, gestor, coordenador, professor (+ licenciado, 086)
- [ ] Perfil do usuário (`profiles`): nome, CPF, telefone, nascimento, troca de senha obrigatória
- [ ] Endpoint "meus vínculos" para o seletor de escola ativa (026)

## Critérios de aceite

- Um usuário pode ter vínculo em várias escolas do mesmo cliente com papéis diferentes
- Escola pausada some dos vínculos ativos

## Pontos em aberto

Nenhum.

## Notas de execução

_Preencher durante a execução._
