namespace MultiTenancy.Tests;

using FluentAssertions;
using MultiTenancy.Tests.TestFixtures;
using Npgsql;
using Xunit;

public class TenantIsolationTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public TenantIsolationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Tenant1_Cannot_See_Tenant2_Data()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using var setPath = conn.CreateCommand();
        setPath.CommandText = "SET search_path TO tenant_dev_001, public;";
        await setPath.ExecuteNonQueryAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT title FROM knowledge_articles ORDER BY title;";
        var titles = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            titles.Add(reader.GetString(0));

        titles.Should().HaveCount(2);
        titles.Should().AllSatisfy(t => t.Should().StartWith("Tenant 1"));
    }

    [Fact]
    public async Task Different_Tenants_Have_Different_Data_Counts()
    {
        var expected = new Dictionary<string, int>
        {
            ["tenant_dev_001"] = 2,
            ["tenant_dev_002"] = 1,
            ["tenant_dev_003"] = 3
        };

        foreach (var (schema, expectedCount) in expected)
        {
            await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();

            await using var setPath = conn.CreateCommand();
            setPath.CommandText = $"SET search_path TO {schema}, public;";
            await setPath.ExecuteNonQueryAsync();

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM knowledge_articles;";
            var count = (long)(await cmd.ExecuteScalarAsync())!;

            count.Should().Be(expectedCount, $"Schema {schema} should have {expectedCount} articles");
        }
    }

    [Fact]
    public async Task Cross_Tenant_Insert_Is_Isolated()
    {
        await using var conn1 = new NpgsqlConnection(_fixture.ConnectionString);
        await conn1.OpenAsync();
        await using (var cmd = conn1.CreateCommand())
        {
            cmd.CommandText = "SET search_path TO tenant_dev_001, public;";
            await cmd.ExecuteNonQueryAsync();
        }
        await using (var cmd = conn1.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO knowledge_articles (title, content) VALUES ('Isolation Test', 'test');";
            await cmd.ExecuteNonQueryAsync();
        }

        await using var conn2 = new NpgsqlConnection(_fixture.ConnectionString);
        await conn2.OpenAsync();
        await using (var cmd = conn2.CreateCommand())
        {
            cmd.CommandText = "SET search_path TO tenant_dev_002, public;";
            await cmd.ExecuteNonQueryAsync();
        }
        await using var query = conn2.CreateCommand();
        query.CommandText = "SELECT COUNT(*) FROM knowledge_articles WHERE title = 'Isolation Test';";
        var count = (long)(await query.ExecuteScalarAsync())!;

        count.Should().Be(0, "Tenant 2 should not see Tenant 1's data");
    }
}
