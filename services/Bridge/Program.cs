using IotTelemetry.Bridge;
using IotTelemetry.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddObservability("bridge");
builder.Services.AddSingleton<StreamConfig>();
builder.Services.AddHostedService<BridgeWorker>();

var app = builder.Build();
app.MapHealthChecks("/healthz");
app.Run();
