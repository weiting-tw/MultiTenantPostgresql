namespace MultiTenancy.Core;

public class InMemoryTenantStore : ITenantStore
{
    private readonly Dictionary<string, TenantInfo> _tenants;

    public InMemoryTenantStore(IEnumerable<TenantInfo> tenants)
    {
        _tenants = tenants.ToDictionary(t => t.TenantId, StringComparer.OrdinalIgnoreCase);
    }

    public Task<TenantInfo?> GetByIdAsync(string tenantId, CancellationToken ct = default)
    {
        _tenants.TryGetValue(tenantId, out var tenant);
        return Task.FromResult(tenant);
    }

    public Task<IReadOnlyList<TenantInfo>> GetAllAsync(CancellationToken ct = default)
    {
        return Task.FromResult<IReadOnlyList<TenantInfo>>(_tenants.Values.ToList());
    }
}
