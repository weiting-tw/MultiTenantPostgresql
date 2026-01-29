namespace MultiTenancy.Tests;

using FluentAssertions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MultiTenancy.Api.HealthChecks;
using MultiTenancy.Core;
using NSubstitute;
using Xunit;

public class TenantHealthCheckTests
{
    private static TenantInfo MakeTenant(string id) => new()
    {
        TenantId = id, TenantName = id, Tier = TenantTier.Free,
        Host = "localhost", Port = 59999, DatabaseName = "nonexistent", SchemaName = $"schema_{id}"
    };

    [Fact]
    public async Task Returns_Healthy_When_No_Tenants()
    {
        var store = Substitute.For<ITenantStore>();
        store.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<TenantInfo>() as IReadOnlyList<TenantInfo>);

        var options = Options.Create(new MultiTenancyOptions
        {
            ConnectionStringTemplate = "Host=localhost;Database=test"
        });

        var hc = new TenantHealthCheck(store, options);
        var result = await hc.CheckHealthAsync(new HealthCheckContext());

        result.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task Returns_Degraded_When_Connection_Fails()
    {
        var store = Substitute.For<ITenantStore>();
        store.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<TenantInfo> { MakeTenant("bad_tenant") } as IReadOnlyList<TenantInfo>);

        var options = Options.Create(new MultiTenancyOptions
        {
            ConnectionStringTemplate = "Host=localhost;Port=59999;Database=nonexistent;Username=nobody;Timeout=1"
        });

        var hc = new TenantHealthCheck(store, options);
        var result = await hc.CheckHealthAsync(new HealthCheckContext());

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Data.Should().ContainKey("bad_tenant");
        result.Data["bad_tenant"].ToString().Should().StartWith("unhealthy:");
    }

    [Fact]
    public async Task Calls_GetAllAsync_On_Store()
    {
        var store = Substitute.For<ITenantStore>();
        store.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<TenantInfo>() as IReadOnlyList<TenantInfo>);

        var options = Options.Create(new MultiTenancyOptions
        {
            ConnectionStringTemplate = "Host=localhost;Database=test"
        });

        var hc = new TenantHealthCheck(store, options);
        await hc.CheckHealthAsync(new HealthCheckContext());

        await store.Received(1).GetAllAsync(Arg.Any<CancellationToken>());
    }
}
