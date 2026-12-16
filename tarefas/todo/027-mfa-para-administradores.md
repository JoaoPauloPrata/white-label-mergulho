# 027 · MFA para administradores

| Campo | Valor |
|---|---|
| Área | Acesso |
| Escopo | A confirmar com o cliente |
| Depende de | 005, 021 |
| Ref. Azulia | Achado SEG-09 do Azulia |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Avaliar e, se entrar no escopo, exigir segundo fator (TOTP do Supabase Auth) para os papéis de administração.
Saiu da 005 como ponto em aberto (decisão de 2026-12-10).

## O que fazer

- [ ] Confirmar com o cliente se entra (não está no orçamento)
- [ ] Definir quais papéis exigem MFA (depende dos papéis da 020/021)
- [ ] Frontend: cadastro do fator (QR code) e desafio no login
- [ ] API: exigir `aal2` no token para as rotas/papéis definidos

## Critérios de aceite

- Usuário de papel que exige MFA sem segundo fator verificado (`aal1`) é recusado pela API nas rotas protegidas
- Cadastro e verificação do fator funcionam no host do cliente

## Pontos em aberto

- Recuperação de acesso quando o usuário perde o dispositivo

## Notas de execução
