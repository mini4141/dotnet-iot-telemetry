#!/usr/bin/env bash
# Runs the test layers and stops at the first failure. Without arguments: all of them.
# static unit web integration   need no running stack
# e2e load drill                need scripts/dev-up.sh (or TARGET=cloud after scripts/deploy.sh)
source "$(dirname "$0")/lib.sh"
OUT="${OUT:-ci-out}"
mkdir -p "$OUT"
OUT="$(host_path "$(cd "$OUT" && pwd)")"

static() {
  dotnet format IotTelemetry.slnx --verify-no-changes --exclude services/Shared/Migrations
  (cd web && pnpm install --frozen-lockfile --silent && pnpm lint)
  helm lint charts/iot-telemetry
  helm template platform charts/iot-telemetry --set local.kafka=false,local.postgres=false,secrets.mode=keyvault > /dev/null
}
unit() { dotnet run --project tests/Unit -- -result-junit "$OUT/unit.xml"; }
integration() { dotnet run --project tests/Integration -- -result-junit "$OUT/integration.xml"; }
web() { (cd web && pnpm install --frozen-lockfile --silent && pnpm exec vitest run --reporter=default --reporter=junit --outputFile.junit="$OUT/web.xml"); }
e2e() {
  (cd tests/e2e && pnpm install --frozen-lockfile --silent && { [ -z "${CI:-}" ] || pnpm playwright install --with-deps --only-shell chromium; } &&
    OPERATOR_PASSWORD="$(local_env OPERATOR_PASSWORD)" REPORT="$OUT/e2e.xml" pnpm playwright test 2>&1 | tee "$OUT/e2e.txt")
}
load() { scripts/load.sh "${RATE:-1000}" 2>&1 | tee "$OUT/load.txt"; }
drill() { scripts/drill.sh "${RATE:-1000}" 2>&1 | tee "$OUT/drill.txt"; }

for layer in "${@:-static unit web integration e2e load drill}"; do
  for name in $layer; do
    say "== $name"
    "$name"
  done
done
say "all green"
