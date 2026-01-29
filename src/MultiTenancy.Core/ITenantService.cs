namespace MultiTenancy.Core;

public interface ITenantService
{
    TenantInfo? GetCurrentTenant();
    Task<TenantInfo?> GetTenantByIdAsync(string tenantId, CancellationToken ct = default);
}
