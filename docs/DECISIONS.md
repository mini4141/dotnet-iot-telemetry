# Decisions

| Date | Decision | Reason |
|---|---|---|
| 2026-12-25 | The processor writes MongoDB first, then rollups, alerts and a watermark per device in one PostgreSQL transaction, and commits the offset last. | A crash at any point only repeats work. The unique index and the watermark make the repetition harmless. |
| 2026-12-25 | Sequence numbers start at the clock in milliseconds and grow by one. | They keep growing when a device restarts, without storage on the device. |
| 2026-12-25 | Each device has its own MQTT account, written by the API through the dynamic security plugin of Mosquitto. | Disabling a device is enforced by the broker and closes its connection. |
| 2026-12-25 | Device passwords are an HMAC of the device id. | Nothing secret is stored per device, and a broker that lost its state can be filled again. |
| 2026-12-25 | The bridge acknowledges an MQTT message only after the stream has stored it. | Otherwise a crash of the bridge would lose readings. |
| 2026-12-25 | The API reads the stream itself for live values; alerts come by PostgreSQL `NOTIFY` from the transaction that stores them. | Live values do not depend on the processor, and an alert is pushed only if it is stored. |
| 2026-12-25 | The lag is measured by the API, not by the processor. | It matters most while the processor is down. |
| 2026-12-25 | One open alert per device, by a partial unique index. | A machine above its limit would raise one alert per reading. |
| 2026-12-25 | Services push metrics over OTLP to Prometheus and traces to Jaeger. Jaeger was added. | The Prometheus exporter for ASP.NET Core exists only as a beta, and traces need a place to be seen. |
| 2026-12-25 | One reading in 500 is traced. | At 1,000 readings per second, more would only cost memory. |
| 2026-12-25 | The restart drill kills the process with SIGKILL inside the pod (`shareProcessNamespace`). | Deleting a pod sends SIGTERM first, which is a tidy stop and not a crash. |
| 2026-12-25 | The chart is own SVG code, without a chart library. | One line, one limit and a cursor need little code. |
| 2026-12-25 | Vitest runs through the Analog plugin 1.22. | The Vitest builder of Angular itself starts with version 20. |
| 2026-12-25 | Newer patch versions of the MongoDB driver and of the OpenAPI package were chosen after the NuGet audit. | The first choice pulled in packages with known vulnerabilities; the build treats these warnings as errors. |
| 2026-12-25 | Host tools: .NET SDK 10.0.404, Node.js 24, pnpm 10.26, kind 0.33, Helm 4.3, Terraform 1.17. Images and CI use Node.js 22. | They were installed already; nothing new was installed. |
| 2026-12-25 | AKS nodes are `Standard_FX2ms_v2` and PostgreSQL is `GP_Standard_D2ds_v4`. | The small sizes are refused for this subscription in southeastasia, as seen in earlier projects. |
| 2026-12-25 | Log Analytics keeps 30 days. | The lowest value the SKU accepts; the workspace is destroyed with the stack. |
| 2026-12-25 | The cloud dashboard is served over HTTP on an IP address, with a random password that exists only for the showcase. | A certificate needs a domain, which is out of scope. Grafana and all brokers and databases stay private. |
