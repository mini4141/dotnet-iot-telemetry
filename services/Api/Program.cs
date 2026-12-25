using System.Security.Cryptography;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using IotTelemetry.Api;
using IotTelemetry.Shared;
using IotTelemetry.Shared.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddObservability("api");
builder.Services.AddStores(builder.Configuration);

if (args is ["migrate"])
{
    await Migration.Run(builder.Build().Services);
    return;
}

builder.Services.AddSingleton<StreamConfig>();
builder.Services.AddSingleton<BrokerAccounts>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BrokerAccounts>());
builder.Services.AddSingleton<LagMonitor>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<LagMonitor>());
builder.Services.AddSingleton<LatestValues>();
builder.Services.AddHostedService<LiveValues>();
builder.Services.AddHostedService<AlertListener>();
builder.Services.AddSignalR();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
builder.Services.AddAuthorization();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "session";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/healthz");
app.MapOpenApi();
app.MapHub<LiveHub>("/hubs/live").RequireAuthorization();

app.MapPost("/api/session", async (Login login, IConfiguration config, HttpContext http) =>
{
    var expected = SHA256.HashData(Encoding.UTF8.GetBytes(config.Required("OPERATOR_PASSWORD")));
    var actual = SHA256.HashData(Encoding.UTF8.GetBytes(login.Password ?? ""));
    if (login.User != "operator" || !CryptographicOperations.FixedTimeEquals(expected, actual))
        return Results.Problem("User or password is wrong.", statusCode: StatusCodes.Status401Unauthorized);
    var identity = new ClaimsIdentity([new(ClaimTypes.Name, login.User)], CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(new ClaimsPrincipal(identity));
    return Results.NoContent();
}).WithTags("Session");

var api = app.MapGroup("/api").RequireAuthorization();
api.MapGet("/session", (ClaimsPrincipal user) => new { user = user.Identity!.Name }).WithTags("Session");
api.MapDelete("/session", (HttpContext http) => http.SignOutAsync()).WithTags("Session");
api.MapGroup("/devices").WithTags("Devices").MapDevices();
api.MapGroup("/readings").WithTags("Readings").MapReadings();
api.MapGroup("/alerts").WithTags("Alerts").MapAlerts();
api.MapGet("/stats", Stats.Get).WithTags("Operations");

app.Run();

internal sealed record Login(string? User, string? Password);
