# 132 · Storage de arquivos no Cloudflare R2

| Campo | Valor |
|---|---|
| Área | Implantação |
| Escopo | Técnica (decisão do usuário 2026-12-15: storage na Cloudflare; conta pessoal joao@prata.dev, sem acesso à conta Reino de Azulia) |
| Depende de | 011 |
| Ref. Azulia | — |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | — |

## Objetivo

Os arquivos privados da plataforma (logo e imagens da marca, mural, PDFs, biblioteca, certificados) ficam num
bucket privado do Cloudflare R2, no lugar do Supabase Storage.

## O que fazer

- [x] Provedor `R2FileStorage` (API S3 do R2, `AWSSDK.S3`) implementando `IFileStorage`
- [x] Configuração `Storage__Provider=R2` com conta, chave de acesso e bucket; remover o provedor do Supabase
- [x] Teste de integração do provedor contra um servidor S3 em container
- [x] Ativar o R2 na conta (painel da Cloudflare)
- [x] Criar o bucket privado pelo MCP da Cloudflare
- [ ] Gerar o token de API do R2 (leitura e escrita só nesse bucket) e configurar a API de produção
- [ ] Conferir upload e leitura com o bucket real

## Critérios de aceite

- Com `Storage__Provider=R2`, salvar, ler e apagar arquivos funciona no bucket, sem nada público
- Arquivo ausente responde como inexistente (não erro)
- Desenvolvimento e testes continuam em disco local por padrão

## Notas de execução

- 2026-12-15: provedor `R2FileStorage` em `src/AzuliaWhiteLabel.Infrastructure/Storage/FileStorages.cs`, ligado
  em `DependencyInjection.CreateFileStorage`. Configuração: `Storage__Provider=R2`, `Storage__AccountId`,
  `Storage__AccessKeyId`, `Storage__SecretAccessKey`, `Storage__Bucket` (`Storage__Endpoint` opcional, sobrescreve o
  endpoint do R2; usado no teste). Checksums do SDK só quando exigidos e corpo sem hash por HTTPS, como recomenda o R2.
- O `SupabaseFileStorage` foi removido: nunca chegou a ser configurado em produção.
- Teste: `tests/AzuliaWhiteLabel.Api.Tests/Storage/R2StorageTests.cs`, com Adobe S3Mock (a MinIO deixou de publicar
  imagens no Docker Hub). Sobe a API com o provedor R2 e faz upload, leitura e exclusão do logo. Por ser HTTP, o
  caminho sem hash do corpo (só HTTPS) fica para a conferência com o bucket real.
- A conta prevista era a Reino de Azulia (`358d67ee3dfd206f22324938aac7bda0`), mas o usuário não tem acesso a ela
  para ativar o R2. Decisão do usuário (2026-12-15): usar a conta pessoal `joao@prata.dev`
  (`ffaaa7c6dbfd6555acf43b060ba75d98`).
- 2026-12-15: bucket `azulia-whitelabel-files` criado pelo MCP, location hint `enam` (não há hint para a América do
  Sul; a leste dos EUA é a mais próxima do Brasil), classe Standard. Privado: subdomínio `r2.dev` desligado e sem
  domínio próprio.
- Parado aqui: falta o token de API do R2 e a configuração da API; a chave secreta não passa pela conversa.
