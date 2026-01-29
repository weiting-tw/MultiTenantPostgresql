namespace MultiTenancy.Core;

public sealed record TenantInfo
{
    public required string TenantId { get; init; }
    public required string TenantName { get; init; }
    public required TenantTier Tier { get; init; }
    public required string Host { get; init; }
    public int Port { get; init; } = 5432;
    public required string DatabaseName { get; init; }
    public required string SchemaName { get; init; }
    public int ConnectionLimit { get; init; } = 50;
    public TimeSpan StatementTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public string WorkMem { get; init; } = "4MB";

    public string BuildConnectionString(string baseConnectionString)
    {
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Host = Host,
            Port = Port,
            Database = DatabaseName
        };
        return builder.ConnectionString;
    }
}
