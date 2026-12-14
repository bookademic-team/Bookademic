using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Bookademic.Api.Infrastructure;

/// <summary>GET /health → 200 "Healthy" when PostgreSQL answers, 503 otherwise (NFR-REL-07 compose healthcheck).</summary>
internal sealed class DatabaseHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(ct);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database is not reachable.", ex);
        }
    }
}
