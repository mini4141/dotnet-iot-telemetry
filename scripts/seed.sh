#!/usr/bin/env bash
# The simulator registers the 500 demo devices when it starts. This waits until they all report.
source "$(dirname "$0")/lib.sh"
for _ in $(seq 60); do
  state="$(simulator stats 2> /dev/null || echo '{"connected":0,"rejected":[]}')"
  if [ "$(json 'j.connected + j.rejected.length' <<< "$state")" -ge 500 ]; then
    say "simulator: $state"
    exit 0
  fi
  sleep 2
done
say "not all devices are connected: $state"
exit 1
