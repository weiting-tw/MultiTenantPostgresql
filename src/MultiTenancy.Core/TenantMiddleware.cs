namespace MultiTenancy.Core;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

public class TenantMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantMiddleware> _logger;

    public TenantMiddleware(RequestDelegate next, ILogger<TenantMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ITenantService tenantService)
    {
        var tenantId = ResolveTenantId(context);

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            await _next(context);
            return;
        }

        if (!System.Text.RegularExpressions.Regex.IsMatch(tenantId, @"^[0-9a-zA-Z\.\-_]+$"))
        {
            _logger.LogWarning("Invalid tenant ID format: {TenantId}", tenantId);
            context.Response.StatusCode = 400;
            await context.Response.WriteAsync("Invalid tenant ID format");
            return;
        }

        var tenant = await tenantService.GetTenantByIdAsync(tenantId, context.RequestAborted);
        if (tenant is null)
        {
            _logger.LogWarning("Tenant not found: {TenantId}", tenantId);
            context.Response.StatusCode = 404;
            await context.Response.WriteAsync($"Tenant '{tenantId}' not found");
            return;
        }

        context.Items[TenantConstants.HttpContextTenantKey] = tenant;
        _logger.LogDebug("Resolved tenant: {TenantId} -> Schema: {Schema}", tenantId, tenant.SchemaName);

        await _next(context);
    }

    private static string? ResolveTenantId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(TenantConstants.TenantIdHeader, out var headerValue))
            return headerValue.ToString();

        if (context.Request.RouteValues.TryGetValue(TenantConstants.TenantIdRouteParam, out var routeValue))
            return routeValue?.ToString();

        if (context.Request.Query.TryGetValue("tenantId", out var queryValue))
            return queryValue.ToString();

        return null;
    }
}
