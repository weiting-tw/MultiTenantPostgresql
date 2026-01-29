namespace MultiTenancy.Tests;

using FluentAssertions;
using MultiTenancy.Tests.TestFixtures;
using Npgsql;
using Xunit;

public class SecurityTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public SecurityTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Trapdoor_Schema_Blocks_Query_Without_SearchPath()
    {
        await using var conn = new NpgsqlConnection(
            _fixture.ConnectionString.Replace("Username=postgres", "Username=app_user")
                                     .Replace("Password=test", "Password=dev_password_change_me"));
        await conn.OpenAsync();

        await using var resetCmd = conn.CreateCommand();
        resetCmd.CommandText = "RESET search_path;";
        await resetCmd.ExecuteNonQueryAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM knowledge_articles;";

        var act = async () => await cmd.ExecuteNonQueryAsync();
        await act.Should().ThrowAsync<PostgresException>()
            .WithMessage("*does not exist*");
    }

    [Fact]
    public void TenantId_Sql_Injection_Is_Blocked()
    {
        var invalidIds = new[]
        {
            "'; DROP TABLE users; --",
            "tenant_001; DELETE FROM",
            "../../etc/passwd",
            "<script>alert(1)</script>",
            "tenant_001\"; SET search_path TO tenant_002"
        };

        var validPattern = new System.Text.RegularExpressions.Regex(@"^[0-9a-zA-Z\.\-_]+$");

        foreach (var id in invalidIds)
        {
            validPattern.IsMatch(id).Should().BeFalse(
                $"'{id}' should be rejected by tenant ID validation");
        }
    }

    [Fact]
    public void Valid_TenantIds_Are_Accepted()
    {
        var validIds = new[]
        {
            "dev_001",
            "tenant-abc",
            "TENANT.123",
            "customer_2024-01-01",
            "a1b2c3"
        };

        var validPattern = new System.Text.RegularExpressions.Regex(@"^[0-9a-zA-Z\.\-_]+$");

        foreach (var id in validIds)
        {
            validPattern.IsMatch(id).Should().BeTrue(
                $"'{id}' should be accepted by tenant ID validation");
        }
    }

    [Fact]
    public async Task Public_Schema_Is_Revoked()
    {
        await using var conn = new NpgsqlConnection(
            _fixture.ConnectionString.Replace("Username=postgres", "Username=app_user")
                                     .Replace("Password=test", "Password=dev_password_change_me"));
        await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "CREATE TABLE public.hack_test (id int);";

        var act = async () => await cmd.ExecuteNonQueryAsync();
        await act.Should().ThrowAsync<PostgresException>()
            .WithMessage("*permission denied*");
    }
}
