using Locaccessum.Infrastructure.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Locaccessum.Api.HealthChecks;

public class DatabaseHealthCheck(LocaccessumDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var canConnect = await db.Database.CanConnectAsync(ct);
        return canConnect
            ? HealthCheckResult.Healthy("Postgres reachable.")
            : HealthCheckResult.Unhealthy("Cannot reach Postgres.");
    }
}
