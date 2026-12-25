#!/usr/bin/env bash
# Azure showcase: Terraform, images to ACR, Helm release on AKS with Event Hubs, PostgreSQL and Key Vault.
# Always followed by scripts/destroy.sh.
export TARGET=cloud
source "$(dirname "$0")/lib.sh"
source scripts/lib-azure.sh
make_env
[ -f .local/cloud-start ] || date -u +%FT%TZ > .local/cloud-start
say "cloud window started $(cat .local/cloud-start)"

[ -n "${SKIP_BUILD:-}" ] || build_images &
builds=$!
tf init -input=false > /dev/null
tf apply -input=false -auto-approve -var "subscription_id=$SUB"
wait "$builds"

REGISTRY="$(tf output -raw registry)"
say "pushing images"
az acr login --subscription "$SUB" -n "$(tf output -raw acr)" > /dev/null
TAG="$(git rev-parse --short HEAD)-$(date -u +%H%M%S)"
for image in "${IMAGES[@]}"; do
  docker tag "iot-telemetry/$image:dev" "$REGISTRY/$image:$TAG"
  docker push -q "$REGISTRY/$image:$TAG" > /dev/null
done

az aks get-credentials --subscription "$SUB" -g "$RG" -n "$(tf output -raw aks)" --file "$KUBECONFIG" --overwrite-existing > /dev/null
say "installing the chart"
helm upgrade --install platform charts/iot-telemetry -n "$NS" --create-namespace --wait --timeout 12m \
  --set image.registry="$REGISTRY",image.tag="$TAG" \
  --set local.kafka=false,local.postgres=false \
  --set kafka.bootstrap="$(tf output -raw kafka_bootstrap)" \
  --set postgres.host="$(tf output -raw postgres_host)",postgres.sslMode=VerifyFull \
  --set secrets.mode=keyvault,secrets.keyVault.name="$(tf output -raw key_vault)" \
  --set secrets.keyVault.tenantId="$(tf output -raw tenant_id)",secrets.keyVault.identityClientId="$(tf output -raw key_vault_identity)" \
  --set web.serviceType=LoadBalancer,grafana.serviceType=ClusterIP > /dev/null

for _ in $(seq 60); do
  ip="$(kc get svc web -o jsonpath='{.status.loadBalancer.ingress[0].ip}')"
  [ -n "$ip" ] && break
  sleep 5
done
echo "http://$ip" > .local/cloud-url
for _ in $(seq 60); do curl -fsS -o /dev/null "http://$ip/healthz" && break; sleep 3; done
scripts/seed.sh
say "deployed: http://$ip"
