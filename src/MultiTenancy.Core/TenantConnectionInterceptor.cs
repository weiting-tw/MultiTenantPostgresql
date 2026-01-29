namespace MultiTenancy.Core;

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Npgsql;

public class TenantConnectionInterceptor : DbConnectionInterceptor
{
    private readonly ITenantService _tenantService;
    private readonly ILogger<TenantConnectionInterceptor> _logger;

    public TenantConnectionInterceptor(
        ITenantService tenantService,
        ILogger<TenantConnectionInterceptor> logger)
    {
        _tenantService = tenantService;
        _logger = logger;
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        SetSearchPath(connection);
        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        SetSearchPath(connection);
        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    private void SetSearchPath(DbConnection connection)
    {
        var tenant = _tenantService.GetCurrentTenant();
        if (tenant is null)
        {
            _logger.LogWarning("No tenant context available. Connection will use jail schema (Trapdoor).");
            return;
        }

        var schema = tenant.SchemaName;

        using var cmd = connection.CreateCommand();
        cmd.CommandText = $"SET search_path TO {QuoteIdentifier(schema)}, public;";
        cmd.ExecuteNonQuery();

        using var verifyCmd = connection.CreateCommand();
        verifyCmd.CommandText = "SHOW search_path;";
        var currentPath = verifyCmd.ExecuteScalar()?.ToString();

        if (currentPath == null || !currentPath.Contains(schema, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"search_path verification failed. Expected schema '{schema}' in path, got '{currentPath}'. " +
                "This is a critical security violation - aborting to prevent cross-tenant data access.");
        }

        _logger.LogDebug("Set search_path to '{Schema}' for tenant '{TenantId}'", schema, tenant.TenantId);
    }

    private static string QuoteIdentifier(string identifier)
    {
        return "\"" + identifier.Replace("\"", "\"\"") + "\"";
    }
}
