namespace MultiTenancy.Core;

using Microsoft.EntityFrameworkCore;

public class TenantDbContext : DbContext
{
    private readonly ITenantService _tenantService;
    private readonly string _schema;

    protected TenantDbContext(
        DbContextOptions options,
        ITenantService tenantService)
        : base(options)
    {
        _tenantService = tenantService;
        var tenant = _tenantService.GetCurrentTenant();
        _schema = tenant?.SchemaName ?? "jail";
    }

    public string CurrentSchema => _schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(_schema);
        ConfigureEntities(modelBuilder);
    }

    protected virtual void ConfigureEntities(ModelBuilder modelBuilder)
    {
    }
}
