using IotTelemetry.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace IotTelemetry.Api;

/// <summary>"dotnet Api.dll migrate" brings the schema up to date and ends. It runs before the API starts.</summary>
public static class Migration
{
    public static async Task Run(IServiceProvider services)
    {
        var log = services.GetRequiredService<ILogger<PlatformDb>>();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var db = await services.GetRequiredService<IDbContextFactory<PlatformDb>>().CreateDbContextAsync();
                await db.Database.MigrateAsync();
                log.LogInformation("Schema is up to date");
                return;
            }
            catch (Exception e) when (attempt < 60)
            {
                log.LogInformation("Database is not ready: {Reason}", e.Message);
                await Task.Delay(2000);
            }
        }
    }
}
