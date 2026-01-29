using MultiTenancy.Api.Data;
using MultiTenancy.Api.HealthChecks;
using MultiTenancy.Core;

var builder = WebApplication.CreateBuilder(args);

// Multi-tenancy services (using AppDbContext subclass)
builder.Services.AddMultiTenancy<AppDbContext>(options =>
{
    options.ConnectionStringTemplate = builder.Configuration.GetConnectionString("DefaultConnection")!;
    options.Tenants = builder.Configuration
        .GetSection("Tenants")
        .Get<List<TenantInfo>>() ?? [];
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Health Checks
builder.Services.AddHealthChecks()
    .AddCheck<TenantHealthCheck>("tenants", tags: ["tenants", "ready"]);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseMiddleware<TenantMiddleware>();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
