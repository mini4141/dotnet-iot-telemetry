#!/usr/bin/env bash
# Azure helpers, sourced after lib.sh.
export AZURE_CORE_ONLY_SHOW_ERRORS=1 TF_DATA_DIR="$ROOT/.local/terraform"
RG="rg-$SLUG"
SUB="$(az account show --query id -o tsv | tr -d '\r')"
[ -n "$SUB" ] || { echo "No subscription. Run az login first." >&2; exit 1; }
az() { command az "$@" | tr -d '\r'; }
tf() { terraform -chdir=infra "$@"; }
