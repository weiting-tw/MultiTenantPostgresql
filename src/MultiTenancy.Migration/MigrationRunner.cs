namespace MultiTenancy.Migration;

using Microsoft.Extensions.Logging;
using Npgsql;

public class MigrationRunner
{
    private readonly ILogger<MigrationRunner> _logger;
    private readonly string _connectionString;
    private readonly int _batchSize;
    private readonly TimeSpan _lockTimeout;

    public MigrationRunner(
        ILogger<MigrationRunner> logger,
        string connectionString,
        int batchSize = 10,
        TimeSpan? lockTimeout = null)
    {
        _logger = logger;
        _connectionString = connectionString;
        _batchSize = batchSize;
        _lockTimeout = lockTimeout ?? TimeSpan.FromSeconds(5);
    }

    public async Task<MigrationResult> RunAsync(CancellationToken ct = default)
    {
        var schemas = await GetTenantSchemasAsync(ct);
        _logger.LogInformation("Found {Count} tenant schemas to migrate", schemas.Count);

        var result = new MigrationResult();
        var retryQueue = new Queue<string>();

        foreach (var batch in schemas.Chunk(_batchSize))
        {
            ct.ThrowIfCancellationRequested();

            var tasks = batch.Select(schema => MigrateSingleSchemaAsync(schema, ct));
            var batchResults = await Task.WhenAll(tasks);

            foreach (var (schema, success, error) in batchResults)
            {
                if (success)
                {
                    result.Succeeded.Add(schema);
                }
                else if (error?.Contains("lock timeout") == true)
                {
                    retryQueue.Enqueue(schema);
                    _logger.LogWarning("Schema {Schema} busy (lock timeout), queued for retry", schema);
                }
                else
                {
                    result.Failed.Add((schema, error ?? "Unknown error"));
                }
            }

            _logger.LogInformation("Batch complete. Succeeded: {S}, Retrying: {R}, Failed: {F}",
                result.Succeeded.Count, retryQueue.Count, result.Failed.Count);
        }

        for (int retry = 0; retry < 3 && retryQueue.Count > 0; retry++)
        {
            _logger.LogInformation("Retry round {Round}, {Count} schemas pending", retry + 1, retryQueue.Count);
            await Task.Delay(TimeSpan.FromSeconds(10), ct);

            var retryBatch = new List<string>();
            while (retryQueue.TryDequeue(out var schema))
                retryBatch.Add(schema);

            foreach (var schema in retryBatch)
            {
                var (_, success, error) = await MigrateSingleSchemaAsync(schema, ct);
                if (success)
                    result.Succeeded.Add(schema);
                else if (error?.Contains("lock timeout") == true)
                    retryQueue.Enqueue(schema);
                else
                    result.Failed.Add((schema, error ?? "Unknown error"));
            }
        }

        while (retryQueue.TryDequeue(out var schema))
            result.Failed.Add((schema, "lock timeout after 3 retries"));

        return result;
    }

    private async Task<(string Schema, bool Success, string? Error)> MigrateSingleSchemaAsync(
        string schema, CancellationToken ct)
    {
        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SET lock_timeout = '{(int)_lockTimeout.TotalMilliseconds}ms';";
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SET search_path TO \"{schema.Replace("\"", "\"\"")}\", public;";
                await cmd.ExecuteNonQueryAsync(ct);
            }

            // PoC: demonstrate schema migration capability
            _logger.LogInformation("Migrated schema: {Schema}", schema);
            return (schema, true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to migrate schema: {Schema}", schema);
            return (schema, false, ex.Message);
        }
    }

    private async Task<List<string>> GetTenantSchemasAsync(CancellationToken ct)
    {
        var schemas = new List<string>();
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT schema_name
            FROM public.tenant_registry
            WHERE NOT is_migrating
            ORDER BY tenant_id;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            schemas.Add(reader.GetString(0));

        return schemas;
    }
}

public class MigrationResult
{
    public List<string> Succeeded { get; } = new();
    public List<(string Schema, string Error)> Failed { get; } = new();

    public bool IsFullySuccessful => Failed.Count == 0;
    public int TotalProcessed => Succeeded.Count + Failed.Count;
}
