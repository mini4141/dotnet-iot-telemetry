#!/usr/bin/env bash
# Fails if anything of this project is left in the subscription. The direct calls decide, the tag index can lag.
export TARGET=cloud
source "$(dirname "$0")/lib.sh"
source scripts/lib-azure.sh
left=0
none() { # none <label> <az command that prints a count or true/false>
  local label="$1" found
  shift
  found="$(az "$@" --subscription "$SUB" -o tsv)"
  if [ "$found" = 0 ] || [ "$found" = false ]; then echo "ok    $label"; else echo "LEFT  $label: ${found:-no answer}"; left=1; fi
}
echo "verify-destroyed at $(date -u +%FT%TZ)"
none "resource group $RG" group exists -n "$RG"
none "node resource group MC_${RG}_*" group list --query "length([?starts_with(name, 'MC_${RG}_')])"
none "AKS clusters" aks list --query "length([?name=='aks-iot'])"
none "Event Hubs namespaces" eventhubs namespace list --query "length([?starts_with(name, 'evhns-iot-')])"
none "PostgreSQL servers" postgres flexible-server list --query "length([?starts_with(name, 'psql-iot-')])"
none "container registries" acr list --query "length([?starts_with(name, 'acriot')])"
none "Log Analytics workspaces" monitor log-analytics workspace list --query "length([?starts_with(name, 'log-iot-')])"
none "public addresses of the cluster" network public-ip list --query "length([?contains(resourceGroup, 'aks-iot')])"
none "disks of the cluster" resource list --resource-type Microsoft.Compute/disks --query "length([?contains(resourceGroup, 'aks-iot')])"
none "key vaults" keyvault list --query "length([?starts_with(name, 'kv-iot-')])"
none "soft-deleted key vaults" keyvault list-deleted --query "length([?starts_with(name, 'kv-iot-')])"
echo "resources with the tag Project=$SLUG: $(az resource list --subscription "$SUB" --tag "Project=$SLUG" --query 'length(@)' -o tsv)"
if [ "$left" = 0 ]; then echo "RESULT nothing billable is left"; else echo "RESULT something is left"; fi
exit "$left"
