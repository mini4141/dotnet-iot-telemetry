# .NET IoT Telemetry Platform

[![CI](https://github.com/mini4141/dotnet-iot-telemetry/actions/workflows/ci.yml/badge.svg)](https://github.com/mini4141/dotnet-iot-telemetry/actions/workflows/ci.yml)

500 simulated machines on five sites publish readings over MQTT. .NET services move them through Kafka or Azure Event Hubs into MongoDB and PostgreSQL, raise alerts, and an Angular dashboard shows it all live.

**The behaviour this repository proves:** kill the processing service with SIGKILL while 1,000 readings per second arrive, and afterwards the devices, MongoDB and PostgreSQL agree on the number of readings.

- [What was built and what it shows](docs/PORTFOLIO.md)
- [Proof: screenshots, logs and test reports](proof/README.md)
- [Decisions](docs/DECISIONS.md) and [use of AI tools](docs/AI_USAGE.md)

## Architecture

```mermaid
flowchart LR
  SIM[Python devices] -->|MQTT, QoS 1| M[Mosquitto]
  M --> B[Bridge .NET]
  B -->|Kafka protocol| EH[(Kafka or Event Hubs)]
  EH --> P[Processor .NET]
  P --> MG[(MongoDB raw readings)]
  P --> PG[(PostgreSQL rollups, alerts)]
  EH -->|live values| API[API + SignalR]
  PG -->|NOTIFY alerts| API
  API -->|accounts| M
  API --> UI[Angular dashboard]
```

| Folder | Content |
|---|---|
| `services/` | `Bridge`, `Processor`, `Api` and the code they share (EF Core model, stream and telemetry set-up) |
| `web/` | Angular 19 dashboard |
| `simulator/` | Python fleet of 500 devices, each with its own MQTT account |
| `charts/` | Helm chart for kind and AKS, with the Grafana dashboard |
| `infra/` | Terraform for Azure |
| `tests/`, `load/` | xUnit, Testcontainers, Playwright, k6 |

## Run it locally

You need Docker, kind, kubectl, Helm, Node.js 22, pnpm and Bash (Git Bash on Windows). The tests also need the .NET 10 SDK.

```bash
scripts/dev-up.sh        # builds the images and installs the chart on a kind cluster
scripts/test-all.sh      # every test layer, ends with the restart drill
scripts/drill.sh 1000    # only the drill
scripts/dev-down.sh      # removes it all
```

The dashboard is at http://localhost:8088 (user `operator`) and Grafana at http://localhost:8300 (user `admin`). Passwords are generated into `.local/.env`. The API describes itself at `/openapi/v1.json`.

For a quick look without Kubernetes, once the images are built: `docker compose --env-file .local/.env up`.

## Run it on Azure

```bash
az login
scripts/deploy.sh             # AKS, ACR, Event Hubs, PostgreSQL, Key Vault, Log Analytics
TARGET=cloud scripts/test-all.sh e2e load drill
scripts/destroy.sh            # always, also after a failed deploy
scripts/verify-destroyed.sh   # fails if anything is left
```

The resources cost money while they exist, so destroy them right after use.
