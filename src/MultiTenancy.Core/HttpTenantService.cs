namespace MultiTenancy.Core;

using Microsoft.AspNetCore.Http;

public class HttpTenantService : ITenantService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ITenantStore _tenantStore;

    public HttpTenantService(IHttpContextAccessor httpContextAccessor, ITenantStore tenantStore)
    {
        _httpContextAccessor = httpContextAccessor;
        _tenantStore = tenantStore;
    }

    public TenantInfo? GetCurrentTenant()
    {
        return _httpContextAccessor.HttpContext?.Items[TenantConstants.HttpContextTenantKey] as TenantInfo;
    }

    public Task<TenantInfo?> GetTenantByIdAsync(string tenantId, CancellationToken ct = default)
    {
        return _tenantStore.GetByIdAsync(tenantId, ct);
    }
}
