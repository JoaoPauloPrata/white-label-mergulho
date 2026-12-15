# 091 · Mural interno

| Campo | Valor |
|---|---|
| Área | Mural |
| Escopo | Orçamento §2.6 (Equipe, convites e mural) |
| Depende de | 021 |
| Ref. Azulia | `azulia:src/components/mural/` (MuralReino, NovoPostModal, PostCard); guia 03 §3.8 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Feed interno de publicações da escola.

## O que fazer

- [x] Publicação com texto e imagem; feed por mês
- [x] Curtir e comentar
- [x] Redimensionar imagem antes do upload; storage privado com link temporário (no Azulia era público e podia ter fotos de crianças: SEG-01)
- [x] Editar/excluir a própria publicação; gestor modera
- [x] Notificações de publicação, curtida e comentário (110)

## Critérios de aceite

- Imagem do mural não abre sem sessão do tenant
- Membro de uma escola não vê o mural de outra

## Pontos em aberto

- Mural por escola ou do cliente inteiro

## Notas de execução

- **Decisão:** mural por escola (ponto em aberto). `wall_posts`, `wall_likes`, `wall_comments` (migration `0014`, **não
  aplicada**).
- Imagem reduzida no navegador (até 1600 px, JPEG) e guardada em storage privado; a API devolve **link assinado de
  10 minutos** (`/api/files/{token}`, HMAC) que só abre no host do próprio cliente (teste: outro cliente e token
  alterado dão 404). Limitação: dentro desses 10 minutos o link funciona sem sessão (é o que permite `<img>`).
- Publicar: quem tem `PublishPosts` (gestor, coordenador, admin; professor só lê e comenta, como no Azulia). Curtir e
  comentar: todos que veem o mural. Editar/excluir: autor; gestor e admin moderam (excluem). Feed por mês.
- Membro de outra escola não vê o mural (teste). Notificações de publicação, curtida e comentário (110).
- Pendência do usuário: configurar `Files__SigningKey` (segredo longo e igual em todas as instâncias da API).
