# Progress

Cloud window: not started.

## Machine baseline (2026-12-25, before the build)

- Free on C: 42 GB of 238 GB. `docker_data.vhdx`: 11.17 GiB.
- Docker: 3 images (2.84 GB), 3 containers, 10 volumes (892 MB), 0 B build cache, network `kind` present, no kind cluster.
- Containers: `roblox-trend-analytics-postgres-1`, `casebook-embeddings`, `casebook-vector-db`.
- Package caches of this project live in `.local/`, so the shared caches do not grow.

## Phases

- [ ] Phase 0, scaffold
- [ ] Phase 1, local
- [ ] Phase 2, cloud showcase
- [ ] Phase 3, destroy
- [ ] Phase 4, write-up

## Coverage (SPECS.md section 2)

- [ ] .NET and C# backend services and REST APIs: `services/`
- [ ] Angular and TypeScript web application: `web/`
- [ ] SQL, data models, high-volume data: `services/Shared/Data/`, `services/Processor/BatchWriter.cs`
- [ ] Microservices and messaging integrations: `services/Bridge/`, `services/Processor/`
- [ ] Docker: `services/Dockerfile`, `web/Dockerfile`, `simulator/Dockerfile`
- [ ] Automated testing and good engineering practice: `tests/`, `.github/workflows/ci.yml`
- [ ] Azure and Kubernetes: `infra/`, `charts/iot-telemetry/`
- [ ] Python: `simulator/`
- [ ] MQTT and IoT: `services/Api/BrokerAccounts.cs`, `simulator/`
- [ ] MongoDB: `services/Shared/Stores.cs`
- [ ] Event-driven and streaming data: `services/Shared/StreamConfig.cs`
- [ ] Git: Conventional Commits

## Phase 1 proof (SPECS.md section 9)

- [ ] `tests/`: xUnit, Vitest, Playwright and k6 reports
- [ ] `logs/`: load, restart drill with counts, simulator, MongoDB counts
- [ ] `screenshots/01-overview.png`
- [ ] `screenshots/02-device-chart.png`
- [ ] `screenshots/03-grafana-lag.png`
- [ ] `screenshots/04-mobile.png`

## Phase 2 proof (SPECS.md section 10)

- [ ] `screenshots/01-cloud-overview.png`
- [ ] `screenshots/02-cloud-lag.png`
- [ ] `logs/cloud-drill.txt`
- [ ] `resources.txt`

## Phase 3 proof (SPECS.md section 11)

- [ ] `phase3-destroy/verify-destroyed.txt`: resource group gone, node resource group gone, no soft-deleted vault
