# 120 · Central de integrações

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 030, 004 |
| Ref. Azulia | `reference/plataforma-azulia/src/lib/integracoes*.ts`, `src/routes/_app.integracoes.tsx`; guia 05 |
| Branch | `feat/120-integrations` |
| Início | 2026-12-16 |
| Conclusão | — |

## Objetivo

Escolher e configurar o ERP de cada escola, com credenciais seguras.

## O que fazer

- [ ] Catálogo de fornecedores (Pacto, EVO, Tecnofit, Next Fit) com status
- [ ] Um fornecedor ativo por escola
- [ ] Credenciais por escola no Vault, nunca em coluna legível; só a API lê (R1, SEG-15)
- [ ] Cartão de integração nas configurações da escola

## Critérios de aceite

- Credencial gravada não volta em nenhuma resposta da API

## Pontos em aberto

Nenhum.

## Notas de execução

- 2026-12-15 (decisão do usuário): a credencial é individual por escola; cada cliente gera a sua no painel do
  sistema (Pacto, EVO, Tecnofit, Next Fit) e cadastra aqui. Não haverá credencial central da plataforma.
