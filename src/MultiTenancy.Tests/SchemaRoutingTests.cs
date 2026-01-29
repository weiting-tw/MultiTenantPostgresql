namespace MultiTenancy.Tests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MultiTenancy.Core;
using Xunit;

public class SchemaRoutingTests
{
    private class TestTenantDbContext : TenantDbContext
    {
        public TestTenantDbContext(DbContextOptions options, ITenantService tenantService)
            : base(options, tenantService) { }
    }

    [Fact]
    public void TenantDbContext_Uses_Correct_Schema()
    {
        var tenantService = new FakeTenantService(new TenantInfo
        {
            TenantId = "test_001",
            TenantName = "Test",
            Tier = TenantTier.Professional,
            Host = "localhost",
            DatabaseName = "bizform",
            SchemaName = "tenant_test_001"
        });

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseNpgsql("Host=localhost")
            .Options;

        using var ctx = new TestTenantDbContext(options, tenantService);

        ctx.CurrentSchema.Should().Be("tenant_test_001");
    }

    [Fact]
    public void TenantDbContext_Falls_Back_To_Jail_When_No_Tenant()
    {
        var tenantService = new FakeTenantService(null);

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseNpgsql("Host=localhost")
            .Options;

        using var ctx = new TestTenantDbContext(options, tenantService);

        ctx.CurrentSchema.Should().Be("jail", "Trapdoor Schema should be used when no tenant is available");
    }

    [Fact]
    public void TenantModelCacheKeyFactory_Returns_Different_Keys_For_Different_Schemas()
    {
        var factory = new TenantModelCacheKeyFactory();

        var tenant1 = new FakeTenantService(new TenantInfo
        {
            TenantId = "t1", TenantName = "T1", Tier = TenantTier.Free,
            Host = "h", DatabaseName = "db", SchemaName = "schema_1"
        });
        var tenant2 = new FakeTenantService(new TenantInfo
        {
            TenantId = "t2", TenantName = "T2", Tier = TenantTier.Free,
            Host = "h", DatabaseName = "db", SchemaName = "schema_2"
        });

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseNpgsql("Host=localhost")
            .Options;

        using var ctx1 = new TestTenantDbContext(options, tenant1);
        using var ctx2 = new TestTenantDbContext(options, tenant2);

        var key1 = factory.Create(ctx1, false);
        var key2 = factory.Create(ctx2, false);

        key1.Should().NotBe(key2, "Different schemas must produce different cache keys");
    }

    private class FakeTenantService : ITenantService
    {
        private readonly TenantInfo? _tenant;
        public FakeTenantService(TenantInfo? tenant) => _tenant = tenant;
        public TenantInfo? GetCurrentTenant() => _tenant;
        public Task<TenantInfo?> GetTenantByIdAsync(string tenantId, CancellationToken ct = default)
            => Task.FromResult(_tenant);
    }
}
