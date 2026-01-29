namespace MultiTenancy.Tests;

using Xunit;
using FluentAssertions;
using MultiTenancy.Core;

public class TenantInfoTests
{
    private static TenantInfo CreateTenant(
        string id = "t1", string schema = "schema_t1", string host = "db.example.com",
        int port = 5432, string db = "bizform") =>
        new()
        {
            TenantId = id, TenantName = "Test", Tier = TenantTier.Professional,
            Host = host, Port = port, DatabaseName = db, SchemaName = schema
        };

    [Fact]
    public void BuildConnectionString_Replaces_Host_Port_Database()
    {
        var tenant = CreateTenant(host: "prod-db", port: 6432, db: "mydb");
        var result = tenant.BuildConnectionString("Host=placeholder;Port=5432;Database=placeholder;Username=app");

        result.Should().Contain("Host=prod-db");
        result.Should().Contain("Port=6432");
        result.Should().Contain("Database=mydb");
        result.Should().Contain("Username=app");
    }

    [Fact]
    public void BuildConnectionString_Preserves_Extra_Parameters()
    {
        var tenant = CreateTenant();
        var result = tenant.BuildConnectionString("Host=x;Database=x;Pooling=true;MinPoolSize=0;Timeout=30");

        result.Should().ContainEquivalentOf("Pooling=true");
        result.Should().Contain("Timeout=30");
    }

    [Fact]
    public void DefaultValues_Are_Correct()
    {
        var tenant = CreateTenant();
        tenant.Port.Should().Be(5432);
        tenant.ConnectionLimit.Should().Be(50);
        tenant.StatementTimeout.Should().Be(TimeSpan.FromSeconds(30));
        tenant.WorkMem.Should().Be("4MB");
    }

    [Fact]
    public void TenantInfo_Is_Immutable_Record()
    {
        var t1 = CreateTenant(id: "a", schema: "s1");
        var t2 = CreateTenant(id: "a", schema: "s1");
        // Records have value equality
        t1.Should().Be(t2);
    }
}
