#!/usr/bin/env bash
# Valida a migration da Next Fit num Postgres 17 DESCARTÁVEL (Docker), nunca em produção.
#
#   bash verificacao/migration-nextfit/rodar.sh
#
# 00_base.sql      — a mesma réplica mínima do Azulia usada pela EVO (../migration-azulia).
# 10_migration     — a migration da Next Fit, aplicada DUAS vezes (idempotência). Não
#                    depende da EVO nem da Tecnofit.
# 20_verificar     — 5 verificações; qualquer falha derruba o script.
# 30_reverter      — o reverter.sql, e a conferência de que nada sobrou.
set -euo pipefail
export MSYS_NO_PATHCONV=1
AQUI="$(cd "$(dirname "$0")" && (pwd -W 2>/dev/null || pwd))"
BASE="$AQUI/../migration-azulia/00_base.sql"
MIGRACOES="$AQUI/../../../REINO_DE_AZULIA/codigo-fonte/plataformaazulia/supabase/migrations"
MIGRATION="${MIGRATION:-$MIGRACOES/20261202000000_nextfit_integracao_por_academia.sql}"
NOME=pg-nextfit-verificacao

docker rm -f $NOME >/dev/null 2>&1 || true
docker run -d --name $NOME -e POSTGRES_PASSWORD=x \
  -v "$AQUI:/teste" -v "$BASE:/teste/00_base.sql" -v "$MIGRATION:/teste/10_migration.sql" \
  postgres:17 >/dev/null
trap 'docker rm -f $NOME >/dev/null 2>&1' EXIT
for _ in $(seq 1 60); do docker exec $NOME psql -U postgres -c 'select 1' >/dev/null 2>&1 && break; sleep 1; done

for f in 00_base.sql 10_migration.sql 10_migration.sql; do
  docker exec $NOME psql -U postgres -v ON_ERROR_STOP=1 -q -f /teste/$f 2>&1 | grep -v NOTICE || true
done
docker exec $NOME psql -U postgres -v ON_ERROR_STOP=1 -q -t -f /teste/20_verificar.sql 2>&1 | grep -v '^\s*$' | grep -v NOTICE
docker exec $NOME psql -U postgres -v ON_ERROR_STOP=1 -q -t -f /teste/30_reverter.sql 2>&1 | grep -v '^\s*$' | grep -v NOTICE
