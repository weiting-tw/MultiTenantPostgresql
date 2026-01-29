namespace MultiTenancy.Api.HealthChecks;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MultiTenancy.Core;
using Npgsql;

public class TenantHealthCheck : IHealthCheck
{
    private readonly ITenantStore _tenantStore;
    private readonly MultiTenancyOptions _options;

    public TenantHealthCheck(ITenantStore tenantStore, IOptions<MultiTenancyOptions> options)
    {
        _tenantStore = tenantStore;
        _options = options.Value;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken ct = default)
    {
        var tenants = await _tenantStore.GetAllAsync(ct);
        var results = new Dictionary<string, object>();
        var allHealthy = true;

        foreach (var tenant in tenants)
        {
            try
            {
                var connStr = tenant.BuildConnectionString(_options.ConnectionStringTemplate);
                await using var conn = new NpgsqlConnection(connStr);
                await conn.OpenAsync(ct);

                await using var cmd = conn.CreateCommand();
                var quoted = tenant.SchemaName.Replace("\"", "\"\"");
                cmd.CommandText = $"SET search_path TO \"{quoted}\"; SELECT 1;";
                await cmd.ExecuteScalarAsync(ct);

                results[tenant.TenantId] = "healthy";
            }
            catch (Exception ex)
            {
                results[tenant.TenantId] = $"unhealthy: {ex.Message}";
                allHealthy = false;
            }
        }

        return allHealthy
            ? HealthCheckResult.Healthy("All tenants accessible", results)
            : HealthCheckResult.Degraded("Some tenants inaccessible", data: results);
    }
}
