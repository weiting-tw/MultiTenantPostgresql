namespace MultiTenancy.Core;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMultiTenancy(
        this IServiceCollection services,
        Action<MultiTenancyOptions> configure)
    {
        services.Configure(configure);
        services.AddHttpContextAccessor();

        services.AddSingleton<ITenantStore>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MultiTenancyOptions>>().Value;
            return new InMemoryTenantStore(options.Tenants);
        });

        services.AddScoped<ITenantService, HttpTenantService>();
        services.AddScoped<TenantConnectionInterceptor>();

        services.AddDbContext<TenantDbContext>((sp, optionsBuilder) =>
        {
            var multiTenancyOptions = sp.GetRequiredService<IOptions<MultiTenancyOptions>>().Value;
            var tenantService = sp.GetRequiredService<ITenantService>();
            var interceptor = sp.GetRequiredService<TenantConnectionInterceptor>();

            var tenant = tenantService.GetCurrentTenant();
            var connectionString = tenant?.BuildConnectionString(multiTenancyOptions.ConnectionStringTemplate)
                                   ?? multiTenancyOptions.ConnectionStringTemplate;

            optionsBuilder
                .UseNpgsql(connectionString)
                .AddInterceptors(interceptor)
                .ReplaceService<IModelCacheKeyFactory, TenantModelCacheKeyFactory>();
        });

        return services;
    }

    public static IServiceCollection AddMultiTenancy<TContext>(
        this IServiceCollection services,
        Action<MultiTenancyOptions> configure)
        where TContext : TenantDbContext
    {
        services.Configure(configure);
        services.AddHttpContextAccessor();

        services.AddSingleton<ITenantStore>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MultiTenancyOptions>>().Value;
            return new InMemoryTenantStore(options.Tenants);
        });

        services.AddScoped<ITenantService, HttpTenantService>();
        services.AddScoped<TenantConnectionInterceptor>();

        services.AddDbContext<TContext>((sp, optionsBuilder) =>
        {
            var multiTenancyOptions = sp.GetRequiredService<IOptions<MultiTenancyOptions>>().Value;
            var tenantService = sp.GetRequiredService<ITenantService>();
            var interceptor = sp.GetRequiredService<TenantConnectionInterceptor>();

            var tenant = tenantService.GetCurrentTenant();
            var connectionString = tenant?.BuildConnectionString(multiTenancyOptions.ConnectionStringTemplate)
                                   ?? multiTenancyOptions.ConnectionStringTemplate;

            optionsBuilder
                .UseNpgsql(connectionString)
                .AddInterceptors(interceptor)
                .ReplaceService<IModelCacheKeyFactory, TenantModelCacheKeyFactory>();
        });

        return services;
    }
}
