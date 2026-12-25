# SPECS.md: .NET IoT Telemetry Platform

## 1. Summary

A platform for monitoring machines on several sites. Devices publish readings, services store and aggregate them, and operators watch live charts and alerts and manage devices.

**Demo story:**
1. Start the platform; the simulator registers 500 devices.
2. Live charts update; a threshold breach raises an alert.
3. Run the load test.
4. Restart the processor during the load.
5. Show that published and stored counts match.

## 2. Requirement coverage matrix

Each row is a requirement found in the mapped jobs, in generic words (no company names). `Covered by` points to code or config. `Proof` points to a file in `proof/`.

| Requirement | Covered by | Proof |
|---|---|---|
| .NET and C# backend services and REST APIs | `services/` | test reports |
| Angular and TypeScript web application | `web/` | screenshots |
| SQL, data models, high-volume data | EF Core, rollups, raw store | `logs/load.txt` |
| Microservices and messaging integrations | MQTT bridge and processor | drill log |
| Docker (required) | `Dockerfile`s | CI log |
| Automated testing and good engineering practice | xUnit, Playwright, CI | reports |
| Azure and Kubernetes | `infra/`, `charts/` | `phase2-cloud/resources.txt` |
| Python | `simulator/` | `logs/simulator.txt` |
| MQTT and IoT | Mosquitto, simulator | screenshot |
| MongoDB | raw readings store | `logs/mongo.txt` |
| Event-driven and streaming data | Kafka protocol, Event Hubs | Grafana screenshot |
| Git | Conventional Commits | history |

Mapped jobs (internal, kept out of the repo): 24. Headline items: .NET/C#, Angular, Docker.

## 3. Architecture

```mermaid
flowchart LR
  SIM[Python devices] -->|MQTT| M[Mosquitto]
  M --> B[Bridge .NET]
  B -->|Kafka protocol| EH[(Event Hubs)]
  EH --> P[Processor .NET]
  P --> MG[(MongoDB raw)]
  P --> PG[(PostgreSQL rollups)]
  P -->|alerts| API[API + SignalR]
  API --> UI[Angular dashboard]
```

## 4. Repository layout

```
services/Bridge/  services/Processor/  services/Api/
web/  simulator/
charts/  tests/  load/
infra/  scripts/  docs/  proof/
```

## 5. Features (end-to-end)

### F1: Device registry
- Create, list and disable devices; per-device MQTT credentials.
- **Accept:** a disabled device is rejected.

### F2: Ingestion and processing
- Bridge forwards MQTT to the stream; processor batches, stores raw readings and updates rollups.
- **Accept:** stored count equals published count.

### F3: Alerts
- Threshold rule per device type; alert pushed by SignalR and acknowledged in the UI.
- **Accept:** an injected spike appears within five seconds.

### F4: Dashboard
- Site overview, device list, live chart, alert panel, responsive layout.
- **Accept:** Playwright sees a live value change and acknowledges an alert.

### F5: Operations
- Health probes, OpenTelemetry traces, lag and throughput dashboard, restart drill script.
- **Accept:** the dashboard shows lag rising and draining.

## 6. Data model

- `devices(id, site, type, enabled)` in PostgreSQL
- `rollups_hourly(device_id, hour, min, max, avg, count)`
- `alerts(id, device_id, value, raised_at, acked_at)`
- `readings` collection in MongoDB with a unique index on device id and sequence

## 7. Interfaces

- **MQTT:** `sites/{site}/devices/{id}/telemetry`.
- **REST:** `/api/devices`, `/api/readings`, `/api/alerts`; SignalR hub `/hubs/live`.
- **UI:** overview, devices, alerts.

## 8. Test plan

| Layer | Test |
|---|---|
| unit | rule evaluation and rollup |
| integration | processor with Testcontainers Kafka, MongoDB and PostgreSQL |
| e2e | Playwright dashboard and alert |
| load | k6 on the API plus simulator at 1,000 readings per second |
| headline | processor restart with count check |

## 9. Phase 1: Local

kind plus Helm runs Mosquitto, Kafka, MongoDB, PostgreSQL, the three services, the web app, Prometheus and Grafana; Docker Compose is the quick development path.

- [ ] `tests/`: xUnit, Vitest, Playwright and k6 reports
- [ ] `logs/`: load, restart drill with counts, simulator, MongoDB counts
- [ ] `screenshots/`:
  - `01-overview.png` sites and live values
  - `02-device-chart.png` live chart with alert
  - `03-grafana-lag.png` lag during the restart
  - `04-mobile.png` phone width

## 10. Phase 2: Cloud (Azure)

| Local | Azure |
|---|---|
| kind | AKS |
| Kafka | Event Hubs (Kafka endpoint) |
| PostgreSQL pod | PostgreSQL Flexible Server |
| local images | ACR |
| Kubernetes secrets | Key Vault with CSI driver |

`scripts/deploy.sh`:
1. Apply Terraform.
2. Build and push images to ACR.
3. Install the Helm chart, migrate and seed.
4. Run Playwright, the load run and the restart drill.

- [ ] `screenshots/01-cloud-overview.png`, `02-cloud-lag.png`
- [ ] `logs/cloud-drill.txt`, `resources.txt`

## 11. Phase 3: Destroy

`scripts/destroy.sh` uninstalls the chart, runs `terraform destroy` and purges Key Vault. `verify-destroyed.sh` checks `az group exists` is false, the node resource group is gone and no vault is soft-deleted.

## 12. Out of scope

No real devices, firmware, OTA updates or user management beyond one operator login.
