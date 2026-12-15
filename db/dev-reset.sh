#!/usr/bin/env sh
# LOCAL DEVELOPMENT ONLY. Recreates the Postgres container "wl-dev-pg" on port 55432 with every migration and
# the development seed (db/seeds), and sets the azulia_api password to "dev-only". Data is lost on each run.
# API: ConnectionStrings__Database="Host=localhost;Port=55432;Database=postgres;Username=azulia_api;Password=dev-only"
set -eu
cd "$(dirname "$0")/.."

docker rm -f wl-dev-pg >/dev/null 2>&1 || true
docker run -d --rm --name wl-dev-pg -e POSTGRES_PASSWORD=postgres -p 55432:5432 postgres:17-alpine >/dev/null

until docker exec wl-dev-pg pg_isready -U postgres -h 127.0.0.1 >/dev/null 2>&1; do sleep 1; done

for f in db/migrations/*.sql db/seeds/*.sql; do
  docker exec -i wl-dev-pg psql -q -v ON_ERROR_STOP=1 -U postgres < "$f"
done
docker exec wl-dev-pg psql -q -U postgres -c "alter role azulia_api with password 'dev-only'"
echo "wl-dev-pg ready on localhost:55432"
