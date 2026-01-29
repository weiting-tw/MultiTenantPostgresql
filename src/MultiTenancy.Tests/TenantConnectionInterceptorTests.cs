namespace MultiTenancy.Tests;

using System.Reflection;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using MultiTenancy.Core;
using NSubstitute;
using Xunit;

public class TenantConnectionInterceptorTests
{
    [Fact]
    public void QuoteIdentifier_Wraps_In_Double_Quotes()
    {
        var result = InvokeQuoteIdentifier("my_schema");
        result.Should().Be("\"my_schema\"");
    }

    [Fact]
    public void QuoteIdentifier_Escapes_Embedded_Double_Quotes()
    {
        var result = InvokeQuoteIdentifier("schema\"injection");
        result.Should().Be("\"schema\"\"injection\"");
    }

    [Fact]
    public void QuoteIdentifier_Handles_Empty_String()
    {
        var result = InvokeQuoteIdentifier("");
        result.Should().Be("\"\"");
    }

    [Fact]
    public void QuoteIdentifier_Handles_Multiple_Quotes()
    {
        var result = InvokeQuoteIdentifier("a\"b\"c");
        result.Should().Be("\"a\"\"b\"\"c\"");
    }

    [Fact]
    public void Constructor_Accepts_Dependencies()
    {
        var tenantService = Substitute.For<ITenantService>();
        var logger = Substitute.For<ILogger<TenantConnectionInterceptor>>();

        var interceptor = new TenantConnectionInterceptor(tenantService, logger);

        interceptor.Should().NotBeNull();
        interceptor.Should().BeAssignableTo<DbConnectionInterceptor>();
    }

    [Fact]
    public void Interceptor_Is_DbConnectionInterceptor()
    {
        typeof(TenantConnectionInterceptor)
            .Should().BeDerivedFrom<DbConnectionInterceptor>();
    }

    [Fact]
    public void Interceptor_Has_ConnectionOpened_Override()
    {
        typeof(TenantConnectionInterceptor)
            .GetMethod("ConnectionOpened")
            .Should().NotBeNull();
    }

    [Fact]
    public void Interceptor_Has_ConnectionOpenedAsync_Override()
    {
        typeof(TenantConnectionInterceptor)
            .GetMethod("ConnectionOpenedAsync")
            .Should().NotBeNull();
    }

    private static string InvokeQuoteIdentifier(string input)
    {
        var method = typeof(TenantConnectionInterceptor)
            .GetMethod("QuoteIdentifier", BindingFlags.NonPublic | BindingFlags.Static)!;
        return (string)method.Invoke(null, new object[] { input })!;
    }
}
