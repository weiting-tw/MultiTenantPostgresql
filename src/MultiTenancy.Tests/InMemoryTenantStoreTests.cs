namespace MultiTenancy.Tests;

using Xunit;
using FluentAssertions;
using MultiTenancy.Core;

public class InMemoryTenantStoreTests
{
    private static TenantInfo MakeTenant(string id, string schema) => new()
    {
        TenantId = id, TenantName = id, Tier = TenantTier.Free,
        Host = "localhost", DatabaseName = "db", SchemaName = schema
    };

    private static InMemoryTenantStore CreateStore() => new(new[]
    {
        MakeTenant("tenant_001", "schema_001"),
        MakeTenant("tenant_002", "schema_002"),
        MakeTenant("tenant_003", "schema_003"),
    });

    [Fact]
    public async Task GetByIdAsync_Returns_Tenant_When_Found()
    {
        var store = CreateStore();
        var result = await store.GetByIdAsync("tenant_001");
        result.Should().NotBeNull();
        result!.SchemaName.Should().Be("schema_001");
    }

    [Fact]
    public async Task GetByIdAsync_Returns_Null_When_Not_Found()
    {
        var store = CreateStore();
        var result = await store.GetByIdAsync("nonexistent");
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetByIdAsync_Is_Case_Insensitive()
    {
        var store = CreateStore();
        var result = await store.GetByIdAsync("TENANT_001");
        result.Should().NotBeNull();
        result!.TenantId.Should().Be("tenant_001");
    }

    [Fact]
    public async Task GetAllAsync_Returns_All_Tenants()
    {
        var store = CreateStore();
        var result = await store.GetAllAsync();
        result.Should().HaveCount(3);
    }

    [Fact]
    public async Task Empty_Store_Returns_Empty_List()
    {
        var store = new InMemoryTenantStore(Array.Empty<TenantInfo>());
        var result = await store.GetAllAsync();
        result.Should().BeEmpty();
    }
}
