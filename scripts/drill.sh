#!/usr/bin/env bash
# The headline drill: kill the processor twice with SIGKILL while readings arrive, then compare what the
# devices published (acknowledged by the broker) with what both databases hold.
# drill.sh [readings per second] [seconds of load]
source "$(dirname "$0")/lib.sh"
RATE="${1:-1000}" LOAD="${2:-60}"
sign_in

lag() { api /api/stats | json j.lag; }
settle() { # no new readings, and nothing waits
  local before=-1 now quiet=0
  for _ in $(seq 90); do
    now="$(simulator stats | json j.published)"
    if [ "$now" = "$before" ] && [ "$(lag)" = 0 ]; then quiet=$((quiet + 1)); else quiet=0; fi
    [ "$quiet" -ge 3 ] && return 0
    before="$now"
    sleep 2
  done
  say "FAIL the stream did not drain"
  return 1
}
snapshot() { echo "$(simulator stats | json j.published) $(api '/api/stats?exact=true' | json '`${j.raw} ${j.rolledUp}`')"; }
kill_processor() {
  [ "$(kc get pod -l app=processor -o jsonpath='{.items[0].status.containerStatuses[0].ready}')" = true ] || return 1
  # shellcheck disable=SC2016
  kc exec deploy/processor -- sh -c 'for p in /proc/[0-9]*; do read -r n < "$p/comm" && [ "$n" = dotnet ] && kill -9 "${p#/proc/}"; done' > /dev/null 2>&1 || true
  say "SIGKILL sent to the processor, waiting readings: $(lag)"
}
restarts() { kc get pod -l app=processor -o json | json 'j.items.reduce((n, p) => n + p.status.containerStatuses[0].restartCount, 0)'; }

say "starting from a new processor pod, so that earlier crashes do not delay its restarts"
kc rollout restart deploy/processor > /dev/null
kc rollout status deploy/processor --timeout=120s > /dev/null
kc wait --for=delete pod -l app=processor,pod-template-hash!="$(kc get rs -l app=processor --sort-by=.metadata.creationTimestamp -o json | json 'j.items.at(-1).metadata.labels["pod-template-hash"]')" --timeout=60s > /dev/null
say "pausing the devices"
simulator rate 0 > /dev/null
settle
read -r published0 raw0 rolled0 <<< "$(snapshot)"
restarts0="$(restarts)"
say "start: published $published0, MongoDB $raw0, PostgreSQL rollups $rolled0"

simulator rate "$RATE" > /dev/null
began=$SECONDS peak=0 kills=0
say "load: $RATE readings per second for $LOAD s"
while [ $((SECONDS - began)) -lt "$LOAD" ]; do
  at=$((SECONDS - began))
  if { [ "$kills" = 0 ] && [ "$at" -ge 10 ]; } || { [ "$kills" = 1 ] && [ "$at" -ge 28 ]; }; then
    if kill_processor; then kills=$((kills + 1)); fi
  fi
  now="$(lag)"
  if [ "$now" -gt "$peak" ]; then peak="$now"; fi
  say "waiting readings: $now"
  sleep 3
done
took=$((SECONDS - began))
simulator rate 0 > /dev/null
drain=$SECONDS
say "load ended, waiting for the stream to drain"
settle
say "drained and quiet after $((SECONDS - drain)) s"
read -r published1 raw1 rolled1 <<< "$(snapshot)"
crashes=$(($(restarts) - restarts0))
simulator rate 100 > /dev/null

published=$((published1 - published0)) raw=$((raw1 - raw0)) rolled=$((rolled1 - rolled0))
echo
echo "published by the devices      $published ($((published / took)) per second)"
echo "stored in MongoDB             $raw"
echo "counted in PostgreSQL rollups $rolled"
echo "processor crashes             $crashes"
echo "most readings waiting         $peak"
if [ "$published" -gt 0 ] && [ "$published" = "$raw" ] && [ "$published" = "$rolled" ] && [ "$crashes" -ge 2 ]; then
  echo "PASS no reading was lost and none was counted twice"
else
  echo "FAIL the counts differ, or the processor was not killed twice"
  exit 1
fi
