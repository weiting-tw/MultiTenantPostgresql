namespace MultiTenancy.Tests;

using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MultiTenancy.Core;
using NSubstitute;
using Xunit;

public class TenantMiddlewareTests
{
    private static TenantInfo MakeTenant(string id = "tenant_001") => new()
    {
        TenantId = id, TenantName = "Test", Tier = TenantTier.Free,
        Host = "localhost", DatabaseName = "db", SchemaName = $"schema_{id}"
    };

    private static (TenantMiddleware middleware, ITenantService tenantService) CreateMiddleware(
        RequestDelegate? next = null)
    {
        next ??= _ => Task.CompletedTask;
        var logger = Substitute.For<ILogger<TenantMiddleware>>();
        var tenantService = Substitute.For<ITenantService>();
        var middleware = new TenantMiddleware(next, logger);
        return (middleware, tenantService);
    }

    [Fact]
    public async Task Resolves_Tenant_From_Header()
    {
        var (mw, ts) = CreateMiddleware();
        var tenant = MakeTenant("hdr_tenant");
        ts.GetTenantByIdAsync("hdr_tenant", Arg.Any<CancellationToken>()).Returns(tenant);

        var ctx = new DefaultHttpContext();
        ctx.Request.Headers["X-Tenant-Id"] = "hdr_tenant";

        await mw.InvokeAsync(ctx, ts);

        ctx.Items[TenantConstants.HttpContextTenantKey].Should().Be(tenant);
        ctx.Response.StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task Resolves_Tenant_From_QueryString()
    {
        var (mw, ts) = CreateMiddleware();
        var tenant = MakeTenant("qs_tenant");
        ts.GetTenantByIdAsync("qs_tenant", Arg.Any<CancellationToken>()).Returns(tenant);

        var ctx = new DefaultHttpContext();
        ctx.Request.QueryString = new QueryString("?tenantId=qs_tenant");

        await mw.InvokeAsync(ctx, ts);

        ctx.Items[TenantConstants.HttpContextTenantKey].Should().Be(tenant);
    }

    [Fact]
    public async Task Returns_400_For_Invalid_TenantId_Format()
    {
        var (mw, ts) = CreateMiddleware();
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        ctx.Request.Headers["X-Tenant-Id"] = "invalid;DROP TABLE";

        await mw.InvokeAsync(ctx, ts);

        ctx.Response.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task Returns_404_When_Tenant_Not_Found()
    {
        var (mw, ts) = CreateMiddleware();
        ts.GetTenantByIdAsync("unknown", Arg.Any<CancellationToken>()).Returns((TenantInfo?)null);

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        ctx.Request.Headers["X-Tenant-Id"] = "unknown";

        await mw.InvokeAsync(ctx, ts);

        ctx.Response.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Passthrough_When_No_TenantId_Provided()
    {
        var nextCalled = false;
        var (mw, ts) = CreateMiddleware(_ => { nextCalled = true; return Task.CompletedTask; });

        var ctx = new DefaultHttpContext();
        await mw.InvokeAsync(ctx, ts);

        nextCalled.Should().BeTrue();
        ctx.Items.Should().NotContainKey(TenantConstants.HttpContextTenantKey);
    }

    [Theory]
    [InlineData("valid_tenant")]
    [InlineData("tenant.with.dots")]
    [InlineData("tenant-with-dashes")]
    [InlineData("tenant_with_underscores")]
    [InlineData("UPPERCASE123")]
    public async Task Accepts_Valid_TenantId_Formats(string tenantId)
    {
        var (mw, ts) = CreateMiddleware();
        var tenant = MakeTenant(tenantId);
        ts.GetTenantByIdAsync(tenantId, Arg.Any<CancellationToken>()).Returns(tenant);

        var ctx = new DefaultHttpContext();
        ctx.Request.Headers["X-Tenant-Id"] = tenantId;

        await mw.InvokeAsync(ctx, ts);

        ctx.Response.StatusCode.Should().NotBe(400);
    }

    [Theory]
    [InlineData("invalid;sql")]
    [InlineData("tenant' OR 1=1")]
    [InlineData("tenant\"injection")]
    [InlineData("path/../traversal")]
    [InlineData("space in name")]
    public async Task Rejects_Invalid_TenantId_Formats(string tenantId)
    {
        var (mw, ts) = CreateMiddleware();
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        ctx.Request.Headers["X-Tenant-Id"] = tenantId;

        await mw.InvokeAsync(ctx, ts);

        ctx.Response.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task Header_Takes_Priority_Over_QueryString()
    {
        var (mw, ts) = CreateMiddleware();
        var headerTenant = MakeTenant("from_header");
        ts.GetTenantByIdAsync("from_header", Arg.Any<CancellationToken>()).Returns(headerTenant);

        var ctx = new DefaultHttpContext();
        ctx.Request.Headers["X-Tenant-Id"] = "from_header";
        ctx.Request.QueryString = new QueryString("?tenantId=from_query");

        await mw.InvokeAsync(ctx, ts);

        var resolved = ctx.Items[TenantConstants.HttpContextTenantKey] as TenantInfo;
        resolved!.TenantId.Should().Be("from_header");
    }
}
