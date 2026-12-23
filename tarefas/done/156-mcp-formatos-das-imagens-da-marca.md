# 156 · MCP: formatos ideais das imagens da marca

| Campo | Valor |
|---|---|
| Área | Integração com assistentes de IA (MCP) |
| Escopo | Além do orçamento (pedido do usuário 2026-12-23) |
| Depende de | 151 |
| Ref. Azulia | — |
| Branch | `feat/156-mcp-brand-image-specs` |
| Início | 2026-12-23 |
| Conclusão | 2026-12-23 |

## Objetivo

Quem personaliza a marca pela própria IA descobre o formato ideal de cada imagem (logo, favicon, imagem do login):
onde ela aparece, proporção, tamanho em pixels, formato e peso. Com isso a IA orienta a pessoa e pode até criar ou
adaptar a imagem no formato certo antes de enviar.

## O que fazer

- [x] Levantar no frontend onde e em que tamanho cada imagem é desenhada
- [x] Tool `get_brand_asset_specs` com as especificações e um prompt de geração preenchido com as cores da marca
- [x] `upload_brand_asset` informa o tamanho enviado e avisa se foge do recomendado
- [x] Descrições e instruções do servidor MCP apontam para as especificações
- [x] Testes

## Critérios de aceite

- Pelo assistente, o usuário pergunta "qual o tamanho ideal do favicon/logo/imagem do login" e recebe a resposta certa
- Ao enviar uma imagem fora do formato, o assistente recebe o aviso do que vai acontecer (corte, borrão)

## Pontos em aberto

- A tela de marca (web) ainda não mostra essas orientações ao lado de cada imagem.

## Notas de execução

- Especificações tiradas de onde o front desenha cada imagem: logo na barra lateral (até ~232×80 px, sobre a cor da
  barra), no login e páginas públicas (48 px de altura, sobre o card branco) e nos ícones do app instalado (quadrado,
  só PNG/JPEG); favicon na aba (16–32 px); imagem do login na metade direita da tela a partir de 1024 px, cortada para
  preencher (`object-cover`) e escondida no celular.
- Recomendações: logo horizontal ~3:1, 1200×400 px, PNG transparente; favicon quadrado 512×512 px; imagem do login
  vertical 4:5, 1600×2000 px, JPEG.
- Código em `Api/Mcp/BrandAssetGuide.cs` (guia + leitura de largura/altura do cabeçalho de PNG, JPEG e WebP, sem
  decodificar). O limite de tamanho do arquivo passou para o domínio (`BrandAssetLimits`), fonte única da API e do guia.
- Sem migration.
