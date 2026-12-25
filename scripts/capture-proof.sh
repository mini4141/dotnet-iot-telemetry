#!/usr/bin/env bash
# Runs the tests against the running stack and saves reports, logs and screenshots:
# capture-proof.sh phase1-local | phase2-cloud
PHASE="${1:?phase1-local or phase2-cloud}"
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

[ "$TARGET" = cloud ] || OUT="$PROOF/tests" scripts/test-all.sh static unit web integration > "$PROOF/tests/run.txt" 2>&1
OUT="$PROOF/tests" scripts/test-all.sh e2e load drill
mv "$PROOF/tests/load.txt" "$PROOF/logs/load.txt"
mv "$PROOF/tests/drill.txt" "$PROOF/logs/$([ "$TARGET" = cloud ] && echo cloud-drill || echo drill).txt"

say "screenshots"
(cd tests/e2e && node capture.ts "$PROOF/screenshots" grafana && node capture.ts "$PROOF/screenshots" overview)

say "logs"
kc logs deploy/simulator --tail=40 > "$PROOF/logs/simulator.txt"
{
  echo "# readings collection in MongoDB"
  # shellcheck disable=SC2016
  kc exec mongo-0 -- sh -c 'mongosh --quiet -u telemetry -p "$MONGO_INITDB_ROOT_PASSWORD" telemetry --eval "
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
kc get pods,svc,statefulset -o wide | redact > "$PROOF/logs/kubernetes.txt"
say "captured into proof/$PHASE"
