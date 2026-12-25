#!/usr/bin/env bash
# Removes everything from Azure. Safe to repeat, also after a failed deploy.
export TARGET=cloud
source "$(dirname "$0")/lib.sh"
source scripts/lib-azure.sh
say "destroy started"
if [ -f "$KUBECONFIG" ] && kc get deploy > /dev/null 2>&1; then
  # The load balancer address and the MongoDB disk belong to the cluster, not to Terraform.
  helm uninstall platform -n "$NS" --wait --timeout 5m || true
  kubectl delete namespace "$NS" --timeout=180s || true
fi
if [ -f infra/terraform.tfstate ]; then
  tf destroy -input=false -auto-approve -var "subscription_id=$SUB" || say "terraform destroy failed, deleting the group instead"
fi
if [ "$(az group exists --subscription "$SUB" -n "$RG")" = true ]; then
  az group delete --subscription "$SUB" -n "$RG" --yes
fi
for vault in $(az keyvault list-deleted --subscription "$SUB" --query "[?starts_with(name, 'kv-iot-')].name" -o tsv); do
  az keyvault purge --subscription "$SUB" -n "$vault" && say "purged Key Vault $vault"
done
rm -f "$KUBECONFIG" .local/cloud-url
say "destroy finished"
