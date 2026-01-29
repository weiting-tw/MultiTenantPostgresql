namespace MultiTenancy.Tests;

using Xunit;
using FluentAssertions;
using NSubstitute;
using Microsoft.AspNetCore.Http;
using MultiTenancy.Core;

public class HttpTenantServiceTests
{
    private static TenantInfo MakeTenant(string id = "t1") => new()
    {
        TenantId = id, TenantName = "Test", Tier = TenantTier.Free,
        Host = "localhost", DatabaseName = "db", SchemaName = $"schema_{id}"
    };

    [Fact]
    public void GetCurrentTenant_Returns_Tenant_From_HttpContext()
    {
        var tenant = MakeTenant();
        var httpContext = new DefaultHttpContext();
        httpContext.Items[TenantConstants.HttpContextTenantKey] = tenant;

        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var store = Substitute.For<ITenantStore>();
        var service = new HttpTenantService(accessor, store);

        service.GetCurrentTenant().Should().Be(tenant);
    }

    [Fact]
    public void GetCurrentTenant_Returns_Null_When_No_Tenant_In_Context()
    {
        var httpContext = new DefaultHttpContext();
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var store = Substitute.For<ITenantStore>();
        var service = new HttpTenantService(accessor, store);

        service.GetCurrentTenant().Should().BeNull();
    }

    [Fact]
    public void GetCurrentTenant_Returns_Null_When_No_HttpContext()
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns((HttpContext?)null);

        var store = Substitute.For<ITenantStore>();
        var service = new HttpTenantService(accessor, store);

        service.GetCurrentTenant().Should().BeNull();
    }

    [Fact]
    public async Task GetTenantByIdAsync_Delegates_To_Store()
    {
        var tenant = MakeTenant("x1");
        var accessor = Substitute.For<IHttpContextAccessor>();
        var store = Substitute.For<ITenantStore>();
        store.GetByIdAsync("x1", Arg.Any<CancellationToken>()).Returns(tenant);

        var service = new HttpTenantService(accessor, store);
        var result = await service.GetTenantByIdAsync("x1");

        result.Should().Be(tenant);
        await store.Received(1).GetByIdAsync("x1", Arg.Any<CancellationToken>());
    }
}
