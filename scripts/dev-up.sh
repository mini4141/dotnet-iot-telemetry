#!/usr/bin/env bash
# Builds the images and runs the whole platform on a local kind cluster. Safe to repeat.
source "$(dirname "$0")/lib.sh"
make_env
say "building images"
build_images
if ! kind get clusters 2> /dev/null | grep -qx "$CLUSTER"; then
  kind create cluster --name "$CLUSTER" --config scripts/kind.yaml --kubeconfig "$KUBECONFIG" --wait 120s
fi
say "loading images"
kind load docker-image --name "$CLUSTER" $(printf 'iot-telemetry/%s:dev ' "${IMAGES[@]}")
kubectl create namespace "$NS" --dry-run=client -o yaml | kubectl apply -f -
kc create secret generic platform-secrets --from-env-file=.local/.env --dry-run=client -o yaml | kc apply -f -
say "installing the chart"
helm upgrade --install platform charts/iot-telemetry -n "$NS" --wait --timeout 10m > /dev/null
kc rollout restart deploy bridge processor api simulator web > /dev/null
for d in bridge processor api simulator web; do kc rollout status "deploy/$d" --timeout=180s; done
scripts/seed.sh
say "dashboard $BASE_URL (user operator), Grafana http://localhost:8300 (user admin), passwords in .local/.env"
