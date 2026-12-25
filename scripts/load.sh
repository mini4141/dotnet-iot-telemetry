#!/usr/bin/env bash
# k6 on the API while the simulator publishes: load.sh [readings per second]
source "$(dirname "$0")/lib.sh"
RATE="${1:-1000}"
url="$BASE_URL"
[ "$TARGET" = local ] && url="http://$CLUSTER-control-plane:30080"
network=bridge
[ "$TARGET" = local ] && network=kind
before="$(simulator rate "$RATE" | json j.published)"
began=$SECONDS
trap 'simulator rate 100 > /dev/null' EXIT
status=0
OPERATOR_PASSWORD="$(local_env OPERATOR_PASSWORD)" docker run --rm --network "$network" -v "$ROOT/load:/load:ro" \
  -e BASE_URL="$url" -e OPERATOR_PASSWORD grafana/k6:1.3.0 run --quiet /load/api.js || status=$?
after="$(simulator stats | json j.published)"
echo "devices published $((after - before)) readings meanwhile, $(((after - before) / (SECONDS - began))) per second"
exit $status
