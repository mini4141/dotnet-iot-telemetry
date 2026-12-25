{{- define "labels" -}}
app.kubernetes.io/part-of: iot-telemetry
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end }}

{{- define "secretKeys" -}}
OPERATOR_PASSWORD DEVICE_KEY POSTGRES_PASSWORD MONGO_PASSWORD MQTT_ADMIN_PASSWORD MQTT_BRIDGE_PASSWORD GRAFANA_PASSWORD
{{- if not .Values.local.kafka }} EVENTHUBS_CONNECTION{{ end }}
{{- end }}

{{/* Values that a container reads from platform-secrets: include "secretEnv" (list "A" "B") */}}
{{- define "secretEnv" -}}
{{- range . }}
- name: {{ . }}
  valueFrom: { secretKeyRef: { name: platform-secrets, key: {{ . }} } }
{{- end }}
{{- end }}

{{- define "databaseEnv" -}}
{{- include "secretEnv" (list "POSTGRES_PASSWORD" "MONGO_PASSWORD") }}
- name: POSTGRES_CONNECTION
  value: Host={{ .Values.postgres.host }};Database=telemetry;Username=telemetry;Password=$(POSTGRES_PASSWORD);SSL Mode={{ .Values.postgres.sslMode }};GSS Encryption Mode=Disable
- name: MONGO_CONNECTION
  value: mongodb://telemetry:$(MONGO_PASSWORD)@mongo:27017/?authSource=admin
{{- end }}

{{- define "streamEnv" -}}
- { name: KAFKA_BOOTSTRAP, value: {{ .Values.kafka.bootstrap | quote }} }
{{- if not .Values.local.kafka }}
{{- include "secretEnv" (list "EVENTHUBS_CONNECTION") }}
{{- end }}
{{- end }}

{{- define "telemetryEnv" -}}
- { name: OTLP_METRICS_URL, value: "http://prometheus:9090/api/v1/otlp/v1/metrics" }
- { name: OTLP_TRACES_URL, value: "http://jaeger:4318/v1/traces" }
{{- end }}

{{- define "probes" -}}
startupProbe: { httpGet: { path: /healthz, port: 8080 }, periodSeconds: 2, failureThreshold: 60 }
readinessProbe: { httpGet: { path: /healthz, port: 8080 }, periodSeconds: 5 }
livenessProbe: { httpGet: { path: /healthz, port: 8080 }, periodSeconds: 10, timeoutSeconds: 5 }
{{- end }}

{{- define "restricted" -}}
securityContext:
  allowPrivilegeEscalation: false
  capabilities: { drop: [ALL] }
{{- end }}
