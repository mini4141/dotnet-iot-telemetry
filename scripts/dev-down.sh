#!/usr/bin/env bash
# Removes the kind cluster and the compose stack with their data.
source "$(dirname "$0")/lib.sh"
kind delete cluster --name "$CLUSTER" --kubeconfig "$KUBECONFIG"
if [ -f .local/.env ]; then docker compose --env-file .local/.env down --volumes --remove-orphans; fi
