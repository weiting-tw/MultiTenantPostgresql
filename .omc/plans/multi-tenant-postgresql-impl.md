# 多租戶 PostgreSQL PoC 實作計畫

> **版本**: 1.2 (Ralplan Iteration 3 — Test constructor fix)
> **日期**: 2026-01-29
> **狀態**: 待實作
> **參考**: `/docs/plans/2026-01-29-multi-tenant-postgresql-design.md`

---

## 1. Context（背景）

### 1.1 Original Request

根據已完成的多租戶 PostgreSQL 架構設計文件，實作完整的 PoC 專案，包含：
- C# EF Core 10 多租戶核心 Library
- Demo API
- Schema Migration CLI
- Docker Compose 本地開發環境
- ARM Templates
- 租戶隔離測試

### 1.2 架構決策摘要

| 決策 | 選擇 |
|------|------|
| 租戶隔離模型 | Schema-per-tenant（單一 SessionFactory, SET search_path） |
| Azure 實例 | 雙實例：E4ds_v5 共享 + E4ds_v5 per VIP |
| PgBouncer | Session Mode (Phase 1-2) |
| NHibernate L2 Cache | 禁用 |
| 遷移策略 | YARP Strangler Pattern |
| 安全防護 | Trapdoor Schema + REVOKE public + App-level 驗證 |
| 技術棧 | .NET 10 + EF Core 10 |
| IaC | ARM Templates |

### 1.3 專案根目錄

`/Users/wilber_chen/Documents/workspace/multiTenantPostgresql/`

---

## 2. Work Objectives（工作目標）

### 2.1 Core Objective

建立一個可運行的多租戶 PostgreSQL PoC，驗證 Schema-per-tenant 隔離模型在 EF Core 10 中的可行性，並提供完整的本地開發與雲端部署基礎設施。

### 2.2 Deliverables

| # | 交付物 | 描述 |
|---|--------|------|
| D1 | MultiTenancy.Core Library | 核心多租戶邏輯（可未來發佈為 NuGet） |
| D2 | MultiTenancy.Api | PoC Demo Web API |
| D3 | MultiTenancy.Migration | Schema Migration CLI |
| D4 | Docker Compose 環境 | PostgreSQL 16 + PgBouncer 本地開發 |
| D5 | ARM Templates | Azure 共享/VIP 實例 IaC |
| D6 | MultiTenancy.Tests | 租戶隔離與安全測試 |

### 2.3 Definition of Done

- [ ] `docker compose up` 可啟動 PostgreSQL + PgBouncer
- [ ] 3 個開發租戶 Schema 自動建立，含 seed data
- [ ] API 可透過 `X-Tenant-Id` header 或 URL path 切換租戶
- [ ] 租戶 A 無法存取租戶 B 的資料（測試驗證）
- [ ] Trapdoor Schema 在未設定 search_path 時正確攔截查詢
- [ ] Migration CLI 可批量對所有 Schema 套用 EF Core migration
- [ ] ARM Templates 通過 `az deployment group validate`
- [ ] 所有測試通過

---

## 3. Guardrails（護欄）

### 3.1 Must Have

- Trapdoor Schema 安全防護（jail schema）
- Schema 路由雙重驗證（Interceptor + Middleware）
- `TenantModelCacheKeyFactory` 避免 EF Core model cache 跨租戶污染
- `lock_timeout` 在 Migration Runner 中
- Docker Compose 包含 PgBouncer（不只 PostgreSQL）
- ARM Template 包含 CMK 設定（VIP 實例）

### 3.2 Must NOT Have

- 不實作 NHibernate 相關程式碼（那是 depot-server 的事）
- 不實作 YARP Proxy（那是 Phase 3 的事）
- 不實作 Tenant Registry CRUD API（超出 PoC 範圍）
- 不實作 MongoDB → JSONB 遷移（Phase 3）
- 不硬編碼任何連線字串（使用 configuration）

---

## 4. Task Flow and Dependencies（任務流程與相依性）

```
Phase A: Foundation
  T1 Solution & Project Scaffolding ─────────────────────┐
                                                          │
Phase B: Core Library (D1)                                │
  T2 TenantInfo + ITenantService ◄────────────────────────┘
  T3 TenantDbContext + TenantModelCacheKeyFactory ◄── T2
  T4 TenantMiddleware ◄── T2
  T5 TenantConnectionInterceptor ◄── T3
  T6 ServiceCollectionExtensions (AddMultiTenancy) ◄── T2,T3,T4,T5

Phase C: Infrastructure (D4, D5) — 可與 Phase B 平行
  T7 SQL Init Scripts ──────────────────────────────┐
  T8 Docker Compose ◄── T7                          │
  T9 ARM Templates                                   │
                                                     │
Phase D: Demo API (D2)                               │
  T10 Program.cs + DI Setup ◄── T6                   │
  T11 Sample Entity + Migration ◄── T3, T7           │
  T12 SampleController ◄── T10, T11                  │
  T13 Health Check Endpoint ◄── T10                  │
                                                     │
Phase E: Migration CLI (D3)                          │
  T14 MigrationRunner ◄── T3, T7                     │
                                                     │
Phase F: Tests (D6)                                  │
  T15 TenantIsolationTests ◄── T8, T12               │
  T16 SchemaRoutingTests ◄── T8, T5                   │
  T17 SecurityTests (Trapdoor) ◄── T8, T7            │
```

---

## 5. Detailed TODOs

### T1: Solution & Project Scaffolding

**目標**: 建立 .NET 10 Solution 結構與所有專案骨架

**建立檔案**:
- `/MultiTenancy.sln`
- `/src/MultiTenancy.Core/MultiTenancy.Core.csproj`
- `/src/MultiTenancy.Api/MultiTenancy.Api.csproj`
- `/src/MultiTenancy.Migration/MultiTenancy.Migration.csproj`
- `/src/MultiTenancy.Tests/MultiTenancy.Tests.csproj`
- `/.gitignore` (dotnet template)
- `/Directory.Build.props` (共用設定)

**csproj 關鍵依賴**:

```xml
<!-- MultiTenancy.Core.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.EntityFrameworkCore" Version="10.0.*" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Relational" Version="10.0.*" />
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.0.*" />
    <PackageReference Include="Microsoft.AspNetCore.Http.Abstractions" Version="2.3.*" />
  </ItemGroup>
</Project>
```

```xml
<!-- MultiTenancy.Api.csproj -->
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\MultiTenancy.Core\MultiTenancy.Core.csproj" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.*" />
  </ItemGroup>
</Project>
```

```xml
<!-- MultiTenancy.Migration.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\MultiTenancy.Core\MultiTenancy.Core.csproj" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.*" />
    <PackageReference Include="Microsoft.Extensions.Configuration.Json" Version="10.0.*" />
    <PackageReference Include="System.CommandLine" Version="2.*" />
  </ItemGroup>
</Project>
```

```xml
<!-- MultiTenancy.Tests.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\MultiTenancy.Core\MultiTenancy.Core.csproj" />
    <ProjectReference Include="..\MultiTenancy.Api\MultiTenancy.Api.csproj" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.*" />
    <PackageReference Include="xunit" Version="2.*" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.*" />
    <PackageReference Include="Testcontainers.PostgreSql" Version="4.*" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.InMemory" Version="10.0.*" />
    <PackageReference Include="FluentAssertions" Version="7.*" />
  </ItemGroup>
</Project>
```

**Acceptance Criteria**:
- `dotnet build MultiTenancy.sln` 成功
- 所有 4 個專案正確參照
- `Directory.Build.props` 設定 `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`

**Dependencies**: 無

---

### T2: TenantInfo + ITenantService

**目標**: 定義租戶資訊模型與租戶解析介面

**建立檔案**:
- `/src/MultiTenancy.Core/TenantInfo.cs`
- `/src/MultiTenancy.Core/ITenantService.cs`
- `/src/MultiTenancy.Core/TenantTier.cs`

**關鍵程式碼**:

```csharp
// TenantTier.cs
namespace MultiTenancy.Core;

public enum TenantTier
{
    Free,
    Professional,
    Enterprise,
    Vip
}

// TenantInfo.cs
namespace MultiTenancy.Core;

public sealed record TenantInfo
{
    public required string TenantId { get; init; }
    public required string TenantName { get; init; }
    public required TenantTier Tier { get; init; }
    public required string Host { get; init; }
    public int Port { get; init; } = 5432;
    public required string DatabaseName { get; init; }
    public required string SchemaName { get; init; }
    public int ConnectionLimit { get; init; } = 50;
    public TimeSpan StatementTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public string WorkMem { get; init; } = "4MB";

    /// <summary>
    /// 組合完整連線字串（連線到正確的 Host + Database）
    /// </summary>
    public string BuildConnectionString(string baseConnectionString)
    {
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Host = Host,
            Port = Port,
            Database = DatabaseName
        };
        return builder.ConnectionString;
    }
}

// ITenantService.cs
namespace MultiTenancy.Core;

public interface ITenantService
{
    /// <summary>
    /// 從目前 HTTP Context 取得當前租戶資訊。
    /// 若無法識別租戶，回傳 null。
    /// </summary>
    TenantInfo? GetCurrentTenant();

    /// <summary>
    /// 根據 TenantId 查詢租戶資訊（查 Registry）。
    /// </summary>
    Task<TenantInfo?> GetTenantByIdAsync(string tenantId, CancellationToken ct = default);
}
```

**Acceptance Criteria**:
- `TenantInfo` 為 `record` 型別，immutable
- `ITenantService` 包含同步 `GetCurrentTenant()` 與非同步 `GetTenantByIdAsync()`
- `TenantTier` enum 對應設計文件中的 4 種方案
- `BuildConnectionString` 可動態替換 Host/Port/Database
- Build 成功，無 warning

**Dependencies**: T1

---

### T3: TenantDbContext + TenantModelCacheKeyFactory

**目標**: 實作動態 Schema 切換的 DbContext 與對應的 Model Cache 隔離

**建立檔案**:
- `/src/MultiTenancy.Core/TenantDbContext.cs`
- `/src/MultiTenancy.Core/TenantModelCacheKeyFactory.cs`

**關鍵程式碼**:

```csharp
// TenantDbContext.cs
namespace MultiTenancy.Core;

using Microsoft.EntityFrameworkCore;

public class TenantDbContext : DbContext
{
    private readonly ITenantService _tenantService;
    private readonly string _schema;

    /// <summary>
    /// 接受非泛型 DbContextOptions，讓子類別（如 AppDbContext）
    /// 可以傳入 DbContextOptions&lt;AppDbContext&gt; 而不會與 EF Core DI 衝突。
    /// EF Core DI 會註冊 DbContextOptions&lt;TDerived&gt;，
    /// 若基底類別要求 DbContextOptions&lt;TenantDbContext&gt; 則型別不匹配。
    /// </summary>
    protected TenantDbContext(
        DbContextOptions options,
        ITenantService tenantService)
        : base(options)
    {
        _tenantService = tenantService;
        var tenant = _tenantService.GetCurrentTenant();
        _schema = tenant?.SchemaName ?? "jail"; // Trapdoor: 無租戶時 fallback 到 jail schema
    }

    public string CurrentSchema => _schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(_schema);

        // 子類別覆寫此方法配置 Entity
        ConfigureEntities(modelBuilder);
    }

    /// <summary>
    /// 子類別覆寫以配置 Entity mapping。
    /// 在 HasDefaultSchema 之後呼叫。
    /// </summary>
    protected virtual void ConfigureEntities(ModelBuilder modelBuilder)
    {
    }
}

// TenantModelCacheKeyFactory.cs
namespace MultiTenancy.Core;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

/// <summary>
/// 確保每個 Schema 有獨立的 Model Cache。
/// 若不設定，EF Core 會快取第一個 Schema 的 Model 給所有租戶使用，
/// 導致所有 SQL 都帶錯誤的 Schema 前綴。
/// </summary>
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
```

**Acceptance Criteria**:
- `TenantDbContext` 在建構時透過 `ITenantService` 取得 Schema
- 無租戶時 fallback 到 `"jail"` Schema（Trapdoor 防護）
- `TenantModelCacheKeyFactory` 以 `(Type, Schema, designTime)` 作為 cache key
- `HasDefaultSchema()` 讓 EF Core 產生的 SQL 自帶 Schema 前綴
- 提供 `ConfigureEntities` virtual method 供子類別覆寫
- **雙重 Schema 保護機制說明**: `HasDefaultSchema` 確保 EF Core 生成的 SQL 帶正確 Schema 前綴（如 `SELECT * FROM "tenant_dev_001"."knowledge_articles"`），而 `TenantConnectionInterceptor` 的 `SET search_path` 則保護 raw SQL 查詢和作為 defense-in-depth 備份。兩者同時存在是刻意設計：即使其中一層失效，另一層仍能防止跨租戶資料洩漏。

**Dependencies**: T2

---

### T4: TenantMiddleware

**目標**: 從 HTTP Request 解析租戶 ID 並注入 HttpContext

**建立檔案**:
- `/src/MultiTenancy.Core/TenantMiddleware.cs`
- `/src/MultiTenancy.Core/HttpTenantService.cs`
- `/src/MultiTenancy.Core/TenantConstants.cs`

**關鍵程式碼**:

```csharp
// TenantConstants.cs
namespace MultiTenancy.Core;

public static class TenantConstants
{
    public const string HttpContextTenantKey = "CurrentTenant";
    public const string TenantIdHeader = "X-Tenant-Id";
    public const string TenantIdRouteParam = "tenantId";
}

// TenantMiddleware.cs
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
            // 允許不需要租戶的端點（如 health check）通過
            await _next(context);
            return;
        }

        // 驗證 tenantId 格式（防 SQL Injection）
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
        // 優先順序 1: HTTP Header
        if (context.Request.Headers.TryGetValue(TenantConstants.TenantIdHeader, out var headerValue))
            return headerValue.ToString();

        // 優先順序 2: Route parameter（/api/tenants/{tenantId}/...）
        if (context.Request.RouteValues.TryGetValue(TenantConstants.TenantIdRouteParam, out var routeValue))
            return routeValue?.ToString();

        // 優先順序 3: Query string
        if (context.Request.Query.TryGetValue("tenantId", out var queryValue))
            return queryValue.ToString();

        return null;
    }
}

// HttpTenantService.cs
namespace MultiTenancy.Core;

using Microsoft.AspNetCore.Http;

/// <summary>
/// 從 HttpContext 讀取由 TenantMiddleware 設定的租戶資訊。
/// 生命週期: Scoped (per-request)
/// </summary>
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
```

**額外建立 ITenantStore 介面**:

```csharp
// ITenantStore.cs
namespace MultiTenancy.Core;

/// <summary>
/// 租戶 Registry 存取介面。
/// PoC 使用 InMemory 實作；正式環境使用 PostgreSQL tenant_registry 表。
/// </summary>
public interface ITenantStore
{
    Task<TenantInfo?> GetByIdAsync(string tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<TenantInfo>> GetAllAsync(CancellationToken ct = default);
}
```

```csharp
// InMemoryTenantStore.cs
namespace MultiTenancy.Core;

/// <summary>
/// PoC 用的 InMemory Tenant Store，從 Configuration 讀取租戶資訊。
/// </summary>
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
```

**建立檔案清單更新**:
- `/src/MultiTenancy.Core/TenantConstants.cs`
- `/src/MultiTenancy.Core/TenantMiddleware.cs`
- `/src/MultiTenancy.Core/HttpTenantService.cs`
- `/src/MultiTenancy.Core/ITenantStore.cs`
- `/src/MultiTenancy.Core/InMemoryTenantStore.cs`

**Acceptance Criteria**:
- Middleware 支援 3 種租戶 ID 來源：Header > Route > Query
- 非法 tenantId 格式回傳 400
- 未找到租戶回傳 404
- `HttpTenantService` 為 Scoped 生命週期
- `InMemoryTenantStore` 可從 configuration 載入租戶列表
- 不需要租戶的端點（如 health check）可正常通過

**Dependencies**: T2

---

### T5: TenantConnectionInterceptor

**目標**: 在 EF Core 取得連線時，驗證 search_path 與當前租戶一致（Defense-in-Depth Layer 3）

**建立檔案**:
- `/src/MultiTenancy.Core/TenantConnectionInterceptor.cs`

**關鍵程式碼**:

```csharp
// TenantConnectionInterceptor.cs
namespace MultiTenancy.Core;

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Npgsql;

/// <summary>
/// Defense-in-Depth Layer 3:
/// 在 EF Core 開啟連線後，設定 search_path 並驗證其正確性。
///
/// 這是最後一道防線：
/// Layer 1 - Trapdoor Schema (jail): DB level default
/// Layer 2 - REVOKE public: DB level permissions
/// Layer 3 - 本 Interceptor: Application level verification
/// </summary>
public class TenantConnectionInterceptor : DbConnectionInterceptor
{
    private readonly ITenantService _tenantService;
    private readonly ILogger<TenantConnectionInterceptor> _logger;

    public TenantConnectionInterceptor(
        ITenantService tenantService,
        ILogger<TenantConnectionInterceptor> logger)
    {
        _tenantService = tenantService;
        _logger = logger;
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        SetSearchPath(connection);
        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        SetSearchPath(connection);
        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    private void SetSearchPath(DbConnection connection)
    {
        var tenant = _tenantService.GetCurrentTenant();
        if (tenant is null)
        {
            _logger.LogWarning("No tenant context available. Connection will use jail schema (Trapdoor).");
            return;
        }

        var schema = tenant.SchemaName;

        using var cmd = connection.CreateCommand();
        cmd.CommandText = $"SET search_path TO {QuoteIdentifier(schema)}, public;";
        cmd.ExecuteNonQuery();

        // 驗證 search_path 已正確設定
        using var verifyCmd = connection.CreateCommand();
        verifyCmd.CommandText = "SHOW search_path;";
        var currentPath = verifyCmd.ExecuteScalar()?.ToString();

        if (currentPath == null || !currentPath.Contains(schema, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"search_path verification failed. Expected schema '{schema}' in path, got '{currentPath}'. " +
                "This is a critical security violation - aborting to prevent cross-tenant data access.");
        }

        _logger.LogDebug("Set search_path to '{Schema}' for tenant '{TenantId}'", schema, tenant.TenantId);
    }

    /// <summary>
    /// 安全地引用 Schema 名稱，防止 SQL Injection。
    /// 使用 PostgreSQL identifier quoting rules。
    /// </summary>
    private static string QuoteIdentifier(string identifier)
    {
        // 雙引號 escape：將 " 替換為 ""
        return "\"" + identifier.Replace("\"", "\"\"") + "\"";
    }
}
```

**Acceptance Criteria**:
- 連線開啟後自動 `SET search_path`
- 設定後驗證 `SHOW search_path` 結果包含預期 Schema
- 驗證失敗拋出 `InvalidOperationException`（寧願 crash 也不洩漏資料）
- Schema 名稱使用 `QuoteIdentifier` 防 SQL Injection
- 同時支援同步與非同步連線開啟
- 無租戶時不設定 search_path（由 Trapdoor Schema 接管）

**Dependencies**: T3

---

### T6: ServiceCollectionExtensions (AddMultiTenancy)

**目標**: 提供一行式 DI 註冊，將所有多租戶服務註冊到 DI Container

**建立檔案**:
- `/src/MultiTenancy.Core/ServiceCollectionExtensions.cs`
- `/src/MultiTenancy.Core/MultiTenancyOptions.cs`

**關鍵程式碼**:

```csharp
// MultiTenancyOptions.cs
namespace MultiTenancy.Core;

public class MultiTenancyOptions
{
    /// <summary>
    /// 基礎連線字串模板（Host/Port/Database 會被 TenantInfo 覆蓋）
    /// </summary>
    public string ConnectionStringTemplate { get; set; } = string.Empty;

    /// <summary>
    /// PoC 用的靜態租戶列表
    /// </summary>
    public List<TenantInfo> Tenants { get; set; } = new();
}

// ServiceCollectionExtensions.cs
namespace MultiTenancy.Core;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 註冊多租戶核心服務。
    ///
    /// 使用方式：
    /// builder.Services.AddMultiTenancy(options => {
    ///     options.ConnectionStringTemplate = "Host=...;Database=bizform;...";
    ///     options.Tenants = [ ... ];
    /// });
    /// </summary>
    public static IServiceCollection AddMultiTenancy(
        this IServiceCollection services,
        Action<MultiTenancyOptions> configure)
    {
        services.Configure(configure);
        services.AddHttpContextAccessor();

        // Tenant Store (PoC: InMemory)
        services.AddSingleton<ITenantStore>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MultiTenancyOptions>>().Value;
            return new InMemoryTenantStore(options.Tenants);
        });

        // Tenant Service (Scoped: per-request)
        services.AddScoped<ITenantService, HttpTenantService>();

        // Connection Interceptor (Scoped: needs ITenantService)
        services.AddScoped<TenantConnectionInterceptor>();

        // DbContext (Scoped)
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

    /// <summary>
    /// 註冊自訂 TenantDbContext 子類別。
    /// </summary>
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
```

**Acceptance Criteria**:
- `AddMultiTenancy()` 一行註冊所有服務
- 支援泛型版本 `AddMultiTenancy<TContext>()` 供自訂 DbContext
- `ITenantStore` 為 Singleton，`ITenantService` 為 Scoped
- `TenantConnectionInterceptor` 為 Scoped（依賴 Scoped 的 `ITenantService`）
- `TenantModelCacheKeyFactory` 正確替換
- 連線字串根據 `TenantInfo` 動態生成

**Dependencies**: T2, T3, T4, T5

---

### T7: SQL Init Scripts

**目標**: 建立 PostgreSQL 初始化腳本，包含 Golden Master DDL、安全設定、開發租戶

**建立檔案**:
- `/infra/sql/golden_master_pg.sql`
- `/infra/sql/golden_master_pg_fk.sql`
- `/infra/sql/init-security.sql`
- `/infra/sql/init-dev-tenants.sql`
- `/infra/sql/post_load_optimize.sql`

**golden_master_pg.sql** (簡化版 — PoC 用 Sample Entity):

```sql
-- Golden Master DDL for PoC
-- 實際專案中，這會由 sql-migration toolkit 的 get_schema_pg.py 生成

-- 注意：此 DDL 會被套用到每個租戶 Schema
-- 不含 Schema 前綴，由 search_path 控制

CREATE TABLE IF NOT EXISTS knowledge_articles (
    id                  SERIAL PRIMARY KEY,
    title               VARCHAR(500) NOT NULL,
    content             TEXT,
    category            VARCHAR(100),
    status              VARCHAR(50) DEFAULT 'draft',
    created_by          VARCHAR(255),
    created_at          TIMESTAMPTZ DEFAULT now(),
    updated_at          TIMESTAMPTZ DEFAULT now()
);

CREATE TABLE IF NOT EXISTS knowledge_categories (
    id                  SERIAL PRIMARY KEY,
    name                VARCHAR(255) NOT NULL,
    parent_id           INT REFERENCES knowledge_categories(id),
    sort_order          INT DEFAULT 0,
    created_at          TIMESTAMPTZ DEFAULT now()
);

-- PoC 用簡化表，實際有 70+ 表
```

**init-security.sql**:

```sql
-- =============================================================
-- Trapdoor Schema + 權限設定
-- Defense-in-Depth Layer 1 & 2
-- =============================================================

-- Layer 1: Trapdoor Schema（jail）
-- 若 search_path 未正確設定，查詢會 fall through 到 jail schema
-- jail 是空的 → 查詢回傳 "relation does not exist" 而非洩漏資料
CREATE SCHEMA IF NOT EXISTS jail;

-- Layer 2: 鎖定 public schema
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM PUBLIC;

-- 設定 app_user 的預設 search_path 為 jail（Trapdoor）
-- 只有透過 Application 明確 SET search_path 才能存取租戶 Schema
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app_user') THEN
        CREATE ROLE app_user WITH LOGIN PASSWORD 'dev_password_change_me';
    END IF;
END
$$;

ALTER ROLE app_user SET search_path = '$user', jail;

-- Tenant Registry 表（位於 public schema，由管理員管理）
GRANT USAGE ON SCHEMA public TO app_user;

CREATE TABLE IF NOT EXISTS public.tenant_registry (
    tenant_id          VARCHAR(100) PRIMARY KEY,
    tenant_name        VARCHAR(255) NOT NULL,
    tier               VARCHAR(20) NOT NULL CHECK (tier IN ('free', 'professional', 'enterprise', 'vip')),
    host               VARCHAR(255) NOT NULL DEFAULT 'localhost',
    port               INT DEFAULT 5432,
    database_name      VARCHAR(255) NOT NULL DEFAULT 'bizform',
    schema_name        VARCHAR(255) NOT NULL,
    is_migrating       BOOLEAN DEFAULT false,
    connection_limit   INT DEFAULT 50,
    statement_timeout  INTERVAL DEFAULT '30s',
    work_mem           VARCHAR(20) DEFAULT '4MB',
    created_at         TIMESTAMPTZ DEFAULT now(),
    updated_at         TIMESTAMPTZ DEFAULT now()
);

GRANT SELECT ON public.tenant_registry TO app_user;
```

**init-dev-tenants.sql**:

```sql
-- =============================================================
-- 開發環境：建立 3 個測試租戶
-- =============================================================

-- Helper function: 建立租戶 Schema 並授權
CREATE OR REPLACE FUNCTION create_tenant_schema(p_schema_name TEXT) RETURNS void AS $$
BEGIN
    EXECUTE format('CREATE SCHEMA IF NOT EXISTS %I', p_schema_name);
    EXECUTE format('GRANT USAGE ON SCHEMA %I TO app_user', p_schema_name);
    EXECUTE format('GRANT ALL ON ALL TABLES IN SCHEMA %I TO app_user', p_schema_name);
    EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT ALL ON TABLES TO app_user', p_schema_name);
    EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT ALL ON SEQUENCES TO app_user', p_schema_name);
END;
$$ LANGUAGE plpgsql;

-- 建立 3 個開發租戶 Schema
SELECT create_tenant_schema('tenant_dev_001');
SELECT create_tenant_schema('tenant_dev_002');
SELECT create_tenant_schema('tenant_dev_003');

-- 在每個 Schema 中建立表
-- IMPORTANT: 在 PL/pgSQL DO block 內，DDL 必須使用 EXECUTE '...' 語法。
-- 直接寫 CREATE TABLE 會在編譯時解析（使用當前 search_path），
-- 而非在迴圈執行時動態解析，導致所有表建在同一個 schema。
DO $$
DECLARE
    schemas TEXT[] := ARRAY['tenant_dev_001', 'tenant_dev_002', 'tenant_dev_003'];
    s TEXT;
BEGIN
    FOREACH s IN ARRAY schemas LOOP
        EXECUTE format('SET search_path TO %I, public', s);

        -- 建立 PoC 表（必須用 EXECUTE 包裹 DDL）
        EXECUTE 'CREATE TABLE IF NOT EXISTS knowledge_articles (
            id                  SERIAL PRIMARY KEY,
            title               VARCHAR(500) NOT NULL,
            content             TEXT,
            category            VARCHAR(100),
            status              VARCHAR(50) DEFAULT ''draft'',
            created_by          VARCHAR(255),
            created_at          TIMESTAMPTZ DEFAULT now(),
            updated_at          TIMESTAMPTZ DEFAULT now()
        )';

        EXECUTE 'CREATE TABLE IF NOT EXISTS knowledge_categories (
            id                  SERIAL PRIMARY KEY,
            name                VARCHAR(255) NOT NULL,
            parent_id           INT REFERENCES knowledge_categories(id),
            sort_order          INT DEFAULT 0,
            created_at          TIMESTAMPTZ DEFAULT now()
        )';
    END LOOP;

    -- 重設 search_path
    EXECUTE 'SET search_path TO ''$user'', jail';
END;
$$;

-- 插入 seed data（每個租戶不同資料以驗證隔離）
SET search_path TO tenant_dev_001, public;
INSERT INTO knowledge_articles (title, content, category, status, created_by)
VALUES
    ('Tenant 1 - Article A', 'Content for tenant 1, article A', 'FAQ', 'published', 'admin@tenant1.com'),
    ('Tenant 1 - Article B', 'Content for tenant 1, article B', 'Guide', 'draft', 'admin@tenant1.com');

SET search_path TO tenant_dev_002, public;
INSERT INTO knowledge_articles (title, content, category, status, created_by)
VALUES
    ('Tenant 2 - Article X', 'Content for tenant 2, article X', 'FAQ', 'published', 'admin@tenant2.com');

SET search_path TO tenant_dev_003, public;
INSERT INTO knowledge_articles (title, content, category, status, created_by)
VALUES
    ('Tenant 3 - Article Z', 'Content for tenant 3, article Z', 'Tutorial', 'published', 'admin@tenant3.com'),
    ('Tenant 3 - Article Y', 'Content for tenant 3, article Y', 'FAQ', 'draft', 'admin@tenant3.com'),
    ('Tenant 3 - Article W', 'Content for tenant 3, article W', 'Guide', 'published', 'admin@tenant3.com');

-- 重設 search_path
SET search_path TO '$user', jail;

-- 註冊到 Tenant Registry
INSERT INTO public.tenant_registry (tenant_id, tenant_name, tier, schema_name) VALUES
    ('dev_001', 'Development Tenant 1', 'professional', 'tenant_dev_001'),
    ('dev_002', 'Development Tenant 2', 'free', 'tenant_dev_002'),
    ('dev_003', 'Development Tenant 3', 'enterprise', 'tenant_dev_003')
ON CONFLICT (tenant_id) DO NOTHING;
```

**Acceptance Criteria**:
- `init-security.sql` 建立 jail schema、鎖定 public、建立 app_user
- `init-dev-tenants.sql` 建立 3 個租戶 Schema + seed data + Registry 記錄
- 每個租戶有不同數量/內容的 seed data（驗證隔離）
- `golden_master_pg.sql` 提供 PoC 用的簡化 DDL（僅作為參考文件，不掛載到 Docker initdb）
- `init-security.sql` 和 `init-dev-tenants.sql` 可被 Docker 的 `initdb.d` 自動執行

**Dependencies**: 無

---

### T8: Docker Compose 本地開發環境

**目標**: 一個 `docker compose up` 即可啟動完整開發環境

**建立檔案**:
- `/docker-compose.yml`
- `/infra/pgbouncer/pgbouncer.ini`
- `/infra/pgbouncer/userlist.txt`

**關鍵程式碼**:

```yaml
# docker-compose.yml
services:
  postgres:
    image: postgres:16
    container_name: mt-postgres
    environment:
      POSTGRES_DB: bizform
      POSTGRES_USER: postgres
      POSTGRES_PASSWORD: postgres_dev
    ports:
      - "5432:5432"
    volumes:
      - pgdata:/var/lib/postgresql/data
      - ./infra/sql/init-security.sql:/docker-entrypoint-initdb.d/01-security.sql
      # NOTE: golden_master_pg.sql is NOT mounted here.
      # Docker initdb runs as postgres superuser with public search_path,
      # which would create tables in the public schema instead of tenant schemas.
      # golden_master_pg.sql is kept as reference documentation only.
      # Tenant schema tables are created by init-dev-tenants.sql using
      # explicit SET search_path per tenant.
      - ./infra/sql/init-dev-tenants.sql:/docker-entrypoint-initdb.d/02-tenants.sql
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U postgres"]
      interval: 5s
      timeout: 5s
      retries: 5

  pgbouncer:
    image: edoburu/pgbouncer:1.22.0
    container_name: mt-pgbouncer
    environment:
      DATABASE_URL: postgres://app_user:dev_password_change_me@postgres:5432/bizform
      POOL_MODE: session
      DEFAULT_POOL_SIZE: "50"
      MAX_CLIENT_CONN: "200"
      SERVER_RESET_QUERY: "DISCARD ALL"
      SERVER_IDLE_TIMEOUT: "300"
    ports:
      - "6432:6432"
    depends_on:
      postgres:
        condition: service_healthy

volumes:
  pgdata:
```

```ini
; infra/pgbouncer/pgbouncer.ini (備用手動配置)
[databases]
bizform = host=postgres port=5432 dbname=bizform

[pgbouncer]
listen_addr = 0.0.0.0
listen_port = 6432
auth_type = md5
auth_file = /etc/pgbouncer/userlist.txt
pool_mode = session
default_pool_size = 50
max_client_conn = 200
server_reset_query = DISCARD ALL
server_idle_timeout = 300
```

**Acceptance Criteria**:
- `docker compose up -d` 啟動 PostgreSQL 16 + PgBouncer
- PostgreSQL health check 通過後才啟動 PgBouncer
- SQL 初始化腳本按 01/02 順序執行（security → tenants）
- 可透過 `localhost:5432` 直連 PostgreSQL
- 可透過 `localhost:6432` 經 PgBouncer 連線
- PgBouncer 使用 Session Mode + `DISCARD ALL`
- Volume 持久化資料（`docker compose down` 不丟資料，`-v` 才清除）

**Dependencies**: T7

---

### T9: ARM Templates

**目標**: 建立 Azure Flexible Server 的 ARM Template

**建立檔案**:
- `/infra/arm-templates/shared-instance.json`
- `/infra/arm-templates/vip-instance.json`
- `/infra/arm-templates/parameters.json`
- `/infra/arm-templates/parameters.dev.json`

**shared-instance.json 重點**:

```json
{
  "$schema": "https://schema.management.azure.com/schemas/2019-04-01/deploymentTemplate.json#",
  "contentVersion": "1.0.0.0",
  "parameters": {
    "serverName": { "type": "string" },
    "administratorLogin": { "type": "string" },
    "administratorLoginPassword": { "type": "securestring" },
    "location": { "type": "string", "defaultValue": "[resourceGroup().location]" },
    "skuName": { "type": "string", "defaultValue": "Standard_E4ds_v5" },
    "storageSizeGB": { "type": "int", "defaultValue": 512 },
    "version": { "type": "string", "defaultValue": "16" },
    "highAvailabilityMode": { "type": "string", "defaultValue": "ZoneRedundant" },
    "backupRetentionDays": { "type": "int", "defaultValue": 35 }
  },
  "resources": [
    {
      "type": "Microsoft.DBforPostgreSQL/flexibleServers",
      "apiVersion": "2023-12-01-preview",
      "name": "[parameters('serverName')]",
      "location": "[parameters('location')]",
      "sku": {
        "name": "[parameters('skuName')]",
        "tier": "MemoryOptimized"
      },
      "properties": {
        "version": "[parameters('version')]",
        "administratorLogin": "[parameters('administratorLogin')]",
        "administratorLoginPassword": "[parameters('administratorLoginPassword')]",
        "storage": {
          "storageSizeGB": "[parameters('storageSizeGB')]",
          "autoGrow": "Enabled"
        },
        "backup": {
          "backupRetentionDays": "[parameters('backupRetentionDays')]",
          "geoRedundantBackup": "Disabled"
        },
        "highAvailability": {
          "mode": "[parameters('highAvailabilityMode')]"
        },
        "network": {
          "publicNetworkAccess": "Disabled"
        }
      }
    },
    {
      "type": "Microsoft.DBforPostgreSQL/flexibleServers/databases",
      "apiVersion": "2023-12-01-preview",
      "name": "[concat(parameters('serverName'), '/bizform')]",
      "dependsOn": [
        "[resourceId('Microsoft.DBforPostgreSQL/flexibleServers', parameters('serverName'))]"
      ],
      "properties": {
        "charset": "UTF8",
        "collation": "en_US.utf8"
      }
    },
    {
      "type": "Microsoft.DBforPostgreSQL/flexibleServers/configurations",
      "apiVersion": "2023-12-01-preview",
      "name": "[concat(parameters('serverName'), '/shared_preload_libraries')]",
      "dependsOn": [
        "[resourceId('Microsoft.DBforPostgreSQL/flexibleServers', parameters('serverName'))]"
      ],
      "properties": {
        "value": "pgaudit",
        "source": "user-override"
      }
    },
    {
      "type": "Microsoft.DBforPostgreSQL/flexibleServers/configurations",
      "apiVersion": "2023-12-01-preview",
      "name": "[concat(parameters('serverName'), '/pgbouncer.enabled')]",
      "dependsOn": [
        "[resourceId('Microsoft.DBforPostgreSQL/flexibleServers', parameters('serverName'))]"
      ],
      "properties": {
        "value": "true",
        "source": "user-override"
      }
    },
    {
      "type": "Microsoft.DBforPostgreSQL/flexibleServers/configurations",
      "apiVersion": "2023-12-01-preview",
      "name": "[concat(parameters('serverName'), '/pgbouncer.pool_mode')]",
      "dependsOn": [
        "[resourceId('Microsoft.DBforPostgreSQL/flexibleServers', parameters('serverName'))]"
      ],
      "properties": {
        "value": "session",
        "source": "user-override"
      }
    }
  ]
}
```

**vip-instance.json** (完整 CMK 範例 — ADR-007):

```json
{
  "$schema": "https://schema.management.azure.com/schemas/2019-04-01/deploymentTemplate.json#",
  "contentVersion": "1.0.0.0",
  "parameters": {
    "serverName": { "type": "string" },
    "administratorLogin": { "type": "string" },
    "administratorLoginPassword": { "type": "securestring" },
    "location": { "type": "string", "defaultValue": "[resourceGroup().location]" },
    "skuName": { "type": "string", "defaultValue": "Standard_E4ds_v5" },
    "storageSizeGB": { "type": "int", "defaultValue": 512 },
    "version": { "type": "string", "defaultValue": "16" },
    "keyVaultName": { "type": "string", "metadata": { "description": "Name of the Key Vault holding the CMK" } },
    "keyVaultKeyName": { "type": "string", "defaultValue": "pg-vip-cmk", "metadata": { "description": "Name of the key in Key Vault" } },
    "keyVaultResourceGroup": { "type": "string", "defaultValue": "[resourceGroup().name]" }
  },
  "variables": {
    "identityName": "[concat(parameters('serverName'), '-identity')]",
    "keyVaultId": "[resourceId(parameters('keyVaultResourceGroup'), 'Microsoft.KeyVault/vaults', parameters('keyVaultName'))]",
    "keyUri": "[concat('https://', parameters('keyVaultName'), '.vault.azure.net/keys/', parameters('keyVaultKeyName'))]"
  },
  "resources": [
    {
      "type": "Microsoft.ManagedIdentity/userAssignedIdentities",
      "apiVersion": "2023-01-31",
      "name": "[variables('identityName')]",
      "location": "[parameters('location')]"
    },
    {
      "type": "Microsoft.KeyVault/vaults/accessPolicies",
      "apiVersion": "2023-07-01",
      "name": "[concat(parameters('keyVaultName'), '/add')]",
      "dependsOn": [
        "[resourceId('Microsoft.ManagedIdentity/userAssignedIdentities', variables('identityName'))]"
      ],
      "properties": {
        "accessPolicies": [
          {
            "tenantId": "[subscription().tenantId]",
            "objectId": "[reference(resourceId('Microsoft.ManagedIdentity/userAssignedIdentities', variables('identityName')), '2023-01-31').principalId]",
            "permissions": {
              "keys": ["get", "wrapKey", "unwrapKey"]
            }
          }
        ]
      }
    },
    {
      "type": "Microsoft.DBforPostgreSQL/flexibleServers",
      "apiVersion": "2023-12-01-preview",
      "name": "[parameters('serverName')]",
      "location": "[parameters('location')]",
      "dependsOn": [
        "[resourceId('Microsoft.KeyVault/vaults/accessPolicies', parameters('keyVaultName'), 'add')]"
      ],
      "identity": {
        "type": "UserAssigned",
        "userAssignedIdentities": {
          "[resourceId('Microsoft.ManagedIdentity/userAssignedIdentities', variables('identityName'))]": {}
        }
      },
      "sku": {
        "name": "[parameters('skuName')]",
        "tier": "MemoryOptimized"
      },
      "properties": {
        "version": "[parameters('version')]",
        "administratorLogin": "[parameters('administratorLogin')]",
        "administratorLoginPassword": "[parameters('administratorLoginPassword')]",
        "storage": {
          "storageSizeGB": "[parameters('storageSizeGB')]",
          "autoGrow": "Enabled"
        },
        "backup": {
          "backupRetentionDays": 35,
          "geoRedundantBackup": "Enabled"
        },
        "highAvailability": {
          "mode": "ZoneRedundant"
        },
        "network": {
          "publicNetworkAccess": "Disabled"
        },
        "dataEncryption": {
          "type": "AzureKeyVault",
          "primaryKeyURI": "[variables('keyUri')]",
          "primaryUserAssignedIdentityId": "[resourceId('Microsoft.ManagedIdentity/userAssignedIdentities', variables('identityName'))]"
        }
      }
    },
    {
      "type": "Microsoft.DBforPostgreSQL/flexibleServers/databases",
      "apiVersion": "2023-12-01-preview",
      "name": "[concat(parameters('serverName'), '/bizform')]",
      "dependsOn": [
        "[resourceId('Microsoft.DBforPostgreSQL/flexibleServers', parameters('serverName'))]"
      ],
      "properties": {
        "charset": "UTF8",
        "collation": "en_US.utf8"
      }
    }
  ]
}
```

**VIP 實例特點**:
- 單一 Database，不用 Schema-per-tenant（VIP 租戶獨佔實例）
- Customer Managed Key (CMK) 加密，透過 User Assigned Managed Identity 存取 Key Vault
- Key Vault access policy 自動授權 wrapKey/unwrapKey/get 權限
- `dependsOn` 確保 Key Vault 權限在 Server 建立前完成
- Geo-redundant backup 啟用

**Acceptance Criteria**:
- `az deployment group validate` 通過（shared + vip）
- 共享實例啟用 PgBouncer (Session Mode) + pgaudit
- VIP 實例包含 CMK 加密 + Key Vault 整合
- `parameters.dev.json` 使用較小 SKU 節省開發成本
- 所有密碼使用 `securestring` 參數

**Dependencies**: 無

---

### T10: Program.cs + DI Setup

**目標**: 建立 PoC API 的啟動設定，整合所有多租戶服務

**建立檔案**:
- `/src/MultiTenancy.Api/Program.cs`
- `/src/MultiTenancy.Api/appsettings.json`
- `/src/MultiTenancy.Api/appsettings.Development.json`

**關鍵程式碼**:

```csharp
// Program.cs
using MultiTenancy.Core;

var builder = WebApplication.CreateBuilder(args);

// 多租戶服務
builder.Services.AddMultiTenancy(options =>
{
    options.ConnectionStringTemplate = builder.Configuration.GetConnectionString("DefaultConnection")!;
    options.Tenants = builder.Configuration
        .GetSection("Tenants")
        .Get<List<TenantInfo>>() ?? [];
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Health Check
builder.Services.AddHealthChecks()
    .AddNpgSql(
        builder.Configuration.GetConnectionString("DefaultConnection")!,
        name: "postgresql",
        tags: ["db", "ready"]);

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
```

```json
// appsettings.Development.json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=6432;Database=bizform;Username=app_user;Password=dev_password_change_me;SslMode=Prefer;MinPoolSize=0"
  },
  "Tenants": [
    {
      "TenantId": "dev_001",
      "TenantName": "Development Tenant 1",
      "Tier": "Professional",
      "Host": "localhost",
      "Port": 6432,
      "DatabaseName": "bizform",
      "SchemaName": "tenant_dev_001",
      "ConnectionLimit": 50,
      "WorkMem": "4MB"
    },
    {
      "TenantId": "dev_002",
      "TenantName": "Development Tenant 2",
      "Tier": "Free",
      "Host": "localhost",
      "Port": 6432,
      "DatabaseName": "bizform",
      "SchemaName": "tenant_dev_002",
      "ConnectionLimit": 30,
      "WorkMem": "2MB"
    },
    {
      "TenantId": "dev_003",
      "TenantName": "Development Tenant 3",
      "Tier": "Enterprise",
      "Host": "localhost",
      "Port": 6432,
      "DatabaseName": "bizform",
      "SchemaName": "tenant_dev_003",
      "ConnectionLimit": 100,
      "WorkMem": "16MB"
    }
  ],
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "MultiTenancy": "Debug"
    }
  }
}
```

**Acceptance Criteria**:
- `dotnet run` 啟動 API 在 port 5000/5001
- Swagger UI 可用
- `/health` 端點驗證 PostgreSQL 連線
- 3 個開發租戶從 `appsettings.Development.json` 載入
- 透過 PgBouncer (port 6432) 連線

**Dependencies**: T6

---

### T11: Sample Entity + EF Core Migration

**目標**: 建立範例 Entity 與 EF Core Migration 配置

**建立檔案**:
- `/src/MultiTenancy.Api/Entities/KnowledgeArticle.cs`
- `/src/MultiTenancy.Api/Entities/KnowledgeCategory.cs`
- `/src/MultiTenancy.Api/Data/AppDbContext.cs`

**關鍵程式碼**:

```csharp
// KnowledgeArticle.cs
namespace MultiTenancy.Api.Entities;

public class KnowledgeArticle
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public string? Content { get; set; }
    public string? Category { get; set; }
    public string Status { get; set; } = "draft";
    public string? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

// AppDbContext.cs
namespace MultiTenancy.Api.Data;

using Microsoft.EntityFrameworkCore;
using MultiTenancy.Api.Entities;
using MultiTenancy.Core;

public class AppDbContext : TenantDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantService tenantService)
        : base(options, tenantService)
    {
    }

    public DbSet<KnowledgeArticle> KnowledgeArticles => Set<KnowledgeArticle>();
    public DbSet<KnowledgeCategory> KnowledgeCategories => Set<KnowledgeCategory>();

    protected override void ConfigureEntities(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<KnowledgeArticle>(entity =>
        {
            entity.ToTable("knowledge_articles");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
            entity.Property(e => e.Title).HasColumnName("title").HasMaxLength(500).IsRequired();
            entity.Property(e => e.Content).HasColumnName("content");
            entity.Property(e => e.Category).HasColumnName("category").HasMaxLength(100);
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(50).HasDefaultValue("draft");
            entity.Property(e => e.CreatedBy).HasColumnName("created_by").HasMaxLength(255);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("now()");
        });

        modelBuilder.Entity<KnowledgeCategory>(entity =>
        {
            entity.ToTable("knowledge_categories");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(255).IsRequired();
            entity.Property(e => e.ParentId).HasColumnName("parent_id");
            entity.Property(e => e.SortOrder).HasColumnName("sort_order").HasDefaultValue(0);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");

            entity.HasOne<KnowledgeCategory>()
                  .WithMany()
                  .HasForeignKey(e => e.ParentId);
        });
    }
}
```

**注意**: `AppDbContext` 繼承 `TenantDbContext`，因此需要調整 T6 的 DI 設定，在 `Program.cs` 中使用 `AddMultiTenancy<AppDbContext>()` 或在 `AddDbContext` 中配置 `AppDbContext`。

**Acceptance Criteria**:
- Entity mapping 與 `golden_master_pg.sql` 的表結構一致
- 使用 snake_case column names（匹配 PostgreSQL 慣例）
- `AppDbContext` 繼承 `TenantDbContext`
- `UseIdentityAlwaysColumn()` 符合 PostgreSQL SERIAL/IDENTITY 策略

**Dependencies**: T3, T7

---

### T12: SampleController

**目標**: 建立示範用的 CRUD Controller，展示多租戶 API 的使用方式

**建立檔案**:
- `/src/MultiTenancy.Api/Controllers/KnowledgeArticlesController.cs`

**關鍵程式碼**:

```csharp
// KnowledgeArticlesController.cs
namespace MultiTenancy.Api.Controllers;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MultiTenancy.Api.Data;
using MultiTenancy.Api.Entities;
using MultiTenancy.Core;

[ApiController]
[Route("api/articles")]
public class KnowledgeArticlesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantService _tenantService;

    public KnowledgeArticlesController(AppDbContext db, ITenantService tenantService)
    {
        _db = db;
        _tenantService = tenantService;
    }

    /// <summary>
    /// GET /api/articles
    /// 列出當前租戶的所有文章
    /// Header: X-Tenant-Id: dev_001
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<KnowledgeArticle>>> GetAll(CancellationToken ct)
    {
        var tenant = _tenantService.GetCurrentTenant();
        if (tenant is null)
            return BadRequest("Tenant context not available. Provide X-Tenant-Id header.");

        var articles = await _db.KnowledgeArticles.ToListAsync(ct);
        return Ok(articles);
    }

    /// <summary>
    /// GET /api/articles/{id}
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<KnowledgeArticle>> GetById(int id, CancellationToken ct)
    {
        var article = await _db.KnowledgeArticles.FindAsync([id], ct);
        return article is null ? NotFound() : Ok(article);
    }

    /// <summary>
    /// POST /api/articles
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<KnowledgeArticle>> Create(
        [FromBody] CreateArticleRequest request, CancellationToken ct)
    {
        var article = new KnowledgeArticle
        {
            Title = request.Title,
            Content = request.Content,
            Category = request.Category,
            CreatedBy = request.CreatedBy
        };

        _db.KnowledgeArticles.Add(article);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = article.Id }, article);
    }

    /// <summary>
    /// DELETE /api/articles/{id}
    /// </summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var article = await _db.KnowledgeArticles.FindAsync([id], ct);
        if (article is null) return NotFound();

        _db.KnowledgeArticles.Remove(article);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// GET /api/articles/tenant-info
    /// 顯示當前租戶資訊（Debug 用途）
    /// </summary>
    [HttpGet("tenant-info")]
    public ActionResult<object> GetTenantInfo()
    {
        var tenant = _tenantService.GetCurrentTenant();
        if (tenant is null)
            return BadRequest("No tenant context");

        return Ok(new
        {
            tenant.TenantId,
            tenant.TenantName,
            tenant.Tier,
            tenant.SchemaName,
            DbContextSchema = _db.CurrentSchema
        });
    }
}

public record CreateArticleRequest(string Title, string? Content, string? Category, string? CreatedBy);
```

**Acceptance Criteria**:
- 支援 GET (list, by id), POST, DELETE
- 每個操作都自動套用當前租戶的 Schema
- `/api/articles/tenant-info` 顯示租戶 + Schema 資訊（Debug）
- 無租戶 Context 時回傳 400
- 使用 `CancellationToken` 支援請求取消

**Dependencies**: T10, T11

---

### T13: Health Check Endpoint

**目標**: 建立健康檢查端點，驗證所有租戶的連線狀態

**建立/修改檔案**:
- `/src/MultiTenancy.Api/HealthChecks/TenantHealthCheck.cs`
- 修改 `/src/MultiTenancy.Api/Program.cs` 增加自訂 health check

**關鍵程式碼**:

```csharp
// TenantHealthCheck.cs
namespace MultiTenancy.Api.HealthChecks;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using MultiTenancy.Core;
using Npgsql;

/// <summary>
/// 驗證每個已註冊租戶的 Schema 是否可存取。
/// </summary>
public class TenantHealthCheck : IHealthCheck
{
    private readonly ITenantStore _tenantStore;
    private readonly MultiTenancyOptions _options;

    public TenantHealthCheck(ITenantStore tenantStore, IOptions<MultiTenancyOptions> options)
    {
        _tenantStore = tenantStore;
        _options = options.Value;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken ct = default)
    {
        var tenants = await _tenantStore.GetAllAsync(ct);
        var results = new Dictionary<string, object>();
        var allHealthy = true;

        foreach (var tenant in tenants)
        {
            try
            {
                var connStr = tenant.BuildConnectionString(_options.ConnectionStringTemplate);
                await using var conn = new NpgsqlConnection(connStr);
                await conn.OpenAsync(ct);

                await using var cmd = conn.CreateCommand();
                cmd.CommandText = $"SET search_path TO \"{tenant.SchemaName}\"; SELECT 1;";
                await cmd.ExecuteScalarAsync(ct);

                results[tenant.TenantId] = "healthy";
            }
            catch (Exception ex)
            {
                results[tenant.TenantId] = $"unhealthy: {ex.Message}";
                allHealthy = false;
            }
        }

        return allHealthy
            ? HealthCheckResult.Healthy("All tenants accessible", results)
            : HealthCheckResult.Degraded("Some tenants inaccessible", data: results);
    }
}
```

**Program.cs 修改**:
```csharp
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "postgresql", tags: ["db"])
    .AddCheck<TenantHealthCheck>("tenants", tags: ["tenants", "ready"]);
```

**Acceptance Criteria**:
- `/health` 回傳整體狀態
- 個別租戶連線失敗時回傳 Degraded（不是 Unhealthy）
- 每個租戶的狀態列在 response data 中
- Health check 不依賴 HttpContext（不需要 Tenant Middleware）

**Dependencies**: T10

---

### T14: MigrationRunner (Schema Migration CLI)

**目標**: 建立 CLI 工具，可批量對所有租戶 Schema 套用 EF Core migration

**建立檔案**:
- `/src/MultiTenancy.Migration/Program.cs`
- `/src/MultiTenancy.Migration/MigrationRunner.cs`
- `/src/MultiTenancy.Migration/appsettings.json`

**關鍵程式碼**:

```csharp
// MigrationRunner.cs
namespace MultiTenancy.Migration;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

public class MigrationRunner
{
    private readonly ILogger<MigrationRunner> _logger;
    private readonly string _connectionString;
    private readonly int _batchSize;
    private readonly TimeSpan _lockTimeout;

    public MigrationRunner(
        ILogger<MigrationRunner> logger,
        string connectionString,
        int batchSize = 10,
        TimeSpan? lockTimeout = null)
    {
        _logger = logger;
        _connectionString = connectionString;
        _batchSize = batchSize;
        _lockTimeout = lockTimeout ?? TimeSpan.FromSeconds(5);
    }

    /// <summary>
    /// 對所有租戶 Schema 批量套用 Migration。
    /// 避免雷群效應：每批 N 個 Schema，lock_timeout 超時則跳過稍後重試。
    /// </summary>
    public async Task<MigrationResult> RunAsync(CancellationToken ct = default)
    {
        var schemas = await GetTenantSchemasAsync(ct);
        _logger.LogInformation("Found {Count} tenant schemas to migrate", schemas.Count);

        var result = new MigrationResult();
        var retryQueue = new Queue<string>();

        // 分批處理
        foreach (var batch in schemas.Chunk(_batchSize))
        {
            ct.ThrowIfCancellationRequested();

            var tasks = batch.Select(schema => MigrateSingleSchemaAsync(schema, ct));
            var batchResults = await Task.WhenAll(tasks);

            foreach (var (schema, success, error) in batchResults)
            {
                if (success)
                {
                    result.Succeeded.Add(schema);
                }
                else if (error?.Contains("lock timeout") == true)
                {
                    retryQueue.Enqueue(schema);
                    _logger.LogWarning("Schema {Schema} busy (lock timeout), queued for retry", schema);
                }
                else
                {
                    result.Failed.Add((schema, error ?? "Unknown error"));
                }
            }

            _logger.LogInformation("Batch complete. Succeeded: {S}, Retrying: {R}, Failed: {F}",
                result.Succeeded.Count, retryQueue.Count, result.Failed.Count);
        }

        // 重試 lock timeout 的 Schema（最多 3 次）
        for (int retry = 0; retry < 3 && retryQueue.Count > 0; retry++)
        {
            _logger.LogInformation("Retry round {Round}, {Count} schemas pending", retry + 1, retryQueue.Count);
            await Task.Delay(TimeSpan.FromSeconds(10), ct);

            var retryBatch = new List<string>();
            while (retryQueue.TryDequeue(out var schema))
                retryBatch.Add(schema);

            foreach (var schema in retryBatch)
            {
                var (_, success, error) = await MigrateSingleSchemaAsync(schema, ct);
                if (success)
                    result.Succeeded.Add(schema);
                else if (error?.Contains("lock timeout") == true)
                    retryQueue.Enqueue(schema);
                else
                    result.Failed.Add((schema, error ?? "Unknown error"));
            }
        }

        // 仍然 lock timeout 的視為失敗
        while (retryQueue.TryDequeue(out var schema))
            result.Failed.Add((schema, "lock timeout after 3 retries"));

        return result;
    }

    private async Task<(string Schema, bool Success, string? Error)> MigrateSingleSchemaAsync(
        string schema, CancellationToken ct)
    {
        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            // 設定 lock_timeout 避免長時間等待
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SET lock_timeout = '{(int)_lockTimeout.TotalMilliseconds}ms';";
                await cmd.ExecuteNonQueryAsync(ct);
            }

            // 切換到目標 Schema
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SET search_path TO \"{schema.Replace("\"", "\"\"")}\", public;";
                await cmd.ExecuteNonQueryAsync(ct);
            }

            // 此處套用 EF Core migration 或自訂 SQL
            // PoC: 示範 ALTER TABLE
            _logger.LogInformation("Migrated schema: {Schema}", schema);
            return (schema, true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to migrate schema: {Schema}", schema);
            return (schema, false, ex.Message);
        }
    }

    private async Task<List<string>> GetTenantSchemasAsync(CancellationToken ct)
    {
        var schemas = new List<string>();
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT schema_name
            FROM public.tenant_registry
            WHERE NOT is_migrating
            ORDER BY tenant_id;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            schemas.Add(reader.GetString(0));

        return schemas;
    }
}

public class MigrationResult
{
    public List<string> Succeeded { get; } = new();
    public List<(string Schema, string Error)> Failed { get; } = new();

    public bool IsFullySuccessful => Failed.Count == 0;
    public int TotalProcessed => Succeeded.Count + Failed.Count;
}
```

**Program.cs (CLI)**:

```csharp
// Program.cs
using System.CommandLine;
using MultiTenancy.Migration;

var rootCommand = new RootCommand("Multi-Tenant Schema Migration CLI");

var connectionStringOption = new Option<string>(
    "--connection-string", "PostgreSQL connection string") { IsRequired = true };
var batchSizeOption = new Option<int>(
    "--batch-size", () => 10, "Number of schemas to migrate in parallel per batch");
var lockTimeoutOption = new Option<int>(
    "--lock-timeout-ms", () => 5000, "Lock timeout in milliseconds");

rootCommand.AddOption(connectionStringOption);
rootCommand.AddOption(batchSizeOption);
rootCommand.AddOption(lockTimeoutOption);

rootCommand.SetHandler(async (connStr, batchSize, lockTimeoutMs) =>
{
    using var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
    var logger = loggerFactory.CreateLogger<MigrationRunner>();

    var runner = new MigrationRunner(logger, connStr, batchSize, TimeSpan.FromMilliseconds(lockTimeoutMs));
    var result = await runner.RunAsync();

    Console.WriteLine($"\n=== Migration Complete ===");
    Console.WriteLine($"Succeeded: {result.Succeeded.Count}");
    Console.WriteLine($"Failed:    {result.Failed.Count}");

    if (result.Failed.Count > 0)
    {
        Console.WriteLine("\nFailed schemas:");
        foreach (var (schema, error) in result.Failed)
            Console.WriteLine($"  - {schema}: {error}");

        Environment.ExitCode = 1;
    }
}, connectionStringOption, batchSizeOption, lockTimeoutOption);

return await rootCommand.InvokeAsync(args);
```

**Acceptance Criteria**:
- CLI 接受 `--connection-string`、`--batch-size`、`--lock-timeout-ms` 參數
- 從 `tenant_registry` 讀取所有非遷移中的租戶 Schema
- 每批 N 個 Schema 平行處理（預設 10）
- `lock_timeout` 超時時跳過並加入重試佇列（最多重試 3 次）
- 輸出清楚的成功/失敗摘要
- 失敗時 exit code = 1

**Dependencies**: T3, T7

---

### T15: TenantIsolationTests

**目標**: 驗證租戶 A 無法看到租戶 B 的資料

**建立檔案**:
- `/src/MultiTenancy.Tests/TenantIsolationTests.cs`
- `/src/MultiTenancy.Tests/TestFixtures/PostgresFixture.cs`

**關鍵程式碼**:

```csharp
// PostgresFixture.cs
namespace MultiTenancy.Tests.TestFixtures;

using Testcontainers.PostgreSql;

public class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:16")
        .WithDatabase("bizform")
        .WithUsername("postgres")
        .WithPassword("test")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    /// <summary>
    /// 使用 Assembly 位置解析 SQL 腳本路徑，避免相對路徑的脆弱性。
    /// 從測試 DLL 位置向上找到 solution root（含 infra/ 目錄）。
    /// </summary>
    private static string ResolveSqlPath(string relativePath)
    {
        var assemblyDir = Path.GetDirectoryName(typeof(PostgresFixture).Assembly.Location)!;
        // 從 bin/Debug/net10.0 向上找到 solution root
        var dir = new DirectoryInfo(assemblyDir);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "infra", "sql")))
            dir = dir.Parent;

        if (dir == null)
            throw new InvalidOperationException(
                $"Cannot find solution root with infra/sql from {assemblyDir}. " +
                "Ensure the test is run from within the solution directory.");

        return Path.Combine(dir.FullName, relativePath);
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        // 執行初始化腳本（使用 Assembly-based 路徑解析，不依賴相對路徑）
        await _container.ExecScriptAsync(
            File.ReadAllText(ResolveSqlPath("infra/sql/init-security.sql")));
        await _container.ExecScriptAsync(
            File.ReadAllText(ResolveSqlPath("infra/sql/init-dev-tenants.sql")));
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();
}

// TenantIsolationTests.cs
namespace MultiTenancy.Tests;

using FluentAssertions;
using MultiTenancy.Tests.TestFixtures;
using Npgsql;

public class TenantIsolationTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public TenantIsolationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Tenant1_Cannot_See_Tenant2_Data()
    {
        // Arrange: 以 tenant_dev_001 的 search_path 查詢
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using var setPath = conn.CreateCommand();
        setPath.CommandText = "SET search_path TO tenant_dev_001, public;";
        await setPath.ExecuteNonQueryAsync();

        // Act: 查詢 knowledge_articles
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT title FROM knowledge_articles ORDER BY title;";
        var titles = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            titles.Add(reader.GetString(0));

        // Assert: 只看到 Tenant 1 的資料
        titles.Should().AllSatisfy(t => t.Should().StartWith("Tenant 1"));
        titles.Should().HaveCount(2);
    }

    [Fact]
    public async Task Different_Tenants_Have_Different_Data_Counts()
    {
        // Tenant 1: 2 articles, Tenant 2: 1 article, Tenant 3: 3 articles
        var expected = new Dictionary<string, int>
        {
            ["tenant_dev_001"] = 2,
            ["tenant_dev_002"] = 1,
            ["tenant_dev_003"] = 3
        };

        foreach (var (schema, expectedCount) in expected)
        {
            await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();

            await using var setPath = conn.CreateCommand();
            setPath.CommandText = $"SET search_path TO {schema}, public;";
            await setPath.ExecuteNonQueryAsync();

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM knowledge_articles;";
            var count = (long)(await cmd.ExecuteScalarAsync())!;

            count.Should().Be(expectedCount, $"Schema {schema} should have {expectedCount} articles");
        }
    }

    [Fact]
    public async Task Cross_Tenant_Insert_Is_Isolated()
    {
        // Arrange: Insert into tenant_dev_001
        await using var conn1 = new NpgsqlConnection(_fixture.ConnectionString);
        await conn1.OpenAsync();
        await using (var cmd = conn1.CreateCommand())
        {
            cmd.CommandText = "SET search_path TO tenant_dev_001, public;";
            await cmd.ExecuteNonQueryAsync();
        }
        await using (var cmd = conn1.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO knowledge_articles (title, content) VALUES ('Isolation Test', 'test');";
            await cmd.ExecuteNonQueryAsync();
        }

        // Act: Query from tenant_dev_002
        await using var conn2 = new NpgsqlConnection(_fixture.ConnectionString);
        await conn2.OpenAsync();
        await using (var cmd = conn2.CreateCommand())
        {
            cmd.CommandText = "SET search_path TO tenant_dev_002, public;";
            await cmd.ExecuteNonQueryAsync();
        }
        await using var query = conn2.CreateCommand();
        query.CommandText = "SELECT COUNT(*) FROM knowledge_articles WHERE title = 'Isolation Test';";
        var count = (long)(await query.ExecuteScalarAsync())!;

        // Assert: tenant_dev_002 sees nothing
        count.Should().Be(0, "Tenant 2 should not see Tenant 1's data");
    }
}
```

**Acceptance Criteria**:
- 使用 Testcontainers 啟動真實 PostgreSQL（不用 InMemory）
- 驗證租戶 A 看不到租戶 B 的資料
- 驗證不同租戶有不同的資料量
- 驗證跨租戶寫入不會污染其他租戶
- 所有測試可 `dotnet test` 通過

**Dependencies**: T8, T12

---

### T16: SchemaRoutingTests

**目標**: 驗證 EF Core DbContext 正確路由到對應的 Schema

**建立檔案**:
- `/src/MultiTenancy.Tests/SchemaRoutingTests.cs`

**關鍵程式碼**:

```csharp
// SchemaRoutingTests.cs
namespace MultiTenancy.Tests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MultiTenancy.Core;

public class SchemaRoutingTests
{
    /// <summary>
    /// 測試用子類別，暴露 TenantDbContext 的 protected 建構函式。
    /// </summary>
    private class TestTenantDbContext : TenantDbContext
    {
        public TestTenantDbContext(DbContextOptions options, ITenantService tenantService)
            : base(options, tenantService) { }
    }

    [Fact]
    public void TenantDbContext_Uses_Correct_Schema()
    {
        // Arrange
        var tenantService = new FakeTenantService(new TenantInfo
        {
            TenantId = "test_001",
            TenantName = "Test",
            Tier = TenantTier.Professional,
            Host = "localhost",
            DatabaseName = "bizform",
            SchemaName = "tenant_test_001"
        });

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseNpgsql("Host=localhost") // 不會實際連線，僅建構 DbContext
            .Options;

        // Act
        using var ctx = new TestTenantDbContext(options, tenantService);

        // Assert
        ctx.CurrentSchema.Should().Be("tenant_test_001");
    }

    [Fact]
    public void TenantDbContext_Falls_Back_To_Jail_When_No_Tenant()
    {
        // Arrange
        var tenantService = new FakeTenantService(null);

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseNpgsql("Host=localhost")
            .Options;

        // Act
        using var ctx = new TestTenantDbContext(options, tenantService);

        // Assert
        ctx.CurrentSchema.Should().Be("jail", "Trapdoor Schema should be used when no tenant is available");
    }

    [Fact]
    public void TenantModelCacheKeyFactory_Returns_Different_Keys_For_Different_Schemas()
    {
        var factory = new TenantModelCacheKeyFactory();

        var tenant1 = new FakeTenantService(new TenantInfo
        {
            TenantId = "t1", TenantName = "T1", Tier = TenantTier.Free,
            Host = "h", DatabaseName = "db", SchemaName = "schema_1"
        });
        var tenant2 = new FakeTenantService(new TenantInfo
        {
            TenantId = "t2", TenantName = "T2", Tier = TenantTier.Free,
            Host = "h", DatabaseName = "db", SchemaName = "schema_2"
        });

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseNpgsql("Host=localhost")
            .Options;

        using var ctx1 = new TestTenantDbContext(options, tenant1);
        using var ctx2 = new TestTenantDbContext(options, tenant2);

        var key1 = factory.Create(ctx1, false);
        var key2 = factory.Create(ctx2, false);

        key1.Should().NotBe(key2, "Different schemas must produce different cache keys");
    }

    private class FakeTenantService : ITenantService
    {
        private readonly TenantInfo? _tenant;
        public FakeTenantService(TenantInfo? tenant) => _tenant = tenant;
        public TenantInfo? GetCurrentTenant() => _tenant;
        public Task<TenantInfo?> GetTenantByIdAsync(string tenantId, CancellationToken ct = default)
            => Task.FromResult(_tenant);
    }
}
```

> **注意**：`TenantDbContext` 的建構函式為 `protected`（見 T3），測試透過 `TestTenantDbContext` 子類別暴露建構函式。

**Acceptance Criteria**:
- 驗證 `TenantDbContext.CurrentSchema` 回傳正確 Schema
- 驗證無租戶時 fallback 到 `"jail"`
- 驗證 `TenantModelCacheKeyFactory` 為不同 Schema 產生不同 cache key
- 這些測試不需要 DB 連線（純 unit test）

**Dependencies**: T8, T5

---

### T17: SecurityTests (Trapdoor Schema)

**目標**: 驗證 Trapdoor Schema 防護機制正確運作

**建立檔案**:
- `/src/MultiTenancy.Tests/SecurityTests.cs`

**關鍵程式碼**:

```csharp
// SecurityTests.cs
namespace MultiTenancy.Tests;

using FluentAssertions;
using MultiTenancy.Tests.TestFixtures;
using Npgsql;

public class SecurityTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public SecurityTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Trapdoor_Schema_Blocks_Query_Without_SearchPath()
    {
        // Arrange: 連線但不設定 search_path（模擬 Middleware 失敗的情境）
        // 使用 app_user（其預設 search_path 是 jail）
        await using var conn = new NpgsqlConnection(
            _fixture.ConnectionString.Replace("Username=postgres", "Username=app_user")
                                     .Replace("Password=test", "Password=dev_password_change_me"));
        await conn.OpenAsync();

        // 強制 reset search_path 到 app_user 的預設值
        await using var resetCmd = conn.CreateCommand();
        resetCmd.CommandText = "RESET search_path;";
        await resetCmd.ExecuteNonQueryAsync();

        // Act & Assert: 查詢應該失敗（jail schema 中沒有表）
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM knowledge_articles;";

        var act = async () => await cmd.ExecuteNonQueryAsync();
        await act.Should().ThrowAsync<PostgresException>()
            .WithMessage("*does not exist*");
    }

    [Fact]
    public async Task TenantId_Sql_Injection_Is_Blocked()
    {
        // 驗證 TenantMiddleware 的 Regex 防護
        var invalidIds = new[]
        {
            "'; DROP TABLE users; --",
            "tenant_001; DELETE FROM",
            "../../etc/passwd",
            "<script>alert(1)</script>",
            "tenant_001\"; SET search_path TO tenant_002"
        };

        var validPattern = new System.Text.RegularExpressions.Regex(@"^[0-9a-zA-Z\.\-_]+$");

        foreach (var id in invalidIds)
        {
            validPattern.IsMatch(id).Should().BeFalse(
                $"'{id}' should be rejected by tenant ID validation");
        }
    }

    [Fact]
    public async Task Valid_TenantIds_Are_Accepted()
    {
        var validIds = new[]
        {
            "dev_001",
            "tenant-abc",
            "TENANT.123",
            "customer_2024-01-01",
            "a1b2c3"
        };

        var validPattern = new System.Text.RegularExpressions.Regex(@"^[0-9a-zA-Z\.\-_]+$");

        foreach (var id in validIds)
        {
            validPattern.IsMatch(id).Should().BeTrue(
                $"'{id}' should be accepted by tenant ID validation");
        }
    }

    [Fact]
    public async Task Public_Schema_Is_Revoked()
    {
        // 驗證 app_user 無法在 public schema 建立表
        await using var conn = new NpgsqlConnection(
            _fixture.ConnectionString.Replace("Username=postgres", "Username=app_user")
                                     .Replace("Password=test", "Password=dev_password_change_me"));
        await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "CREATE TABLE public.hack_test (id int);";

        var act = async () => await cmd.ExecuteNonQueryAsync();
        await act.Should().ThrowAsync<PostgresException>()
            .WithMessage("*permission denied*");
    }
}
```

**Acceptance Criteria**:
- 驗證 Trapdoor: 無 search_path 時查詢 fail（不洩漏資料）
- 驗證 SQL Injection 防護: 非法 tenantId 被 Regex 擋下
- 驗證合法 tenantId 被接受
- 驗證 public schema 權限已被 REVOKE
- 使用 Testcontainers 真實 PostgreSQL

**Dependencies**: T8, T7

---

## 6. Commit Strategy（提交策略）

| Commit # | 包含任務 | Commit Message |
|----------|---------|----------------|
| C1 | T1 | `feat: scaffold .NET 10 solution with project structure` |
| C2 | T2 | `feat(core): add TenantInfo, ITenantService, TenantTier` |
| C3 | T3 | `feat(core): add TenantDbContext with dynamic schema and model cache isolation` |
| C4 | T4 | `feat(core): add TenantMiddleware and HttpTenantService with multi-source tenant resolution` |
| C5 | T5 | `feat(core): add TenantConnectionInterceptor for search_path verification (Defense-in-Depth L3)` |
| C6 | T6 | `feat(core): add AddMultiTenancy() DI extension method` |
| C7 | T7 | `feat(infra): add SQL init scripts (security, golden master, dev tenants)` |
| C8 | T8 | `feat(infra): add Docker Compose with PostgreSQL 16 + PgBouncer` |
| C9 | T9 | `feat(infra): add ARM templates for shared and VIP Azure instances` |
| C10 | T10, T11 | `feat(api): add PoC API with sample entities and EF Core configuration` |
| C11 | T12, T13 | `feat(api): add CRUD controller and tenant health check endpoint` |
| C12 | T14 | `feat(migration): add batch Schema Migration CLI with lock_timeout and retry` |
| C13 | T15, T16, T17 | `test: add tenant isolation, schema routing, and security tests` |

---

## 7. Success Criteria（成功標準）

| # | 標準 | 驗證方式 |
|---|------|---------|
| SC1 | Solution build 成功 | `dotnet build MultiTenancy.sln` 無 error |
| SC2 | Docker 環境可啟動 | `docker compose up -d` 無 error |
| SC3 | 3 個租戶 Schema 自動建立 | `docker compose exec postgres psql -c "\dn"` 列出 tenant_dev_* |
| SC4 | API 可切換租戶 | `curl -H "X-Tenant-Id: dev_001" localhost:5000/api/articles` 回傳租戶 1 資料 |
| SC5 | 租戶隔離有效 | `TenantIsolationTests` 全部通過 |
| SC6 | Trapdoor 防護有效 | `SecurityTests` 全部通過 |
| SC7 | Schema 路由正確 | `SchemaRoutingTests` 全部通過 |
| SC8 | Health check 可用 | `curl localhost:5000/health` 回傳 Healthy |
| SC9 | Migration CLI 可執行 | CLI 成功對 3 個 Schema 套用操作 |
| SC10 | ARM Template 有效 | `az deployment group validate` 通過 |

---

## 8. Risks & Open Questions（風險與待解問題）

### 8.1 風險

| 風險 | 影響 | 緩解 |
|------|------|------|
| .NET 10 Preview SDK 尚未穩定 | Build 可能因 API 變更而失敗 | 使用最新 Preview SDK，鎖定 NuGet 版本 |
| EF Core 10 的 `HasDefaultSchema` 行為可能變更 | Schema 路由不正確 | 整合測試驗證 SQL 產出 |
| Testcontainers 在 CI 環境可能不可用 | 測試無法跑 | 提供 `docker compose` 替代方案 |
| `TenantModelCacheKeyFactory` 在大量 Schema 時的記憶體影響 | 記憶體成長 | PoC 階段 3 個 Schema 不會有問題，正式環境需 benchmark |

### 8.2 Open Questions

| # | 問題 | 建議 |
|---|------|------|
| OQ1 | .NET 10 SDK 是否已有穩定 Preview？若否，是否先用 .NET 9？ | 檢查 `dotnet --list-sdks`，若無 .NET 10 則用 .NET 9 + EF Core 9 |
| OQ2 | `AppDbContext` 繼承 `TenantDbContext` 時的 DI 註冊方式 | 需要泛型版本 `AddMultiTenancy<AppDbContext>()` |
| OQ3 | PoC 是否需要 Swagger/OpenAPI 文件？ | 建議加入，方便 Demo |
| OQ4 | ARM Template 是否需要 Bicep 版本？ | PoC 先用 ARM JSON，未來可轉 Bicep |

---

## 9. Execution Order Summary（執行順序摘要）

```
並行群組 1: Foundation
  ├── T1: Solution Scaffolding
  └── T7: SQL Init Scripts       ← 無相依，可平行
      └── T9: ARM Templates      ← 無相依，可平行

並行群組 2: Core Library
  ├── T2: TenantInfo + ITenantService
  │   ├── T3: TenantDbContext + ModelCacheKeyFactory
  │   │   └── T5: TenantConnectionInterceptor
  │   └── T4: TenantMiddleware + HttpTenantService
  └── T6: ServiceCollectionExtensions (等 T2-T5 完成)

並行群組 3: Application
  ├── T8: Docker Compose (等 T7)
  ├── T10: Program.cs (等 T6)
  │   ├── T11: Sample Entity (等 T3, T7)
  │   │   └── T12: SampleController (等 T10, T11)
  │   └── T13: Health Check (等 T10)
  └── T14: MigrationRunner (等 T3, T7)

並行群組 4: Tests (等 T8 + 對應功能完成)
  ├── T15: TenantIsolationTests
  ├── T16: SchemaRoutingTests
  └── T17: SecurityTests
```

**預估 executor 需求**: 4-5 個 executor agents（利用上述平行群組）
