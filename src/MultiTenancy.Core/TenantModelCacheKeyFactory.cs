namespace MultiTenancy.Core;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

public class TenantModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        if (context is TenantDbContext tenantContext)
        {
            return (context.GetType(), tenantContext.CurrentSchema, designTime);
        }
        return (context.GetType(), designTime);
    }
}
