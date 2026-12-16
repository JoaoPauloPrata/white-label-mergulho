# 083 · Trilha de certificação (jornada do membro)

| Campo | Valor |
|---|---|
| Área | Biblioteca |
| Escopo | Orçamento §2.6 (Biblioteca e trilha de certificação) |
| Depende de | 082 |
| Ref. Azulia | `azulia:src/lib/certification-progress.functions.ts`; aba Certificação da biblioteca; FUNC-08 |
| Branch | `feat/005-auth-session` |
| Início | 2026-12-15 |
| Conclusão | 2026-12-15 |

## Objetivo

O membro da equipe percorre os módulos em sequência, com desbloqueio progressivo.

## O que fazer

- [x] Módulos sequenciais: o próximo desbloqueia ao passar no quiz do anterior
- [x] Quiz corrigido no servidor; tentativa registrada
- [x] Progresso (módulos concluídos, %), carga horária acumulada
- [x] Notificação de módulo concluído

## Critérios de aceite

- Não dá para pular módulo nem forjar aprovação chamando a API direto

## Pontos em aberto

Nenhum.

## Notas de execução

- Módulos publicados em ordem; cada um só libera quando o anterior foi aprovado. Tentativa corrigida e registrada no
  servidor; a API recusa tentativa em módulo bloqueado (teste).
- Progresso: módulos concluídos, % e carga horária feita/total; melhor nota por módulo.
- **Decisão:** a notificação de módulo concluído vai para os administradores do cliente (o próprio membro vê o resultado
  na hora; o sistema não notifica o autor da ação). Tentativas ilimitadas.
- **Decisão:** módulo publicado depois da conclusão passa a valer para quem ainda não emitiu o certificado.
