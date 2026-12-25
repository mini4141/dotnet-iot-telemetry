using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace IotTelemetry.Shared;

public static class Observability
{
    public const string TraceParent = "traceparent";
    public static readonly ActivitySource Traces = new("IotTelemetry");
    public static readonly Meter Meter = new("IotTelemetry");

    /// <summary>JSON logs, metrics pushed to Prometheus and traces to Jaeger over OTLP, and a health endpoint.</summary>
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder, string service)
    {
        builder.Logging.ClearProviders().AddJsonConsole(o => (o.UseUtcTimestamp, o.TimestampFormat) = (true, "O"))
            .AddFilter("Microsoft", LogLevel.Warning).AddFilter("System", LogLevel.Warning);
        builder.Services.AddHealthChecks();

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(service, serviceInstanceId: Environment.MachineName));
        if (builder.Configuration["OTLP_METRICS_URL"] is { Length: > 0 } metricsUrl)
        {
            telemetry.WithMetrics(m => m
                .AddMeter(Meter.Name)
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation()
                .AddOtlpExporter((o, reader) =>
                {
                    o.Endpoint = new Uri(metricsUrl);
                    o.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.HttpProtobuf;
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = 2_000;
                }));
        }
        if (builder.Configuration["OTLP_TRACES_URL"] is { Length: > 0 } tracesUrl)
        {
            // One reading in 500 is traced from MQTT to the databases; API requests are always traced.
            var ratio = builder.Configuration.GetSection("TRACE_RATIO").Value is { } r ? double.Parse(r) : 1;
            telemetry.WithTracing(t => t
                .AddSource(Traces.Name)
                .AddAspNetCoreInstrumentation(o => o.Filter = c =>
                    !c.Request.Path.StartsWithSegments("/healthz") && !c.Request.Path.StartsWithSegments("/hubs"))
                .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(ratio)))
                .AddOtlpExporter(o =>
                {
                    o.Endpoint = new Uri(tracesUrl);
                    o.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.HttpProtobuf;
                }));
        }
        return builder;
    }
}
