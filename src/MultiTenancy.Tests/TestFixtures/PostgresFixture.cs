namespace MultiTenancy.Tests.TestFixtures;

using Testcontainers.PostgreSql;
using Xunit;

public class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("bizform")
        .WithUsername("postgres")
        .WithPassword("test")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    private static string ResolveSqlPath(string relativePath)
    {
        var assemblyDir = Path.GetDirectoryName(typeof(PostgresFixture).Assembly.Location)!;
        var dir = new DirectoryInfo(assemblyDir);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "infra", "sql")))
            dir = dir.Parent;

        if (dir == null)
            throw new InvalidOperationException(
                $"Cannot find solution root with infra/sql from {assemblyDir}. " +
                "Ensure the test is run from within the solution directory.");

        return Path.Combine(dir.FullName, relativePath);
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await _container.ExecScriptAsync(
            File.ReadAllText(ResolveSqlPath("infra/sql/init-security.sql")));
        await _container.ExecScriptAsync(
            File.ReadAllText(ResolveSqlPath("infra/sql/init-dev-tenants.sql")));
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();
}
