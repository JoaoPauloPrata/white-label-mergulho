#!/usr/bin/env bash
# Valida a migration da EVO num Postgres 17 DESCARTÁVEL (Docker), nunca em produção.
#
#   bash verificacao/migration-azulia/rodar.sh
#
# 00_base.sql  — réplica mínima do que a migration toca no Azulia (colunas e
#                constraints copiadas da produção em 2026-10-06), com vault e
#                auth.uid() simulados e o default privileges do Supabase (que
#                concede EXECUTE direto a anon/authenticated — a armadilha do SEG-15).
# 10_migration — a migration de verdade, aplicada DUAS vezes (idempotência).
# 20_verificar — 7 verificações; qualquer falha derruba o script.
set -euo pipefail
export MSYS_NO_PATHCONV=1
# `pwd -W` dá o caminho no formato do Windows (Git Bash), que o Docker Desktop aceita.
AQUI="$(cd "$(dirname "$0")" && (pwd -W 2>/dev/null || pwd))"
MIGRATION="${MIGRATION:-$AQUI/../../../REINO_DE_AZULIA/codigo-fonte/plataformaazulia/supabase/migrations/20261006000000_evo_integracao_por_academia.sql}"
NOME=pg-evo-verificacao

docker rm -f $NOME >/dev/null 2>&1 || true
docker run -d --name $NOME -e POSTGRES_PASSWORD=x -v "$AQUI:/teste" -v "$MIGRATION:/teste/10_migration.sql" postgres:17 >/dev/null
trap 'docker rm -f $NOME >/dev/null 2>&1' EXIT
for _ in $(seq 1 60); do docker exec $NOME psql -U postgres -c 'select 1' >/dev/null 2>&1 && break; sleep 1; done

for f in 00_base.sql 10_migration.sql 10_migration.sql; do
  docker exec $NOME psql -U postgres -v ON_ERROR_STOP=1 -q -f /teste/$f 2>&1 | grep -v NOTICE || true
done
docker exec $NOME psql -U postgres -v ON_ERROR_STOP=1 -q -t -f /teste/20_verificar.sql 2>&1 | grep -v '^\s*$' | grep -v NOTICE
