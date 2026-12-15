# 074 · PDF da avaliação

| Campo | Valor |
|---|---|
| Área | Avaliações |
| Escopo | Orçamento §2.6 (Avaliação pedagógica) |
| Depende de | 072, 019 |
| Ref. Azulia | Guia 03 §3.5 (jsPDF paisagem); `azulia:src/routes/_app.avaliacao.$alunoId.resultado.tsx` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Gerar e guardar o PDF da avaliação, acessível pela ficha do aluno.

## O que fazer

- [x] Tela de resultado da avaliação
- [x] Geração do PDF no servidor a partir do modelo do cliente (019): padrão do produto ou personalizado, com a marca e o vocabulário (018) do cliente
- [x] Armazenamento em storage privado com link temporário
- [x] Download na ficha do aluno (046)

## Critérios de aceite

- PDF de um tenant não é acessível com a sessão de outro

## Pontos em aberto

Nenhum.

## Notas de execução

- `POST /api/evaluations/{id}/pdf` gera o PDF (avaliação enviada, aprovada ou concluída), grava em storage privado
  (`{tenant}/evaluations/{id}.pdf`) e devolve link assinado de 10 minutos. Teste: o link não abre no host de outro
  cliente; rascunho não gera PDF.
- Botão "Baixar PDF" na ficha da avaliação; a ficha do aluno lista as avaliações (046) e leva à de cada uma.
- Gerado sob demanda a cada clique (sempre com a marca e o modelo atuais).
