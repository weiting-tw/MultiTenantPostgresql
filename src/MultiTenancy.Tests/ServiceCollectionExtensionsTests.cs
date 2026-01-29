namespace MultiTenancy.Tests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using MultiTenancy.Core;
using Xunit;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddMultiTenancy_Registers_ITenantStore_As_Singleton()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMultiTenancy(opts =>
        {
            opts.ConnectionStringTemplate = "Host=localhost;Database=test";
            opts.Tenants.Add(new TenantInfo
            {
                TenantId = "t1", TenantName = "T1", Tier = TenantTier.Free,
                Host = "localhost", DatabaseName = "db", SchemaName = "s1"
            });
        });

        var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(ITenantStore));
        descriptor.Should().NotBeNull();
        descriptor!.Lifetime.Should().Be(ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddMultiTenancy_Registers_ITenantService_As_Scoped()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMultiTenancy(opts =>
        {
            opts.ConnectionStringTemplate = "Host=localhost;Database=test";
        });

        var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(ITenantService));
        descriptor.Should().NotBeNull();
        descriptor!.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationType.Should().Be(typeof(HttpTenantService));
    }

    [Fact]
    public void AddMultiTenancy_Registers_TenantConnectionInterceptor_As_Scoped()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMultiTenancy(opts =>
        {
            opts.ConnectionStringTemplate = "Host=localhost;Database=test";
        });

        var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(TenantConnectionInterceptor));
        descriptor.Should().NotBeNull();
        descriptor!.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }

    [Fact]
    public void AddMultiTenancy_Registers_TenantDbContext()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMultiTenancy(opts =>
        {
            opts.ConnectionStringTemplate = "Host=localhost;Database=test";
        });

        var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(TenantDbContext));
        descriptor.Should().NotBeNull();
    }

    [Fact]
    public async Task AddMultiTenancy_Resolves_ITenantStore_With_Configured_Tenants()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMultiTenancy(opts =>
        {
            opts.ConnectionStringTemplate = "Host=localhost;Database=test";
            opts.Tenants.Add(new TenantInfo
            {
                TenantId = "resolved_t1", TenantName = "T1", Tier = TenantTier.Free,
                Host = "localhost", DatabaseName = "db", SchemaName = "s1"
            });
        });

        var sp = services.BuildServiceProvider();
        var store = sp.GetRequiredService<ITenantStore>();
        store.Should().BeOfType<InMemoryTenantStore>();

        var tenant = await store.GetByIdAsync("resolved_t1");
        tenant.Should().NotBeNull();
        tenant!.TenantId.Should().Be("resolved_t1");
    }
}
