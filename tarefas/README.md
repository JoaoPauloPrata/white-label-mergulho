# Tarefas

Quadro de tarefas do AzuliaWhiteLabel, em arquivos. Cada tarefa é um `.md` que mora em uma de três
pastas, conforme o estado:

| Pasta | Estado |
|---|---|
| [`todo/`](todo/) | A fazer. Ainda não começou |
| [`doing/`](doing/) | Em andamento numa branch |
| [`done/`](done/) | Concluída: critérios de aceite atendidos e testados localmente |

As regras de movimentação estão no [`CLAUDE.md`](../CLAUDE.md#tarefas-tarefas) e se repetem aqui.

## Ciclo de vida

**Ao iniciar uma tarefa**

1. Confirme que as tarefas listadas em "Depende de" estão em `done/`. Se não estiverem, pergunte antes
   de começar.
2. Siga o git flow (skill `git-flow`): branch a partir da `main`, ou pergunte se usa a branch atual.
3. Mova o arquivo com `git mv tarefas/todo/<arquivo>.md tarefas/doing/` (o `git mv` preserva o
   histórico do arquivo).
4. Preencha `Branch` e `Início` na tabela do topo.

**Durante**

- Marque os itens de "O que fazer" conforme forem feitos.
- Registre decisões, desvios e descobertas em "Notas de execução".
- Necessidade nova que não cabe na tarefa vira **outra tarefa** em `todo/`, com o próximo número livre
  do grupo, e é citada nas notas.

**Ao concluir**

1. Todos os critérios de aceite atendidos e testados localmente.
2. Preencha `Conclusão` e um resumo curto em "Notas de execução" (o que foi feito, migrations, onde
   ficou o código).
3. `git mv tarefas/doing/<arquivo>.md tarefas/done/` **no último commit da branch**, para que a
   tarefa chegue à `main` como concluída junto com o código.

**Se parar no meio** (bloqueio, mudança de prioridade): volte o arquivo para `todo/` com uma nota
explicando onde parou. Se a tarefa for dividida, crie as novas e registre isso na original.

Arquivo em `done/` não se edita, salvo para apontar uma tarefa de continuação.

## Nome e numeração

`NNN-descricao-curta.md`, em português sem acento. O número é fixo para sempre (é o ID da tarefa) e o
primeiro dígito indica o grupo:

| Faixa | Grupo |
|---|---|
| 000–009 | Fundação técnica e validação de escopo |
| 010–019 | Clientes (tenants), marca, domínio e PWA |
| 020–029 | Acesso: escolas, papéis, convites, autenticação |
| 030–039 | Configurações da escola e rotinas agendadas |
| 040–059 | Alunos e turmas |
| 060–069 | Agenda e chamada |
| 070–079 | Avaliação e progressão de nível |
| 080–089 | Biblioteca, certificação e conteúdo para famílias |
| 090–099 | Equipe e mural |
| 100–109 | Painel (dashboard) |
| 110–119 | Notificações |
| 120–129 | Integrações com ERP |
| 130–149 | Qualidade, implantação e entrega |

## Modelo de arquivo

```markdown
# NNN · Título

| Campo | Valor |
|---|---|
| Área | Módulo do produto |
| Escopo | Orçamento §x · Além do orçamento (decisão 2026-12-05) · A confirmar com o cliente · Técnica |
| Depende de | IDs das tarefas |
| Ref. Azulia | Telas/arquivos de referência e seção do guia |
| Branch | — |
| Início | — |
| Conclusão | — |

## Objetivo
## O que fazer
- [ ] ...
## Critérios de aceite
## Pontos em aberto
## Notas de execução
```

## Convenções das referências

- `azulia:` é o código-fonte do Reino de Azulia, em
  `C:\Users\Joao\Desktop\REINO_DE_AZULIA\REINO_DE_AZULIA\codigo-fonte\plataformaazulia\`. É só
  referência de **comportamento**: nomes, stack e identidade visual de lá não entram.
- `reference/` é o código congelado neste repositório (integrações).
- "Guia 03 §3.4" aponta para `docs/guia-whitelabel/03-...md`, seção 3.4.
- O nome de cada módulo aqui é o nome neutro do produto. A correspondência com os nomes do Azulia
  está em [`docs/escopo-funcional.md` §7](../docs/escopo-funcional.md#7-correspondência-de-nomes-com-o-azulia).
