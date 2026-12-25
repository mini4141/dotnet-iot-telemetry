#!/usr/bin/env bash
# Runs the tests against the running stack and saves reports, logs and screenshots:
# capture-proof.sh phase1-local | phase2-cloud [tests screenshots logs]
PHASE="${1:?phase1-local or phase2-cloud}"
shift
STEPS=" ${*:-tests screenshots logs} "
[ "$PHASE" = phase2-cloud ] && export TARGET=cloud
source "$(dirname "$0")/lib.sh"
PROOF="$ROOT/proof/$PHASE"
mkdir -p "$PROOF/logs" "$PROOF/tests" "$PROOF/screenshots"
OPERATOR_PASSWORD="$(local_env OPERATOR_PASSWORD)"
GRAFANA_PASSWORD="$(local_env GRAFANA_PASSWORD)"
export OPERATOR_PASSWORD GRAFANA_PASSWORD GRAFANA_URL=http://localhost:8300
if [ "$TARGET" = cloud ]; then
  kc port-forward svc/grafana 8301:3000 > /dev/null 2>&1 &
  trap 'kill %1' EXIT
  GRAFANA_URL=http://localhost:8301
fi

if [[ "$STEPS" = *" tests "* ]]; then
  [ "$TARGET" = cloud ] || OUT="$PROOF/tests" scripts/test-all.sh static unit web integration > "$PROOF/tests/run.txt" 2>&1
  OUT="$PROOF/tests" scripts/test-all.sh e2e load drill
  # Reports name the machine and its folders.
  sed -i -E -e 's#[A-Za-z]:[\\/]+Users[\\/][^"<> ]*dotnet-iot-telemetry#.#g' -e "s#$(hostname)#local#gI" -e "s#[A-Za-z0-9_.-]*[\\\\]$USERNAME#local#gI" -e "s#\\b$USERNAME\\b#local#gI" "$PROOF"/tests/*
  mv "$PROOF/tests/load.txt" "$PROOF/logs/load.txt"
  mv "$PROOF/tests/drill.txt" "$PROOF/logs/$([ "$TARGET" = cloud ] && echo cloud-drill || echo drill).txt"
fi

if [[ "$STEPS" = *" screenshots "* ]]; then
  say "screenshots"
  (cd tests/e2e && node capture.ts "$PROOF/screenshots" grafana && node capture.ts "$PROOF/screenshots" overview)
fi

[[ "$STEPS" = *" logs "* ]] || exit 0
say "logs"
kc logs deploy/simulator --tail=40 > "$PROOF/logs/simulator.txt"
{
  echo "# readings collection in MongoDB"
  # shellcheck disable=SC2016
  kc exec mongo-0 -- sh -c 'mongosh --quiet -u telemetry -p "$MONGO_INITDB_ROOT_PASSWORD" --authenticationDatabase admin telemetry --eval "
    print(\"documents: \" + db.readings.countDocuments({}));
    print(\"devices: \" + db.readings.distinct(\"deviceId\").length);
    print(\"indexes:\"); printjson(db.readings.getIndexes());
    print(\"readings per site:\"); printjson(db.readings.aggregate([{\$group: {_id: \"\$site\", readings: {\$sum: 1}}}, {\$sort: {_id: 1}}]).toArray());
    print(\"latest reading:\"); printjson(db.readings.find().sort({_id: -1}).limit(1).toArray());"'
} > "$PROOF/logs/mongo.txt"
{
  echo "# processor after the drill: it was killed and continued"
  kc logs deploy/processor --previous --tail=5 2> /dev/null || true
  echo "--- the process that replaced it"
  kc logs deploy/processor | grep -v '"LogLevel":"Error"' | head -8
} | redact > "$PROOF/logs/processor.txt"
{
  echo "# one reading from MQTT to the databases, as recorded by OpenTelemetry"
  kubectl get --raw "/api/v1/namespaces/$NS/services/jaeger:16686/proxy/api/traces?service=bridge&limit=50&lookback=1h" | json '
    j.data.sort((a, b) => b.spans.length - a.spans.length).slice(0, 1).flatMap((t) => t.spans.sort((a, b) => a.startTime - b.startTime).map((s) =>
      `${t.traceID.slice(0, 8)} ${t.processes[s.processID].serviceName.padEnd(10)} ${s.operationName.padEnd(24)} ${(s.duration / 1000).toFixed(1).padStart(8)} ms  ` +
      s.tags.filter((x) => /^(device|batch)/.test(x.key)).map((x) => `${x.key}=${x.value}`).join(" "))).join("\n")'
} > "$PROOF/logs/trace.txt"
kc get pods,svc,statefulset -o wide | redact > "$PROOF/logs/kubernetes.txt"
if [ "$TARGET" = cloud ]; then
  source scripts/lib-azure.sh
  {
    echo "# resources in $RG and in the node resource group"
    az resource list --subscription "$SUB" --query "[?tags.Project=='$SLUG' || starts_with(resourceGroup, 'MC_$RG')].{Resource:type, Named:name, Region:location}" -o table
    echo
    echo "# AKS nodes"
    kubectl get nodes -o wide
    echo
    echo "# Event Hubs"
    az eventhubs eventhub list --subscription "$SUB" -g "$RG" --namespace-name "$(tf output -raw kafka_bootstrap | cut -d. -f1)" \
      --query "[].{hub:name, partitions:partitionCount, status:status}" -o table
    echo
    echo "# secrets in Key Vault, names only"
    az keyvault secret list --subscription "$SUB" --vault-name "$(tf output -raw key_vault)" --query "[].name" -o tsv
  } | redact > "$PROOF/resources.txt"
  {
    echo "# Event Hubs per minute, from Azure Monitor"
    az monitor metrics list --subscription "$SUB" --resource "$(tf output -raw eventhub_namespace_id)" --interval PT1M --offset 1h \
      --metric IncomingMessages OutgoingMessages ThrottledRequests --aggregation Total -o json |
      json 'j.value[0].timeseries[0].data.map((d, i) => i).filter((i) => j.value.some((m) => m.timeseries[0]?.data[i]?.total)).map((i) => [j.value[0].timeseries[0].data[i].timeStamp, ...j.value.map((m) => `${m.name.value}=${m.timeseries[0]?.data[i]?.total ?? 0}`)].join("  ")).join("\n")'
  } > "$PROOF/logs/event-hubs-metrics.txt"
  {
    echo "# container logs in Log Analytics"
    az rest --method post --resource https://api.loganalytics.io \
      --url "https://api.loganalytics.io/v1/workspaces/$(tf output -raw workspace_id)/query" --headers Content-Type=application/json \
      --body '{"query":"ContainerLogV2 | where PodNamespace == \"iot\" | summarize lines=count(), latest=max(TimeGenerated) by ContainerName | order by ContainerName asc"}' |
      json '[j.tables[0].columns.map((c) => c.name).join("  "), ...j.tables[0].rows.map((r) => r.join("  "))].join("\n")'
  } > "$PROOF/logs/log-analytics.txt"
fi
say "captured into proof/$PHASE"
