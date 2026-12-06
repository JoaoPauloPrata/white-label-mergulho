# Fase de escuta da catraca

**Não pule.** Na Pacto, o código foi escrito pela spec e o tráfego real desmentiu a spec em três
pontos — um deles fez toda passagem autorizada ser recusada em silêncio.

## O que é

Catraca **ligada**, presença automática **desligada**. A integração lê (polling) ou recebe (webhook)
cada passagem, roda a allowlist, e grava tudo em `evo_webhook_events` com o veredito no `detail` e o
corpo bruto em `evo_webhook_event_payloads`. Nenhuma presença é marcada.

## Por quanto tempo

Até ter, na escola piloto: passagens de **dias de aula, em horário de aula, de alunos de verdade** — e
idealmente pelo menos uma passagem **bloqueada** e uma **saída**. Use "Ler agora" na tela para não
esperar o próximo ciclo.

## O que olhar

```sql
-- O vocabulário que a catraca manda (texto cru, no corpo bruto)
select p.payload->>'entryAction' acao, p.payload->>'entryType' tipo,
       p.payload->>'blockReason' bloqueio, count(*)
  from evo_webhook_events e join evo_webhook_event_payloads p on p.event_id = e.id
 where e.school_id = '<escola>' group by 1, 2, 3 order by 4 desc;

-- O formato da data e o fuso
select p.payload->>'date' data, p.payload->>'timeZone' fuso
  from evo_webhook_event_payloads p join evo_webhook_events e on e.id = p.event_id
 where e.school_id = '<escola>' order by e.received_at desc limit 20;
```

As três perguntas que a escuta fecha:

1. **Quais valores de `entryAction`/`entryType` significam "entrou"?** → `AcessosLiberados.Entradas`.
2. **`date` vem em hora local da academia?** Compare com a hora em que alguém passou de verdade. Se
   vier em UTC, `EvoMapeador.LerDataHora` precisa mudar — é um erro de 3 horas.
3. **O webhook (Pro) entrega passagens?** Qual `eventType`? O corpo tem `date` e `idMember`?

## Depois

Acrescente os termos reais à allowlist (não troque por comparação solta), rode `dotnet test`,
publique a API e só então ligue "Transformar passagem em presença" — primeiro numa escola de teste.
Espere **muito mais `ignored` que `processed`** enquanto as turmas não tiverem grade em
`class_schedules`: `sem_turma` e `turma_sem_aula` são o comportamento certo.
