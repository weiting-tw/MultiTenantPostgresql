namespace MultiTenancy.Core;

public class MultiTenancyOptions
{
    public string ConnectionStringTemplate { get; set; } = string.Empty;
    public List<TenantInfo> Tenants { get; set; } = new();
}
