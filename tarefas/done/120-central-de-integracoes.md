# 120 · Central de integrações

| Campo | Valor |
|---|---|
| Área | Integrações |
| Escopo | A confirmar com o cliente (escopo §3) |
| Depende de | 030, 004 |
| Ref. Azulia | `reference/plataforma-azulia/src/lib/integracoes*.ts`, `src/routes/_app.integracoes.tsx`; guia 05 |
| Branch | `feat/120-integrations` |
| Início | 2026-12-16 |
| Conclusão | 2026-12-16 |

## Objetivo

Escolher e configurar o ERP de cada escola, com credenciais seguras.

## O que fazer

- [x] Catálogo de fornecedores (Pacto, EVO, Tecnofit, Next Fit) com status
- [x] Um fornecedor ativo por escola
- [x] Credenciais por escola nunca em coluna legível; só a API lê (R1, SEG-15) — cifradas pela API, ver notas
- [x] Cartão de integração nas configurações da escola

## Critérios de aceite

- Credencial gravada não volta em nenhuma resposta da API

## Pontos em aberto

Nenhum.

## Notas de execução

- 2026-12-15 (decisão do usuário): a credencial é individual por escola; cada cliente gera a sua no painel do
  sistema (Pacto, EVO, Tecnofit, Next Fit) e cadastra aqui. Não haverá credencial central da plataforma.
- 2026-12-16: levantamento das integrações do Azulia. Na API .NET (`../azulia-integracao-evo`): EVO e Tecnofit na
  `master` (a correção de 07/12 da Tecnofit, listagem sem `order`/`sort` e log só com nomes de campo em 422, não está
  no `reference/`), Next Fit só na branch `feat/integracao-nextfit` (nunca mergeada; é a fotografia do `reference/`).
  Na plataforma (TypeScript + Supabase): Pacto (credencial, carga inicial, webhook e conciliação em Edge Functions).
  Sagas aparece no catálogo do Azulia como "em breve", sem conector. Fora de ERP só há BrasilAPI (CEP).
- Decisão: credencial cifrada pela API (AES-256-GCM, chave `Integrations:CredentialKey` só no ambiente) em vez do
  Supabase Vault. Motivos: a API usa um papel próprio (`azulia_api`) e o Vault exigiria dar a ele leitura de
  `vault.decrypted_secrets` de todo o projeto; e o Postgres dos testes não tem Vault. Cliente, escola e fornecedor são
  dados associados da cifra: copiar a linha para outra escola não decifra. Sem a chave, salvar credencial falha com
  mensagem clara.
- Campos de credencial por fornecedor no catálogo da API (`VendorCatalog`); campos secretos são só de escrita (vazio
  mantém o salvo), os públicos (DNS, código da unidade) voltam para a tela.
- Trocar de fornecedor com alunos já vinculados é bloqueado (desconectar primeiro); a troca apaga credencial e regras.
- Tela `/integrations` (permissão `manageIntegrations`): sistema, credencial (mostrar/ocultar), regras, prévia,
  aplicação com confirmação quando há saídas, pausa/retomada e últimas rodadas; cartão em Configurações.
- Testes: `tests/AzuliaWhiteLabel.Api.Tests/Integrations/IntegrationTests.cs` (segredo não volta na API nem fica legível
  no banco). Verificação visual no navegador não foi feita (exige login real); typecheck, lint e build verdes.

## Resumo

Central de integrações por escola: catálogo dos quatro sistemas, credencial cifrada só de escrita, regras da
sincronização e a tela que conduz prévia e aplicação. Conectores reais ficam nas tarefas 122–125.
