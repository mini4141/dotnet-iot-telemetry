using IotTelemetry.Processor;
using IotTelemetry.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddObservability("processor");
builder.Services.AddProcessor(builder.Configuration);

var app = builder.Build();
app.MapHealthChecks("/healthz");
app.Run();
