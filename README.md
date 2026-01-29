# 多租戶 PostgreSQL 架構

一個企業級多租戶管理系統，使用 Schema-per-tenant 隔離模型在單一 PostgreSQL 資料庫中安全隔離 100+ 租戶。

**技術棧**：.NET 10 | EF Core 10 | PostgreSQL 16 | PgBouncer | xUnit | Testcontainers

---

## 目錄

1. [快速開始](#快速開始)
2. [架構概述](#架構概述)
3. [專案結構](#專案結構)
4. [租戶解析流程](#租戶解析流程)
5. [三層安全防護](#三層安全防護)
6. [配置](#配置)
7. [測試](#測試)
8. [相關文件](#相關文件)

---

## 快速開始

### 前置需求

- Docker 和 Docker Compose
- .NET 10 SDK
- PostgreSQL 16（或使用 Docker）

### 本地開發環境啟動

```bash
# 1. 啟動 PostgreSQL 和 PgBouncer
docker-compose up -d

# 2. 等待資料庫就緒（約 15 秒）
docker-compose ps

# 3. 建立解決方案
dotnet build

# 4. 執行測試
dotnet test src/MultiTenancy.Tests/MultiTenancy.Tests.csproj

# 5. 運行 API
dotnet run --project src/MultiTenancy.Api/MultiTenancy.Api.csproj
```

API 將在 `http://localhost:5000` 啟動，Swagger 文件在 `http://localhost:5000/swagger`。

### 驗證安裝

```bash
# 檢查健康狀態
curl http://localhost:5000/health

# 查詢租戶 1 的知識文章
curl -H "X-Tenant-ID: dev_001" http://localhost:5000/api/knowledge-articles
```

---

## 架構概述

### 設計理念

此系統實現了 **schema-per-tenant** 隔離模型，在單一 PostgreSQL 資料庫中為每個租戶建立獨立的 Schema：

```
┌─────────────────────────────────────┐
│      .NET 10 Web API                │
│  ┌────────────────────────────────┐ │
│  │   TenantMiddleware             │ │
│  │ 解析租戶 ID（Header/Route/QS）  │ │
│  └────────────┬───────────────────┘ │
│               │                      │
│  ┌────────────▼───────────────────┐ │
│  │   TenantDbContext              │ │
│  │ HasDefaultSchema("tenant_xxx")  │ │
│  └────────────┬───────────────────┘ │
└───────────────┼──────────────────────┘
                │
       ┌────────▼────────┐
       │   PgBouncer     │
       │  (Session Mode) │
       └────────┬────────┘
                │
       ┌────────▼──────────────────┐
       │  PostgreSQL 16            │
       │                           │
       │  ├─ tenant_dev_001 Schema │
       │  ├─ tenant_dev_002 Schema │
       │  ├─ tenant_dev_003 Schema │
       │  └─ jail Schema (Trapdoor)│
       └────────────────────────────┘
```

### 核心特性

| 特性 | 說明 |
|------|------|
| **Schema-per-tenant** | 每個租戶獨立的 PostgreSQL Schema，單一資料庫 + 連線池 |
| **三層安全防護** | Trapdoor Schema + REVOKE + Application 驗證 |
| **動態連線管理** | `SET search_path TO tenant_xxx, public;` 動態路由 |
| **PgBouncer 集成** | Session Mode 連線池，支援 100+ 租戶 |
| **租戶分級** | Free / Professional / Enterprise 資源隔離 |
| **多實例架構** | 共享實例（付費 + 免費租戶）+ VIP 專屬實例 |

---

## 專案結構

```
multiTenantPostgresql/
├── src/
│   ├── MultiTenancy.Core/               ← 核心 Library
│   │   ├── ITenantService.cs            租戶解析介面
│   │   ├── TenantInfo.cs                租戶資訊 DTO
│   │   ├── TenantDbContext.cs           動態 Schema DbContext
│   │   ├── TenantModelCacheKeyFactory.cs 模型快取隔離
│   │   ├── TenantMiddleware.cs          HTTP 請求級租戶解析
│   │   ├── TenantConnectionInterceptor.cs 連線攔截器
│   │   ├── HttpTenantService.cs         HTTP 租戶服務
│   │   └── ServiceCollectionExtensions.cs AddMultiTenancy() 擴充
│   │
│   ├── MultiTenancy.Api/                ← 示例 Web API
│   │   ├── Program.cs
│   │   ├── appsettings.json / Development.json
│   │   ├── Controllers/
│   │   │   └── KnowledgeArticlesController.cs
│   │   ├── Data/
│   │   │   └── AppDbContext.cs
│   │   ├── Entities/
│   │   │   ├── KnowledgeArticle.cs
│   │   │   └── KnowledgeCategory.cs
│   │   └── HealthChecks/
│   │       └── TenantHealthCheck.cs
│   │
│   ├── MultiTenancy.Migration/          ← 遷移工具 CLI
│   │   └── MigrationRunner.cs
│   │
│   └── MultiTenancy.Tests/              ← 測試專案
│       ├── TenantIsolationTests.cs      租戶隔離驗證
│       ├── SchemaRoutingTests.cs        Schema 路由測試
│       ├── TenantConnectionInterceptorTests.cs
│       ├── HttpTenantServiceTests.cs
│       └── TestFixtures/
│           └── PostgresFixture.cs       Testcontainers 設置
│
├── infra/
│   ├── sql/
│   │   ├── golden_master_pg.sql         標準 Schema DDL
│   │   ├── golden_master_pg_fk.sql      外鍵約束（分離）
│   │   ├── init-security.sql            Trapdoor + Role 設定
│   │   ├── init-dev-tenants.sql         開發用測試租戶
│   │   └── post_load_optimize.sql       Post-Load 優化 SQL
│   └── arm-templates/
│       ├── shared-instance.json         Azure Flex Server ARM Template
│       └── vip-instance.json            VIP 專屬實例 Template
│
├── docker-compose.yml                   本地開發環境
├── MultiTenancy.sln
└── docs/
    └── plans/
        └── 2026-01-29-multi-tenant-postgresql-design.md
```

---

## 租戶解析流程

租戶 ID 解析遵循優先級順序：**HTTP Header → Route Parameter → Query String**

### 1. 解析階段（TenantMiddleware）

```csharp
// 優先順序
1. X-Tenant-ID Header      (最高優先級)
2. Route Parameter          ({tenantId} in URL)
3. Query String Parameter   (?tenantId=...)
4. Default / None          (可選路由，跳過租戶中介軟體)
```

### 2. 驗證階段

```csharp
// 示例要求
GET /api/knowledge-articles
Header: X-Tenant-ID: dev_001
```

**驗證步驟**：

1. **格式檢查**：租戶 ID 必須符合 `^[0-9a-zA-Z\.\-_]+$` (防 SQL Injection)
2. **存在檢查**：從 Tenant Store 查詢租戶資訊
3. **連線字串構建**：根據租戶設定（Host、Port、Database）構建 PostgreSQL 連線
4. **HttpContext 儲存**：將 `TenantInfo` 物件存入 `context.Items`

### 3. 連線設定階段（TenantConnectionInterceptor）

當 DbContext 開啟資料庫連線時：

```csharp
public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
{
    var tenant = _tenantService.GetCurrentTenant();

    // 執行 SET search_path，路由到對應 Schema
    connection.ExecuteNonQuery($"SET search_path TO {QuoteIdentifier(schema)}, public;");

    // 驗證 search_path 設定成功（雙重驗證）
    var currentPath = connection.ExecuteScalar("SHOW search_path;");
    if (!currentPath.Contains(schema))
        throw new InvalidOperationException("Security violation: search_path mismatch");
}
```

### 4. 查詢路由

所有 SQL 查詢自動路由到正確的 Schema：

```sql
-- 實際執行的 SQL（EF Core 自動轉換）
SET search_path TO tenant_dev_001, public;

-- 不含 Schema 前綴的查詢自動尋找 tenant_dev_001.knowledge_articles
SELECT * FROM knowledge_articles WHERE id = 123;
```

---

## 三層安全防護

系統實現 Defense-in-Depth 安全模型（ADR-005），防止租戶隔離失敗時的資料洩漏：

### 第 1 層：Trapdoor Schema（資料庫層）

```sql
-- 建立空的 jail Schema
CREATE SCHEMA jail;

-- 設定應用程式 Role 的預設 search_path
ALTER ROLE app_user SET search_path = '$user', jail;
```

**作用**：如果 `SET search_path` 執行失敗，查詢會命中空的 `jail` Schema，回傳 "Table not found" 錯誤，而不是洩漏其他租戶資料。

### 第 2 層：REVOKE 權限隔離（資料庫層）

```sql
-- 鎖定 public schema
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM PUBLIC;

-- 僅授予每個租戶對應 Schema 的權限
GRANT USAGE ON SCHEMA tenant_dev_001 TO app_user;
GRANT ALL ON ALL TABLES IN SCHEMA tenant_dev_001 TO app_user;
```

**作用**：即使應用程式程式碼忘記設定 `search_path`，資料庫層級也會阻止存取非授權的 Schema。

### 第 3 層：應用程式雙重驗證（應用層）

```csharp
private void SetSearchPath(DbConnection connection)
{
    var tenant = _tenantService.GetCurrentTenant();
    var schema = tenant.SchemaName;

    // 執行 SET search_path
    connection.ExecuteNonQuery($"SET search_path TO {QuoteIdentifier(schema)}, public;");

    // 驗證設定是否成功
    var currentPath = connection.ExecuteScalar("SHOW search_path;");
    if (!currentPath.Contains(schema, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException(
            $"Security violation: search_path mismatch. " +
            $"Expected '{schema}', got '{currentPath}'");
}
```

**作用**：應用程式在執行任何查詢前驗證 `search_path` 設定正確，如果驗證失敗立即拋出異常，中止查詢。

### 防護總結

| 攻擊向量 | 第 1 層 | 第 2 層 | 第 3 層 |
|--------|--------|--------|--------|
| search_path 未設定 | ✓ Jail Schema 返回 "Table not found" | ✓ REVOKE 拒絕存取 | ✓ 應用層驗證失敗前中止 |
| search_path 設定錯誤 | ✗ (查詢會命中錯誤 Schema) | ✓ REVOKE 拒絕存取 | ✓ 應用層驗證失敗前中止 |
| 應用層 Bug 忘記設定 | ✓ Jail Schema 返回 "Table not found" | ✓ REVOKE 拒絕存取 | ✗ (已偵測到 Bug) |

---

## 配置

### appsettings.json 結構

```json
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
      "StatementTimeout": "00:00:30",
      "WorkMem": "4MB"
    }
  ]
}
```

### 環境變數覆蓋

使用環境變數設定敏感資訊（生產環境推薦）：

```bash
# PostgreSQL 連線
export CONNECTIONSTRINGS__DEFAULTCONNECTION="Host=prod-db;Port=5432;..."

# 單個租戶配置
export TENANTS__0__TENANTID="prod_001"
export TENANTS__0__SCHEMNAME="tenant_prod_001"
```

### 租戶分級與資源限制

PostgreSQL Role 根據訂閱層級設定資源限制：

```sql
-- 免費版 Role
CREATE ROLE free_tenant_role;
ALTER ROLE free_tenant_role SET work_mem = '2MB';
ALTER ROLE free_tenant_role SET statement_timeout = '10s';

-- 專業版 Role
CREATE ROLE pro_tenant_role;
ALTER ROLE pro_tenant_role SET work_mem = '16MB';
ALTER ROLE pro_tenant_role SET statement_timeout = '60s';

-- 企業版 Role
CREATE ROLE enterprise_tenant_role;
ALTER ROLE enterprise_tenant_role SET work_mem = '32MB';
ALTER ROLE enterprise_tenant_role SET statement_timeout = '120s';
```

### 程式集成

```csharp
// Program.cs
var builder = WebApplication.CreateBuilder(args);

// 1. 註冊多租戶服務
builder.Services.AddMultiTenancy<AppDbContext>(options =>
{
    options.ConnectionStringTemplate = builder.Configuration
        .GetConnectionString("DefaultConnection")!;
    options.Tenants = builder.Configuration
        .GetSection("Tenants")
        .Get<List<TenantInfo>>() ?? [];
});

// 2. 其他服務
builder.Services.AddControllers();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// 3. 使用租戶中介軟體
app.UseMiddleware<TenantMiddleware>();
app.MapControllers();

app.Run();
```

---

## 測試

### 執行全部測試

```bash
dotnet test src/MultiTenancy.Tests/MultiTenancy.Tests.csproj
```

### 測試覆蓋範圍

| 測試類別 | 目的 | 框架 |
|---------|------|------|
| **TenantIsolationTests** | 驗證多個租戶資料隔離 | Testcontainers + xUnit |
| **SchemaRoutingTests** | 驗證 Schema 路由邏輯 | Testcontainers + xUnit |
| **TenantConnectionInterceptorTests** | 驗證連線攔截器 search_path 設定 | Unit Tests |
| **HttpTenantServiceTests** | 驗證 HTTP 租戶服務 | Unit Tests + NSubstitute |
| **TenantMiddlewareTests** | 驗證中介軟體租戶解析 | Unit Tests |
| **SecurityTests** | 驗證 Trapdoor Schema 防護 | Testcontainers + xUnit |

### 使用 Testcontainers 的優勢

Testcontainers 在測試執行時自動啟動隔離的 PostgreSQL 容器：

```csharp
public class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container =
        new PostgreSqlBuilder()
            .WithImage("postgres:16")
            .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        // 初始化測試資料
        await InitializeTestData();
    }

    public async Task DisposeAsync()
    {
        await _container.StopAsync();
    }
}

// 在測試中使用
public class TenantIsolationTests : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Tenant1_Cannot_See_Tenant2_Data()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        // ... 測試邏輯
    }
}
```

**好處**：
- 每次測試執行都有乾淨的資料庫環境
- 隔離的容器不會污染其他測試
- 容器自動清理，無需手動維護
- CI/CD 管線中無需預先設定資料庫

### 租戶隔離驗證範例

```csharp
[Fact]
public async Task Tenant1_Cannot_See_Tenant2_Data()
{
    // Tenant 1  建立連線
    await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
    await conn.OpenAsync();

    // 設定 search_path 到 tenant_dev_001
    await using var setPath = conn.CreateCommand();
    setPath.CommandText = "SET search_path TO tenant_dev_001, public;";
    await setPath.ExecuteNonQueryAsync();

    // 查詢 Tenant 1 的資料
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = "SELECT title FROM knowledge_articles ORDER BY title;";
    var titles = new List<string>();
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
        titles.Add(reader.GetString(0));

    // 驗證：Tenant 1 僅能看到其自己的資料
    titles.Should().HaveCount(2);
    titles.Should().AllSatisfy(t => t.Should().StartWith("Tenant 1"));
}
```

---

## 相關文件

### 設計文件

- **[設計規格](./docs/plans/2026-01-29-multi-tenant-postgresql-design.md)**
  - 完整架構決策記錄（ADR-001 ~ ADR-007）
  - Phase 路線圖（Phase 0 ~ Phase 3）
  - 風險評估與緩解措施
  - Azure 部署指南與成本估算
  - SQLite → PostgreSQL 遷移策略
  - GDPR / SOC 2 合規實作細節

### 核心概念

| 概念 | 說明 |
|------|------|
| **ADR-001** | Schema-per-tenant 隔離模型選擇與風險 |
| **ADR-005** | 三層 Defense-in-Depth 安全防護（Trapdoor Schema） |
| **PgBouncer** | Session Mode 連線池管理，支援 100+ Schema |
| **YARP Strangler** | 漸進式 NHibernate → EF Core 遷移策略 |

### 基礎設施

- **docker-compose.yml** - 本地開發環境（PostgreSQL 16 + PgBouncer）
- **infra/sql/** - 初始化腳本（Schema、Role、Security 配置）
- **infra/arm-templates/** - Azure 部署範本（共享實例 + VIP 實例）

---

## 常見問題

### Q：為什麼使用 Schema-per-tenant 而不是 Row-Level Security？

**A**：主要原因：
1. 連線池利用率：Schema-per-tenant 使用單一連線池，100+ 租戶不會導致連線爆炸
2. 遷移策略：與現有 SQLite 架構相容，遷移成本較低
3. 效能隔離：每個 Schema 獨立的索引和統計資訊，查詢效能不受其他租戶影響
4. GDPR 合規：單個 Schema 的刪除/匯出操作簡單明確

### Q：搜尋路徑失敗會發生什麼？

**A**：三層防護確保失敗時不會洩漏資料：
1. 查詢命中空的 `jail` Schema → 回傳 "Table not found" 錯誤
2. 資料庫層 REVOKE 拒絕存取非授權 Schema
3. 應用層驗證失敗 → 拋出 `InvalidOperationException`，中止查詢

### Q：如何新增新租戶？

**A**：
1. 在 PostgreSQL 建立新 Schema：`CREATE SCHEMA tenant_new_001;`
2. 執行初始化 SQL（建立表、索引、外鍵）
3. 在 `appsettings.json` 中新增租戶配置
4. 重啟應用程式或使用 API 熱更新租戶清單（如果實作）

### Q：生產環境如何部署？

**A**：
1. 使用 Azure Flexible Server（PostgreSQL 16）
2. 啟用 CMK（Customer Managed Keys）加密（VIP 租戶必須）
3. 配置 PgBouncer 作為連線池代理
4. 設定自動備份與 PITR（Point-in-Time Recovery）
5. 監控連線使用率、查詢效能、Schema 大小
6. 參考 `infra/arm-templates/` 中的 Azure Resource Manager 範本

---

## 授權

本專案為內部使用。詳見 LICENSE 檔案。

---

## 技術支持

如有問題或建議，請參考設計文件或聯絡開發團隊。
