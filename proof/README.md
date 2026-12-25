# Proof

Everything here was written by `scripts/capture-proof.sh`, `scripts/destroy.sh` and `scripts/verify-destroyed.sh`. Ids, keys and passwords are removed.

## Phase 1: local, on kind

| File | What it proves |
|---|---|
| [logs/drill.txt](phase1-local/logs/drill.txt) | The processor is killed twice at 1,000 readings per second; the devices, MongoDB and PostgreSQL end with the same count |
| [screenshots/03-grafana-lag.png](phase1-local/screenshots/03-grafana-lag.png) | Waiting readings rise after each kill and drain |
| [logs/load.txt](phase1-local/logs/load.txt) | k6: 20 operators use the API while the devices publish |
| [logs/processor.txt](phase1-local/logs/processor.txt) | The process that was killed and the one that continued |
| [logs/trace.txt](phase1-local/logs/trace.txt) | OpenTelemetry follows one reading from the bridge to the processor |
| [logs/mongo.txt](phase1-local/logs/mongo.txt) | Raw readings, the unique index and counts per site |
| [logs/simulator.txt](phase1-local/logs/simulator.txt) | The Python fleet: 500 connections, published counts and rate changes |
| [logs/kubernetes.txt](phase1-local/logs/kubernetes.txt) | The pods and services of the Helm release |
| [screenshots/01-overview.png](phase1-local/screenshots/01-overview.png) | Five sites with 500 live machines and an open alert |
| [screenshots/02-device-chart.png](phase1-local/screenshots/02-device-chart.png) | Live chart that crosses the limit, with its alert |
| [screenshots/04-mobile.png](phase1-local/screenshots/04-mobile.png), [05-mobile-devices.png](phase1-local/screenshots/05-mobile-devices.png) | The dashboard and the list of 500 devices at phone width |
| [tests/unit.xml](phase1-local/tests/unit.xml), [integration.xml](phase1-local/tests/integration.xml) | xUnit, and Testcontainers with Kafka, MongoDB and PostgreSQL |
| [tests/web.xml](phase1-local/tests/web.xml), [e2e.xml](phase1-local/tests/e2e.xml), [e2e.txt](phase1-local/tests/e2e.txt) | Vitest, and Playwright with the time until an alert is visible |
| [tests/run.txt](phase1-local/tests/run.txt) | Output of lint, unit, web and integration tests |

## Phase 2: Azure

| File | What it proves |
|---|---|
| [logs/cloud-drill.txt](phase2-cloud/logs/cloud-drill.txt) | The same drill on AKS with Event Hubs and PostgreSQL Flexible Server |
| [screenshots/02-cloud-lag.png](phase2-cloud/screenshots/02-cloud-lag.png) | Waiting readings during the drill in Azure |
| [logs/event-hubs-metrics.txt](phase2-cloud/logs/event-hubs-metrics.txt) | Messages in and out of Event Hubs, counted by Azure Monitor |
| [logs/log-analytics.txt](phase2-cloud/logs/log-analytics.txt) | Container logs arrive in Log Analytics |
| [resources.txt](phase2-cloud/resources.txt) | Deployed resources, nodes and the names of the secrets in Key Vault |
| [screenshots/01-cloud-overview.png](phase2-cloud/screenshots/01-cloud-overview.png), [03-cloud-device.png](phase2-cloud/screenshots/03-cloud-device.png) | The dashboard on AKS with live data |
| [logs/load.txt](phase2-cloud/logs/load.txt) | k6 against the public address |
| [logs/processor.txt](phase2-cloud/logs/processor.txt), [trace.txt](phase2-cloud/logs/trace.txt), [mongo.txt](phase2-cloud/logs/mongo.txt), [simulator.txt](phase2-cloud/logs/simulator.txt), [kubernetes.txt](phase2-cloud/logs/kubernetes.txt) | The same logs as in phase 1, from AKS |
| [tests/e2e.xml](phase2-cloud/tests/e2e.xml), [e2e.txt](phase2-cloud/tests/e2e.txt) | Playwright against the public address |

## Phase 3: destroyed

| File | What it proves |
|---|---|
| [verify-destroyed.txt](phase3-destroy/verify-destroyed.txt) | No resource group, node resource group, vault or other billable resource is left |
| [destroy.txt](phase3-destroy/destroy.txt) | Output of the teardown |
