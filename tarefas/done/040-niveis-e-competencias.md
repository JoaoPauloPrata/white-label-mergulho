# 040 · Níveis e competências

| Campo | Valor |
|---|---|
| Área | Alunos e turmas |
| Escopo | Orçamento §2.6 (Avaliação: níveis e competências) |
| Depende de | 020 |
| Ref. Azulia | Guia 04 §2.2 (`academic_levels`, competências por nível, nível de sistema); `azulia:src/components/reino/NivelTag.tsx` |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

Cadastro dos níveis da escola/cliente e das competências avaliadas em cada nível.

## O que fazer

- [x] Migration de níveis (ordem, nome, público) e competências por nível
- [x] Nível de sistema ("Gestão" no Azulia) tratado como "sem nível"
- [x] CRUD para gestor/administrador; reordenação
- [x] Componente de etiqueta de nível (cinza "Sem nível" quando não há)

## Critérios de aceite

- Aluno pode ficar sem nível e isso aparece explicitamente nas listas

## Pontos em aberto

- ~~Vocabulário de nível para mergulho (000)~~ Decidido em 2026-12-08: genérico, com o termo "nível" personalizável por cliente (018)
- Níveis por cliente (padrão da rede) ou por escola

## Notas de execução

- Níveis **por cliente** (padrão da rede), com público opcional, ordem e ativo; competências por nível com categoria
  opcional. Salvar mantém o id das competências existentes. Reordenação por lista de ids. Tela `/levels` (admin).
- "Nível de sistema" do Azulia não existe aqui: aluno sem nível é `level_id` nulo, mostrado como "Sem nível"
  (`LevelBadge`) e filtrável na lista de alunos.
- Públicos (`audiences`) configuráveis por cliente na mesma tela (ponto em aberto da 000 resolvido como configurável,
  sem padrão fixo).
- Ponto em aberto "por cliente ou por escola": decidido por cliente; registrado no doc de revisão.
