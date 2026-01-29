namespace MultiTenancy.Core;

public static class TenantConstants
{
    public const string HttpContextTenantKey = "CurrentTenant";
    public const string TenantIdHeader = "X-Tenant-Id";
    public const string TenantIdRouteParam = "tenantId";
}
