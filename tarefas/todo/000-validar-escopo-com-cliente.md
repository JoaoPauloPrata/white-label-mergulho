# 000 · Validar escopo e definições pendentes com o cliente

| Campo | Valor |
|---|---|
| Área | Produto |
| Escopo | Orçamento (pré-requisito de várias tarefas) |
| Depende de | — |
| Ref. Azulia | `docs/escopo-funcional.md` §3, §6 e §8 |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo

Fechar com o cliente os pontos que travam modelagem e preço antes de construir os módulos afetados.

## O que fazer

- [x] Confirmar se as integrações Pacto, EVO, Tecnofit e Next Fit fazem parte desta entrega (§3)
- [ ] Confirmar se as funcionalidades do §8 (além das linhas do orçamento) entram no preço atual
- [x] Vocabulário do mergulho: o que é nível, turma e aula para escola/operadora de mergulho (impacta 040, 041, 060, 070)
- [ ] Modelo de pontuação da avaliação: fixo ou configurável por cliente (impacta 070)
- [ ] Formatos de planilha aceitos na importação além do modelo próprio (impacta 049)
- [ ] Onde o aluno cai ao entrar por importação/integração: turmas de espera ou outro mecanismo (impacta 042)
- [ ] Segmentos de público padrão (no Azulia: criança/adulto) e se cada cliente define os seus (impacta 041, 080)
- [ ] Política de senha inicial: aleatória por convite ou senha padrão (impacta 023)
- [ ] Registrar cada resposta em `docs/escopo-funcional.md` (§6 vira decisão tomada) e nas tarefas afetadas

## Critérios de aceite

- Todas as linhas do §6 do escopo respondidas ou com dono e prazo
- Tarefas afetadas atualizadas com a decisão

## Pontos em aberto

Nenhum.

## Notas de execução

Respostas recebidas em 2026-12-08 (registradas na branch `feat/001-api-foundation`; a tarefa segue em
`todo/` até as demais respostas):

- **Integrações:** Pacto, EVO, Tecnofit e Next Fit entram nesta entrega. Registrado no escopo §3 e §6.
- **Vocabulário do mergulho:** não existe. O produto é genérico, com termos neutros por padrão, e o
  vocabulário é personalizável por cliente. Registrado no escopo §2.2, §6 e §7; criada a tarefa 018;
  ajustadas 013, 040 e 026.
- **PDFs e e-mails:** usam o vocabulário do cliente. Os PDFs têm modelo padrão personalizável por cliente:
  criada a tarefa 019; 074 e 084 passam a depender dela. E-mail transacional continua fora do escopo
  (§4); falta confirmar com o cliente se ele entra.
