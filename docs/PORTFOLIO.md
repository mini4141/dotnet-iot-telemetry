# .NET IoT Telemetry Platform

**500 simulated machines publish readings over MQTT. .NET services stream them through Kafka or Azure Event Hubs into MongoDB and PostgreSQL, and an Angular dashboard shows values and alerts live. Kill the processing service while 1,000 readings per second arrive, and no reading is lost or counted twice.**

Repository: https://github.com/mini4141/dotnet-iot-telemetry

## The problem

Factories send readings all day, and operators need to see trouble within seconds. The services in between get restarted: by a deployment, a crash or a node that goes away. A platform that loses readings then has gaps nobody can explain, and one that repeats them shows wrong averages.

The one provable behaviour: **with the processor killed twice under load, the number of readings published by the devices equals the number stored in MongoDB and the number counted in the PostgreSQL rollups.** The machines are simulated and all data is synthetic.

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

1. Each device signs in to the broker with its own account, which the API creates. Disabling a device in the dashboard makes the broker reject it.
2. The bridge forwards readings to the stream, keyed by device, so that the order per device stays.
3. The processor stores raw readings in MongoDB, and hourly rollups and alerts in PostgreSQL.
4. The API reads the stream for live values and gets new alerts from the database. Both reach the browser over SignalR.

## How no reading is lost or counted twice

- **Confirm last.** The bridge acknowledges an MQTT message only after the stream has stored it. The processor commits its offset only after both databases have accepted the batch. A crash therefore repeats work and never skips it.
- **Repeating is harmless.** MongoDB has a unique index on device and sequence number. PostgreSQL keeps the last counted number per device and updates it in the same transaction as the rollups.
- **A real crash.** The drill sends SIGKILL to the process. Deleting the pod would first ask it politely to stop.
- **Counts from the source.** The published number is what the broker acknowledged to the devices, not what the services believe they received.

## Results

| | Laptop (kind) | Azure (AKS, Event Hubs) |
|---|---|---|
| Published by the devices | 60,080 | 62,051 |
| Stored in MongoDB | 60,080 | 62,051 |
| Counted in PostgreSQL | 60,080 | 62,051 |
| Processor killed | 2 times | 2 times |
| Most readings waiting | 18,220 | 40,517 |
| Drained after the load ended | 10 s | 57 s |
| API p95 with 20 users under load | 152 ms | 114 ms |
| Alert visible after the request for a spike | 1.4 s | 2.6 s |

In Azure the backlog was larger because Kubernetes waited longer before the second restart, and because writes to the databases took longer. The drain time includes that wait.

## Stack and requirements

| Requirement in the target role | Where it is shown |
|---|---|
| .NET and C# services, REST APIs | .NET 10 minimal API with OpenAPI, two worker services, EF Core migrations |
| Angular and TypeScript | Angular 19 with standalone components, RxJS and SignalR, usable at phone width with 500 devices |
| SQL, data models, high volume | Hourly rollups by upsert, a partial unique index for open alerts, 1,000 readings per second |
| Microservices and messaging | MQTT with Mosquitto, Kafka protocol, one consumer group per purpose |
| MongoDB | Raw readings with a unique index |
| Python | Fleet of 500 devices with one MQTT connection each |
| Docker and Kubernetes | One Helm chart for kind and AKS |
| Azure and infrastructure as code | Terraform for AKS, ACR, Event Hubs, PostgreSQL Flexible Server, Key Vault, Log Analytics |
| Automated tests | xUnit, Testcontainers, Vitest, Playwright, k6, and the restart drill in CI |
| Observability | OpenTelemetry metrics and traces, Prometheus, Grafana, JSON logs |

## Screenshots

| | |
|---|---|
| Five sites on Azure, one dot per machine | ![Overview on Azure](../proof/phase2-cloud/screenshots/01-cloud-overview.png) |
| A machine crosses its limit | ![Device on Azure](../proof/phase2-cloud/screenshots/03-cloud-device.png) |
| Waiting readings during the drill on Azure | ![Grafana on Azure](../proof/phase2-cloud/screenshots/02-cloud-lag.png) |
| The same on the laptop | ![Grafana on kind](../proof/phase1-local/screenshots/03-grafana-lag.png) |
| Phone width | ![Mobile](../proof/phase1-local/screenshots/04-mobile.png) |

## What was hard

- **Two databases, no shared transaction.** MongoDB and PostgreSQL cannot commit together. The order of writes and a repeatable second attempt replace the shared transaction.
- **Measuring while the measured part is down.** The backlog matters most when the processor is dead, so the processor cannot report it. The API compares the offsets instead.
- **A drill that could not crash twice.** Kubernetes waits longer after every crash. When the drill ran again soon after an earlier one, the second kill met a container that was not running. The drill now starts from a new pod and kills only a running process.
- **A chart that lied.** Grafana showed a flat 4.75 seconds per batch. The histogram had buckets made for milliseconds while the values were seconds, so every batch fell into the first one. With fitting buckets the real value is about a quarter of a second on the laptop, and up to about 1.8 seconds on Azure.

## Limits

- MongoDB and Mosquitto run as single instances in the cluster. The proof covers a crash of the processor, not the loss of a node or disk.
- The stream keeps readings for one day. A processor that is down for longer would lose some.
- The device chart draws a straight line across a period without readings.
- The cloud dashboard used plain HTTP on an IP address with a random password, because a certificate needs a domain.

## Cloud cost

The stack existed for 27 minutes, 8 of them spent on deletion. From public hourly prices of about US$1.10 for everything together, the estimate is about US$0.50. Most of that is two AKS nodes and a two-core PostgreSQL server, the smallest sizes the subscription may use in the region. There is no NAT gateway. One script removes every resource and another checks it.

## How to reproduce

```bash
scripts/dev-up.sh            # dashboard on http://localhost:8088
scripts/drill.sh 1000        # load, two crashes, comparison
scripts/test-all.sh          # every test layer
scripts/deploy.sh            # Azure, after az login
scripts/capture-proof.sh phase2-cloud
scripts/destroy.sh && scripts/verify-destroyed.sh
```

The [proof index](../proof/README.md) lists every artifact.
