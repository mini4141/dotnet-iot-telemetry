#!/usr/bin/env bash
# Shared helpers. Source it first: it moves to the repo root.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
export MSYS_NO_PATHCONV=1
host_path() { if command -v cygpath > /dev/null; then cygpath -m "$1"; else echo "$1"; fi; }
ROOT="$(host_path "$PWD")"

SLUG=dotnet-iot-telemetry
CLUSTER=iot-telemetry
NS=iot
TARGET="${TARGET:-local}" # local: kind, cloud: AKS
IMAGES=(bridge processor api simulator web)

# Everything that tools download or write stays below .local, which is not committed.
mkdir -p .local
export KUBECONFIG="$ROOT/.local/kubeconfig-$TARGET"
export NUGET_PACKAGES="$ROOT/.local/nuget" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export npm_config_store_dir="$ROOT/.local/pnpm-store" npm_config_cache_dir="$ROOT/.local/pnpm-cache"

BASE_URL=http://localhost:8088
if [ "$TARGET" = cloud ] && [ -f .local/cloud-url ]; then BASE_URL="$(cat .local/cloud-url)"; fi
export BASE_URL TARGET NS

say() { echo "[$(date -u +%H:%M:%S)] $*"; }
kc() { kubectl -n "$NS" "$@"; }
# json <javascript expression over j>, reads JSON on stdin
json() { node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>{const j=JSON.parse(s);console.log(eval(process.argv[1]))})' "$1"; }
local_env() { grep "^$1=" "$ROOT/.local/.env" | cut -d= -f2-; }

make_env() {
  [ -f .local/.env ] && return 0
  local name
  for name in OPERATOR_PASSWORD DEVICE_KEY POSTGRES_PASSWORD MONGO_PASSWORD MQTT_ADMIN_PASSWORD MQTT_BRIDGE_PASSWORD GRAFANA_PASSWORD; do
    echo "$name=$(node -p 'require("crypto").randomBytes(18).toString("hex")')"
  done > .local/.env
}

build_images() {
  local service
  for service in Bridge Processor Api; do
    docker build -q -f services/Dockerfile --build-arg "SERVICE=$service" -t "iot-telemetry/${service,,}:dev" . > /dev/null
  done
  docker build -q -t iot-telemetry/simulator:dev simulator > /dev/null
  docker build -q -t iot-telemetry/web:dev web > /dev/null
}

sign_in() {
  curl -fsS -c .local/cookies -H 'Content-Type: application/json' \
    -d "{\"user\":\"operator\",\"password\":\"$(local_env OPERATOR_PASSWORD)\"}" "$BASE_URL/api/session"
}
api() { curl -fsS -b .local/cookies "$BASE_URL$1"; }
simulator() { kc exec deploy/simulator -- python control.py "$@"; }

# Removes what must not be published from text on stdin.
redact() {
  sed -E -e 's/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/<id>/gI' \
    -e 's/(SharedAccessKey=)[^;" ]+/\1<key>/g' -e 's/([Pp]assword[=:] ?)[^;" ]+/\1<password>/g'
}
