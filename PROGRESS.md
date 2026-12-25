# Progress

Cloud window: 2026-12-25 20:13 to 20:40 UTC (27 minutes). Everything is destroyed and verified.

## Machine baseline (2026-12-25, before the build)

- Free on C: 42 GB of 238 GB. `docker_data.vhdx`: 11.17 GiB.
- Docker: 3 images (2.84 GB), 3 containers, 10 volumes (892 MB), 0 B build cache, network `kind` present, no kind cluster.
- Containers: `roblox-trend-analytics-postgres-1`, `casebook-embeddings`, `casebook-vector-db`.
- Package caches of this project live in `.local/`, so the shared caches do not grow.

## Phases

- [x] Phase 0, scaffold
- [x] Phase 1, local
- [x] Phase 2, cloud showcase
- [x] Phase 3, destroy
- [x] Phase 4, write-up

## Coverage (SPECS.md section 2)

- [x] .NET and C# backend services and REST APIs: `services/`
- [x] Angular and TypeScript web application: `web/`
- [x] SQL, data models, high-volume data: `services/Shared/Data/`, `services/Processor/BatchWriter.cs`
- [x] Microservices and messaging integrations: `services/Bridge/`, `services/Processor/`
- [x] Docker: `services/Dockerfile`, `web/Dockerfile`, `simulator/Dockerfile`
- [x] Automated testing and good engineering practice: `tests/`, `.github/workflows/ci.yml`
- [x] Azure and Kubernetes: `infra/`, `charts/iot-telemetry/`
- [x] Python: `simulator/`
- [x] MQTT and IoT: `services/Api/BrokerAccounts.cs`, `simulator/`
- [x] MongoDB: `services/Shared/Stores.cs`
- [x] Event-driven and streaming data: `services/Shared/StreamConfig.cs`
- [x] Git: Conventional Commits

## Phase 1 proof (SPECS.md section 9)

- [x] `tests/`: xUnit, Vitest, Playwright and k6 reports
- [x] `logs/`: load, restart drill with counts, simulator, MongoDB counts
- [x] `screenshots/01-overview.png`
- [x] `screenshots/02-device-chart.png`
- [x] `screenshots/03-grafana-lag.png`
- [x] `screenshots/04-mobile.png`

## Phase 2 proof (SPECS.md section 10)

- [x] `screenshots/01-cloud-overview.png`
- [x] `screenshots/02-cloud-lag.png`
- [x] `logs/cloud-drill.txt`
- [x] `resources.txt`

## Phase 3 proof (SPECS.md section 11)

- [x] `phase3-destroy/verify-destroyed.txt`: resource group gone, node resource group gone, no soft-deleted vault
