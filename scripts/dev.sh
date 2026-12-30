#!/usr/bin/env bash
# Lampros Insights local container workflow. See docs/development/docker.md.
set -euo pipefail

# Avoid Git Bash on Windows rewriting container paths.
export MSYS_NO_PATHCONV=1

cd "$(dirname "${BASH_SOURCE[0]}")/.."

REQUIRED_KEYS="MSSQL_SA_PASSWORD READONLY_PASSWORD APP_DB_PASSWORD OPENAI_API_KEY RABBITMQ_USER RABBITMQ_PASSWORD"
READY_TIMEOUT="${READY_TIMEOUT:-300}"

usage() {
  cat <<'USAGE'
Usage: scripts/dev.sh <command>

Commands:
  up               Build and start the stack (default)
  down             Stop the stack (keeps the database volume)
  reset [--force]  Stop the stack and DELETE the database and broker volumes
  logs [service]   Follow logs (services: db, db-init, rabbitmq, api, worker, web)
  status           Show container status
  help             Show this help
USAGE
}

check_docker() {
  if ! command -v docker >/dev/null 2>&1; then
    echo "Docker is not installed. Install Docker Desktop: https://www.docker.com/products/docker-desktop/" >&2
    exit 1
  fi
  if ! docker info >/dev/null 2>&1; then
    echo "Docker is installed but not running. Start Docker Desktop and try again." >&2
    exit 1
  fi
  if ! docker compose version >/dev/null 2>&1; then
    echo "Docker Compose v2 ('docker compose') is not available. Update Docker Desktop." >&2
    exit 1
  fi
}

# Prints the value of KEY from .env without sourcing the file.
env_value() {
  grep -E "^[[:space:]]*$1[[:space:]]*=" .env | tail -n 1 | sed -E "s/^[^=]*=//; s/^[[:space:]]+//; s/[[:space:]]+\$//; s/^\"(.*)\"\$/\1/; s/^'(.*)'\$/\1/" || true
}

check_env() {
  if [ ! -f .env ]; then
    cp .env.example .env
    echo "Created .env from .env.example." >&2
    echo "Edit .env and set real values for: $REQUIRED_KEYS" >&2
    echo "Then run this command again." >&2
    exit 1
  fi
  local bad="" key value
  for key in $REQUIRED_KEYS; do
    value="$(env_value "$key")"
    if [ -z "$value" ] || [[ "$value" == *CHANGE_ME* ]]; then
      bad="$bad $key"
    fi
  done
  if [ -n "$bad" ]; then
    echo "These keys in .env are missing, empty or still placeholders:$bad" >&2
    echo "Edit .env and run this command again." >&2
    exit 1
  fi
}

container_state() {
  # $1 = service; prints "<status> <exitcode>" or "missing"
  local id
  id="$(docker compose ps -a -q "$1" 2>/dev/null | head -n 1)"
  if [ -z "$id" ]; then echo "missing"; return; fi
  docker inspect -f '{{.State.Status}} {{.State.ExitCode}}' "$id"
}

container_health() {
  # $1 = service; prints the health status ("healthy", "starting", "unhealthy") or "none"
  local id
  id="$(docker compose ps -a -q "$1" 2>/dev/null | head -n 1)"
  if [ -z "$id" ]; then echo "none"; return; fi
  docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}' "$id"
}

wait_ready() {
  local waited=0 init api web worker
  echo "Waiting for the stack to become ready (timeout ${READY_TIMEOUT}s)..."
  while [ "$waited" -lt "$READY_TIMEOUT" ]; do
    init="$(container_state db-init)"
    case "$init" in
      "exited 0") ;;
      exited*|dead*)
        echo "db-init failed. Run: bash scripts/dev.sh logs db-init" >&2
        exit 1 ;;
      *) sleep 3; waited=$((waited + 3)); continue ;;
    esac
    api="$(container_state api)"
    web="$(container_state web)"
    worker="$(container_state worker)"
    # web only starts once api reports healthy, so web running implies api ready.
    if [ "${api%% *}" = "running" ] && [ "${web%% *}" = "running" ] \
       && [ "${worker%% *}" = "running" ] \
       && [ "$(container_health api)" = "healthy" ]; then
      return 0
    fi
    case "$api$web$worker" in
      *exited*|*dead*)
        echo "A service stopped unexpectedly. Run: bash scripts/dev.sh logs" >&2
        exit 1 ;;
    esac
    sleep 3; waited=$((waited + 3))
  done
  echo "Timed out waiting for the stack. Run: bash scripts/dev.sh status" >&2
  exit 1
}

cmd_up() {
  check_docker
  check_env
  docker compose up --build -d
  wait_ready
  echo
  echo "Lampros Insights is running:"
  echo "  UI:      http://localhost:8080"
  echo "  Swagger: http://localhost:5080/swagger"
  echo "  SQL:     localhost,14333 (user sa; password from .env)"
  echo "  RabbitMQ management: http://127.0.0.1:15672 (user/password from .env)"
}

cmd_down() {
  check_docker
  docker compose down
}

cmd_reset() {
  check_docker
  local force="${1:-}" answer
  if [ "$force" != "--force" ]; then
    echo "This deletes the database volume and all data in it."
    read -r -p "Continue? [y/N] " answer || answer=""
    case "$answer" in
      y|Y|yes|YES|Yes) ;;
      *) echo "Aborted."; exit 0 ;;
    esac
  fi
  docker compose down -v
}

cmd_logs() {
  check_docker
  if [ $# -gt 0 ]; then docker compose logs -f "$1"; else docker compose logs -f; fi
}

cmd_status() {
  check_docker
  docker compose ps -a
}

command="${1:-up}"
[ $# -gt 0 ] && shift
case "$command" in
  up) cmd_up ;;
  down) cmd_down ;;
  reset) cmd_reset "$@" ;;
  logs) cmd_logs "$@" ;;
  status) cmd_status ;;
  help|-h|--help) usage ;;
  *) echo "Unknown command: $command" >&2; usage >&2; exit 1 ;;
esac
