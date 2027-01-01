#!/usr/bin/env bash
# One-shot database initializer: create DB, apply migrations, create the
# read-only and app principals, seed sample data. Secrets are passed via environment
# variables and are never echoed.
set -euo pipefail

: "${MSSQL_SA_PASSWORD:?MSSQL_SA_PASSWORD is required}"
: "${READONLY_PASSWORD:?READONLY_PASSWORD is required}"
: "${APP_DB_PASSWORD:?APP_DB_PASSWORD is required}"
DB_NAME="${DB_NAME:-LamprosInsightsDb}"
DB_HOST="${DB_HOST:-db}"

# sqlcmd reads the password from SQLCMDPASSWORD, so it never appears in argv.
export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"
SQLCMD=(/opt/mssql-tools18/bin/sqlcmd -C -b -S "$DB_HOST" -U sa)

echo "[db-init] Waiting for SQL Server at $DB_HOST..."
ready=0
for _ in $(seq 1 30); do
  if "${SQLCMD[@]}" -Q "SELECT 1" >/dev/null 2>&1; then ready=1; break; fi
  sleep 2
done
if [ "$ready" -ne 1 ]; then
  echo "[db-init] ERROR: SQL Server did not become reachable." >&2
  exit 1
fi

echo "[db-init] Ensuring database [$DB_NAME] exists..."
"${SQLCMD[@]}" -Q "IF DB_ID(N'$DB_NAME') IS NULL CREATE DATABASE [$DB_NAME];"

echo "[db-init] Applying EF Core migrations..."
"${SQLCMD[@]}" -d "$DB_NAME" -i /init/migrations.sql

echo "[db-init] Creating read-only principal..."
"${SQLCMD[@]}" -d "$DB_NAME" -i /init/create-readonly-principal.sql \
  -v DatabaseName="$DB_NAME" ReadOnlyPassword="$READONLY_PASSWORD"

echo "[db-init] Creating app principal..."
"${SQLCMD[@]}" -d "$DB_NAME" -i /init/create-app-principal.sql \
  -v DatabaseName="$DB_NAME" AppPassword="$APP_DB_PASSWORD"

echo "[db-init] Seeding sample data (only if empty)..."
"${SQLCMD[@]}" -d "$DB_NAME" -i /init/seed.sql

echo "[db-init] Done."
