# 多租戶 PostgreSQL 架構設計文件

> **版本**: 1.0
> **日期**: 2026-01-29
> **狀態**: 設計完成，待實作
> **交付目標**: 設計文件 + 架構圖 + C# EF Core 專案骨架 + PoC 專案（Docker Compose + ARM Template）+ 技術選型論述與風險評估

---

## 目錄

1. [專案概述](#1-專案概述)
2. [系統架構總覽](#2-系統架構總覽)
3. [架構決策記錄 (ADR)](#3-架構決策記錄-adr)
4. [Phase 路線圖](#4-phase-路線圖)
5. [Phase 0：sql-migration Toolkit 強化](#5-phase-0sql-migration-toolkit-強化)
6. [Phase 1：SQLite → PostgreSQL](#6-phase-1sqlite--postgresql)
7. [Phase 2：多租戶管理層](#7-phase-2多租戶管理層)
8. [Phase 3：拔除 depot-server](#8-phase-3拔除-depot-server)
9. [無痛升級與遷移機制](#9-無痛升級與遷移機制)
10. [安全性與合規](#10-安全性與合規)
11. [營運考量](#11-營運考量)
12. [風險評估](#12-風險評估)
13. [PoC 專案結構](#13-poc-專案結構)
14. [附錄](#14-附錄)

---

## 1. 專案概述

### 1.1 背景

現有系統架構：
- **backend**：混合 .NET Framework 4.8 (WebApi) + .NET 6 (WebApp/AdminApi)，透過 HTTP REST 呼叫 depot-server，另有 MongoDB 存儲 drafts/audit logs/notifications
- **depot-server**：.NET Framework 4.7.2，NHibernate 4.1.2 ORM，Spring.NET IoC，每個租戶一個 SQLite 檔案（`/depots/{tenantId}/db/km3.db3`）
- **租戶識別**：URL path `/depots/{depotId}/...`，Claims 中的 `ClaimTypes.System` / `CustomClaimType.DepotId`

### 1.2 目標

- 將 100+ 租戶從 SQLite 遷移至 PostgreSQL
- 建立多租戶管理層，支援免費/專業/企業/VIP 方案的資源隔離
- 最終移除 depot-server，由 backend 直接透過 EF Core 10 存取資料庫
- 滿足 GDPR、SOC 2 / ISO 27001 合規要求

### 1.3 約束條件

- 100+ 租戶，少數 VIP (~200GB)，多數 < 50GB
- 無跨租戶查詢需求，每個租戶完全獨立
- 遷移期間必須維持向後相容
- 最終目標為 .NET 10 + EF Core 10
- 部署於 Azure Flexible Server

---

## 2. 系統架構總覽

### 2.1 最終目標架構

```
┌─────────────────────────────────────────────────┐
│                   API Gateway                    │
│         (租戶識別 → 查詢 Tenant Registry)         │
└──────────────────────┬──────────────────────────┘
                       │
┌──────────────────────▼──────────────────────────┐
│              .NET 10 Web API                     │
│  ┌─────────────┐  ┌──────────────┐              │
│  │ Middleware   │→ │ ITenantService│              │
│  │ (解析租戶)   │  │ (查Registry) │              │
│  └─────────────┘  └──────┬───────┘              │
│                          │                       │
│  ┌───────────────────────▼───────────────────┐  │
│  │         TenantDbContext                    │  │
│  │  HasDefaultSchema("tenant_{id}")          │  │
│  │  或 動態切換 Connection String (VIP)       │  │
│  └───────────────────────┬───────────────────┘  │
└──────────────────────────┼──────────────────────┘
                           │
              ┌────────────┼────────────┐
              ▼                         ▼
    ┌──────────────────┐      ┌──────────────────┐
    │  Azure Flex Server│      │  Azure Flex Server│
    │  (共享實例)        │      │  (VIP 專屬實例)   │
    │  E4ds_v5          │      │  E4ds_v5          │
    │  PgBouncer ON     │      │  PgBouncer ON     │
    │                   │      │                   │
    │  ┌─────────────┐  │      │  獨立 Database    │
    │  │tenant_001   │  │      │  per VIP          │
    │  │tenant_002   │  │      │  (含 CMK 加密)    │
    │  │...          │  │      │                   │
    │  │free_001     │  │      │                   │
    │  │free_002     │  │      │                   │
    │  └─────────────┘  │      │                   │
    └──────────────────┘      └──────────────────┘
```

### 2.2 雙實例架構

| 實例 | 規格 | 用途 | 租戶類型 |
|------|------|------|---------|
| 共享實例 | E4ds_v5 (4 vCPU, 32GB RAM) | Schema-per-tenant，所有付費+免費租戶共用 | 免費、專業、企業 |
| VIP 專屬實例 | E4ds_v5 per VIP | 獨立 Database，獨立加密金鑰 | VIP (200GB+) |

**為何是兩實例而非三實例**（經 Gemini 交叉驗證）：
- Serverless 計算層在 80+ 租戶持續存取下不會暫停，成本反而高於固定 E4s
- 合併付費+免費到同一實例，透過 Role-based 資源控制實現優先權區分
- VIP 獨立實例是合規需求（CMK 加密只能 per-instance）

---

## 3. 架構決策記錄 (ADR)

### ADR-001：租戶隔離模型 — Schema-per-tenant

**狀態**：已採納
**決策**：所有非 VIP 租戶使用 Schema-per-tenant 隔離

**考慮的方案**：

| 方案 | 優點 | 缺點 | 結論 |
|------|------|------|------|
| DB-per-tenant | 與現有 SQLite 架構相似，改動小 | PgBouncer 建立 100+ pool（Round 3 驗證），連線數爆炸 | 否決 |
| Schema-per-tenant | 單一 Database/單一連線池，PgBouncer 不爆炸 | NHibernate 需用 SET search_path | **採納** |
| Row-Level Security | 單一 Schema，最簡單 | 需改所有 Entity 加 TenantId，變動太大 | 否決 |

**風險與緩解**：
- 風險：SET search_path 失敗會存取到錯誤租戶 → 緩解：Trapdoor Schema 防護（ADR-005）
- 風險：L2 Cache 跨租戶污染 → 緩解：禁用 L2 Cache（ADR-003）

### ADR-002：PgBouncer 模式選擇

**狀態**：已採納
**決策**：Phase 1-2 使用 Session Mode，Phase 3 可選擇切換至 Transaction Mode

**原因**：
- NHibernate 的 Schema 切換依賴 `SET search_path`，這是 session-level 設定
- Transaction Mode 下，每次 transaction 結束歸還連線時 search_path 會遺失
- EF Core 的 `HasDefaultSchema()` 產生帶 Schema 前綴的 SQL，不依賴 session state，可用 Transaction Mode
- 但 Session Mode 在 EF Core 階段也能正常運作，除非連線數超過 5000+，否則不必切換

### ADR-003：NHibernate L2 Cache 策略

**狀態**：已採納
**決策**：Phase 1-2 期間完全禁用 NHibernate Second-Level Cache

**原因**（Gemini Round 1 & 4 驗證）：
- 單一 SessionFactory 的 L2 Cache key 為 `[EntityName]#[Id]`，不含 Schema 資訊
- 租戶 A 的 `User#100` 會被租戶 B 讀取 → **跨租戶資料洩漏**
- NHibernate 4.1.2 沒有 `hibernate.multiTenancy` 設定（5.x 才有）
- 升級 NHibernate 至 5.x 風險過高，不在本次範圍

**配置**：
```xml
<property name="cache.use_second_level_cache">false</property>
<property name="cache.use_query_cache">false</property>
```

### ADR-004：.NET Framework → .NET 10 遷移策略

**狀態**：已採納
**決策**：使用 YARP Strangler Pattern 漸進遷移，不做 Big Bang 切換

**原因**（Gemini Round 2 估算）：
- 70+ Entity 從 NHibernate ClassMap → EF Core Fluent API 需 10-14 週
- 涉及 Lazy Loading → Eager/Explicit Loading 重寫
- Spring.NET IoC → .NET Core DI 需全面重構
- Sequence ID 策略差異需顯式配置

**做法**：
```
YARP Reverse Proxy
    ├─ /api/v2/* → 新 .NET 10 backend (EF Core)
    └─ /api/v1/* → 舊 depot-server (NHibernate)
```

### ADR-005：安全防護 — Trapdoor Schema

**狀態**：已採納
**決策**：新增 Defense-in-Depth 安全層，防止 search_path 設定失敗時的資料洩漏

**三層防護**：
1. **Trapdoor Default Schema**：`ALTER ROLE app_user SET search_path = '$user', jail;`
   - `jail` Schema 為空，查詢失敗時回傳 "Table not found" 而非錯誤租戶的資料
2. **Revoke Public**：`REVOKE ALL ON SCHEMA public FROM PUBLIC;`
3. **Application 雙重驗證**：Base Repository 在查詢前驗證 connection 的 search_path 與當前 TenantId 一致

### ADR-006：MongoDB 處理策略

**狀態**：已採納
**決策**：Phase 3 將 MongoDB 資料合併至 PostgreSQL JSONB

**原因**：
- MongoDB 存的是 drafts、audit logs、notifications — 文件型資料
- PostgreSQL JSONB 完全能勝任，EF Core 10 有優秀的 JSON 支援
- 合併後減少基礎設施複雜度，消除分散式交易問題
- 租戶資料可在同一個交易邊界內處理

### ADR-007：VIP 租戶獨立實例

**狀態**：已採納
**決策**：VIP 租戶（200GB+）部署在專屬 Azure Flexible Server 實例

**原因**：
- GDPR CMK（Customer Managed Keys）加密只能 per-instance，無法 per-schema
- 獨立備份/還原，不影響其他租戶
- 獨立 Autovacuum，維護操作不干擾共享實例
- Crypto-Shredding：刪除租戶時撤銷加密金鑰，備份資料即刻無法存取

---

## 4. Phase 路線圖

```
Phase 0                Phase 1                Phase 2                Phase 3
──────────────        ──────────────        ──────────────        ──────────────
Toolkit 強化           SQLite → PG           多租戶管理層           拔除 depot-server

• Pre-Flight Scan     • NHibernate           • Tenant Registry     • YARP 漸進遷移
• Hash-Sum 驗證         SQLiteDialect →      • 實例分流              逐 API 切到
• GDPR 審計紀錄         PostgreSQLDialect      (共享 + VIP)          .NET 10 EF Core
• Post-Load 優化      • Schema-per-tenant    • Role-based          • HasDefaultSchema()
• Transaction Wrap      (SET search_path)      資源控制             • MongoDB → PG JSONB
• Golden Master DDL   • PgBouncer Session    • pgaudit 審計        • 移除 depot-server
• 大小寫/Boolean/       Mode                 • 批量 Migration
  NULL 差異檢查       • L2 Cache 禁用          Runner
                      • Trapdoor Schema      • Autovacuum 調優
                      • MinPoolSize=0
```

---

## 5. Phase 0：sql-migration Toolkit 強化

> 詳細計畫請參考：`/sql-migration/docs/plans/2026-01-29-toolkit-enhancement-design.md`

### 5.1 新增檢查項目（Gemini 交叉驗證發現）

除了原本的 6 項增強外，需額外加入：

| 檢查項目 | 原因 | 嚴重度 |
|---------|------|--------|
| **大小寫敏感度掃描** | SQLite 不區分大小寫，PostgreSQL 嚴格區分。WHERE Name='admin' 在 PG 不會匹配 'Admin' | 嚴重 |
| **Boolean 型別審計** | SQLite 用 0/1，PostgreSQL 用 true/false。NHibernate mapping 可能假設 int | 高 |
| **NULL 排序差異標記** | SQLite NULLs 在 ASC 排序中在前，PostgreSQL 在後。影響分頁邏輯 | 中 |
| **字串截斷風險** | SQLite 允許 500 字元存入 VARCHAR(50)，PostgreSQL 會報錯 | 高 |

### 5.2 增強項目摘要

1. **Pre-Flight Scanner** — 遷移前掃描髒資料
2. **Hash-Sum 完整性驗證** — 遷移後資料正確性證明
3. **GDPR 審計紀錄** — 記錄所有靜默修改
4. **Post-Load 效能優化** — VACUUM ANALYZE + REINDEX
5. **Transaction Wrapper** — All-or-Nothing 遷移
6. **Golden Master DDL** — 取代有 bug 的 SchemaExport

---

## 6. Phase 1：SQLite → PostgreSQL

### 6.1 NHibernate 配置變更

**修改 `MultiTenantConnectionProvider`**：

```csharp
public class MultiTenantConnectionProvider : DriverConnectionProvider
{
    protected override string ConnectionString
    {
        get
        {
            // 回傳固定的 PostgreSQL 連線字串（不再有 {0} 替換）
            return base.ConnectionString;
        }
    }

    public override IDbConnection GetConnection()
    {
        var conn = base.GetConnection();
        var tenantId = MultiTenantContext.Current.Id ?? DefaultTenantId;

        // 安全性：驗證 tenantId 格式（防 SQL Injection）
        if (!Regex.IsMatch(tenantId, @"^[0-9a-zA-Z\.\-_]+$"))
            throw new SecurityException($"Invalid tenant ID: {tenantId}");

        try
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SET search_path TO tenant_{tenantId}, public;";
                cmd.ExecuteNonQuery();
            }
        }
        catch
        {
            conn.Dispose();
            throw;
        }

        return conn;
    }
}
```

**NHibernate 配置變更**：

```json
{
  "Hibernate": {
    "DbProvider": "Npgsql",
    "Properties": {
      "connection.provider": "GSS.Data.NHibernate.MultiTenantConnectionProvider, GSS.MultiTenancy.NHibernate",
      "dialect": "NHibernate.Dialect.PostgreSQL83Dialect",
      "connection.connection_string": "Host=shared-instance;Database=bizform;Username=app_user;Password=xxx;MinPoolSize=0;SslMode=Require",
      "cache.use_second_level_cache": "false",
      "cache.use_query_cache": "false"
    }
  }
}
```

**FluentNHibernate Mapping 變更**：
- 確認所有 ClassMap 不含 `Schema("...")` 定義
- 移除任何 SQLite-specific SQL（如 `||` 字串串接 → 改用 `concat()`）

### 6.2 PgBouncer 配置

```ini
[pgbouncer]
pool_mode = session
default_pool_size = 100
max_client_conn = 500
server_idle_timeout = 300
server_reset_query = DISCARD ALL
```

### 6.3 PostgreSQL 安全配置

```sql
-- Trapdoor Schema（防止 search_path 未設定時洩漏資料）
CREATE SCHEMA jail;
ALTER ROLE app_user SET search_path = '$user', jail;

-- 鎖定 public schema
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM PUBLIC;

-- 建立租戶 Schema 範例
CREATE SCHEMA tenant_001;
GRANT USAGE ON SCHEMA tenant_001 TO app_user;
GRANT ALL ON ALL TABLES IN SCHEMA tenant_001 TO app_user;
```

### 6.4 已知的 SQLite → PostgreSQL 行為差異

| 差異 | SQLite 行為 | PostgreSQL 行為 | 處理方式 |
|------|------------|----------------|---------|
| 大小寫 | `'admin'` 匹配 `'Admin'` | 嚴格區分大小寫 | 檢查所有 WHERE/JOIN 條件，必要時使用 `ILIKE` 或 `citext` |
| Boolean | 存為 0/1 (INTEGER) | 原生 boolean (true/false) | 檢查 NHibernate mapping 和 raw SQL |
| NULL 排序 | NULLs 在 ASC 排序最前 | NULLs 在 ASC 排序最後 | 分頁查詢加入 `NULLS FIRST` |
| 字串長度 | 無限制 | 受 VARCHAR(n) 限制 | Pre-Flight Scanner 掃描超長字串 |
| AUTOINCREMENT | INTEGER PRIMARY KEY AUTOINCREMENT | SERIAL / IDENTITY | NHibernate GeneratedBy.Native() 自動處理 |
| 日期格式 | 字串存儲 | timestamp 型別 | get_schema_pg.py 已處理轉換 |

---

## 7. Phase 2：多租戶管理層

### 7.1 Tenant Registry 資料結構

```sql
CREATE TABLE tenant_registry (
    tenant_id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_name        VARCHAR(255) NOT NULL,
    tier               VARCHAR(20) NOT NULL CHECK (tier IN ('free', 'professional', 'enterprise', 'vip')),
    host               VARCHAR(255) NOT NULL,
    port               INT DEFAULT 5432,
    database_name      VARCHAR(255) NOT NULL,
    schema_name        VARCHAR(255) NOT NULL,
    is_migrating       BOOLEAN DEFAULT false,
    migration_source   VARCHAR(500),
    connection_limit   INT DEFAULT 50,
    statement_timeout  INTERVAL DEFAULT '30s',
    work_mem           VARCHAR(20) DEFAULT '4MB',
    created_at         TIMESTAMPTZ DEFAULT now(),
    updated_at         TIMESTAMPTZ DEFAULT now()
);
```

### 7.2 Role-based 資源控制

```sql
-- 免費版 Role
CREATE ROLE free_tenant_role;
ALTER ROLE free_tenant_role SET work_mem = '2MB';
ALTER ROLE free_tenant_role SET statement_timeout = '10s';
ALTER ROLE free_tenant_role CONNECTION LIMIT 30;

-- 專業版 Role
CREATE ROLE pro_tenant_role;
ALTER ROLE pro_tenant_role SET work_mem = '16MB';
ALTER ROLE pro_tenant_role SET statement_timeout = '60s';
ALTER ROLE pro_tenant_role CONNECTION LIMIT 100;

-- 企業版 Role
CREATE ROLE enterprise_tenant_role;
ALTER ROLE enterprise_tenant_role SET work_mem = '32MB';
ALTER ROLE enterprise_tenant_role SET statement_timeout = '120s';
ALTER ROLE enterprise_tenant_role CONNECTION LIMIT 200;
```

### 7.3 批量 Migration Runner

```
設計原則：
- 每批 10 個 Schema 同時執行 ALTER TABLE
- 設定 lock_timeout = '5s'，busy 的 Schema 跳過稍後重試
- 避免雷群效應（Thundering Herd）拖垮共享實例
- 不在 Application_Start 觸發，使用獨立 CLI 工具
```

### 7.4 Autovacuum 調優

```
100 租戶 × 70+ 表 = 7,000+ 表

必須調整：
- autovacuum_max_workers = 6 (預設 3 不夠)
- autovacuum_naptime = 10s (預設 60s 太慢)
- autovacuum_vacuum_cost_limit = 400 (預設 200)
- 監控：pg_stat_user_tables.last_autovacuum 確認每張表被清理
```

---

## 8. Phase 3：拔除 depot-server

### 8.1 YARP Strangler Pattern

```
YARP Reverse Proxy
    │
    ├─ 已遷移的 API → .NET 10 backend (EF Core 10)
    │                   HasDefaultSchema("tenant_{id}")
    │                   可選切換至 PgBouncer Transaction Mode
    │
    └─ 未遷移的 API → 舊 depot-server (.NET Fw 4.7.2)
                       NHibernate + SET search_path
                       PgBouncer Session Mode
```

### 8.2 NHibernate → EF Core 遷移重點

| 項目 | NHibernate 4.1.2 | EF Core 10 | 處理方式 |
|------|-----------------|------------|---------|
| Mapping | FluentNHibernate ClassMap | IEntityTypeConfiguration | 逐 Entity 轉換 |
| Table 命名 | UPPER_SNAKE_CASE | PascalCase (預設) | UseSnakeCaseNamingConvention() + 大寫轉換 |
| ID 生成 | GeneratedBy.Native() → hibernate_sequence | ValueGeneratedOnAdd() → IDENTITY | 顯式配置 HasSequence() |
| Lazy Loading | Castle.DynamicProxy (同步) | Microsoft.EntityFrameworkCore.Proxies | 改為 Eager/Explicit Loading（async 相容） |
| Formula Columns | Formula("SQL subquery") | HasComputedColumnSql() 或 View Mapping | 逐案處理 |
| Components | Component mapping | ComplexProperty (EF Core 8+) | 注意 nullability 差異 |
| Collections | Set/Bag/List 區分 | List/HashSet | 注意 Bag 語意差異 |
| Unit of Work | ISession + Flush() | DbContext + SaveChanges() | 注意 lifecycle 差異 |
| DI | Spring.NET GetCurrentSession() | .NET Core DI Constructor Injection | 避免 Transient/Scoped 混用 |

### 8.3 專案骨架（MultiTenancy.Core Library）

```
src/
├── MultiTenancy.Core/               ← NuGet 套件（可移植）
│   ├── ITenantService.cs            租戶解析介面
│   ├── TenantInfo.cs                租戶資訊 DTO
│   ├── TenantDbContext.cs           動態 Schema DbContext
│   ├── TenantModelCacheKeyFactory.cs  Schema 模型快取隔離
│   ├── TenantMiddleware.cs          HTTP 請求級租戶解析
│   ├── TenantConnectionInterceptor.cs  連線攔截器
│   └── ServiceCollectionExtensions.cs  AddMultiTenancy() 擴充
│
├── MultiTenancy.Api/                ← PoC Demo API
│   ├── Program.cs
│   └── Controllers/
│
├── MultiTenancy.Migration/          ← Schema Migration CLI
│   └── MigrationRunner.cs           批量 Schema 遷移工具
│
└── MultiTenancy.Tests/              ← 測試專案
    ├── TenantIsolationTests.cs      租戶隔離驗證
    └── SchemaRoutingTests.cs        Schema 路由測試
```

---

## 9. 無痛升級與遷移機制

### 9.1 升級路徑

| 升級場景 | 來源 | 目標 | 遷移方式 |
|---------|------|------|---------|
| 免費 → 專業 | 共享實例 Schema | 共享實例 Schema | 只需更新 Tenant Registry 的 tier + Role |
| 專業 → VIP | 共享實例 Schema | VIP 專屬實例 | Logical Replication + 切換 |
| 免費 → VIP | 共享實例 Schema | VIP 專屬實例 | Logical Replication + 切換 |

### 9.2 遷移流程（專業 → VIP）

```
Phase 1: 背景同步（零影響）
  共享實例 tenant_042 ══ Logical Replication ══► VIP 實例

Phase 2: 追平延遲
  監控 Replication Lag → 0

Phase 3: 瞬間切換（1-2 秒）
  1. Tenant Registry: is_migrating = true → 503
  2. 停止來源寫入
  3. 更新 Tenant Registry: host/schema/tier
  4. is_migrating = false → 新請求路由到 VIP

Phase 4: 清理
  1. 停止 Logical Replication
  2. 保留來源 Schema 7 天（回滾保險）
  3. DROP SCHEMA tenant_042 CASCADE
```

### 9.3 Tenant Registry 快取策略

- 快取 TTL：30 秒
- 遷移切換最多延遲 30 秒生效
- 需要更即時：搭配 Redis Pub/Sub 主動清除快取

### 9.4 回滾機制

- 來源 Schema 保留 7 天未刪除
- Tenant Registry 改回來源連線資訊即可回切
- 整個回滾操作 1-2 秒

---

## 10. 安全性與合規

### 10.1 Defense-in-Depth（三層防護）

```
Layer 1: Trapdoor Schema
  ALTER ROLE app_user SET search_path = '$user', jail;
  → search_path 未設定時，查詢 crash 而非洩漏

Layer 2: Schema 權限隔離
  REVOKE ALL ON SCHEMA public FROM PUBLIC;
  GRANT USAGE ON SCHEMA tenant_xxx TO app_user;
  → 即使程式碼有 bug，資料庫層面也有防護

Layer 3: Application 雙重驗證
  Base Repository 在查詢前驗證：
  connection.search_path == expected_tenant_schema
  → 不匹配時拋出 SecurityException
```

### 10.2 GDPR 合規

| 要求 | 實作方式 |
|------|---------|
| 資料刪除權 | `DROP SCHEMA tenant_xxx CASCADE` |
| 資料可攜權 | `pg_dump -n tenant_xxx` 匯出 |
| 資料加密 | Azure TDE（共享實例）+ CMK（VIP 實例） |
| Crypto-Shredding | VIP 撤銷加密金鑰 → 備份即刻不可讀 |
| 遷移審計 | MigrationAudit 表記錄所有資料變更 |
| 備份殘留 | DR 恢復後自動重新執行 "Deleted Tenants" 清理腳本 |

### 10.3 SOC 2 審計

```sql
-- 啟用 pgaudit
CREATE EXTENSION pgaudit;

-- 記錄 DDL 和 Role 變更
ALTER SYSTEM SET pgaudit.log = 'ddl, role';

-- 連線標記（方便追蹤租戶）
-- 在 MultiTenantConnectionProvider 中設定：
SET application_name = 'Tenant:{tenantId};User:{userId}';
```

### 10.4 加密策略

| 租戶類型 | 加密方式 | 金鑰管理 |
|---------|---------|---------|
| 免費/專業/企業 | Azure TDE（平台管理金鑰） | Microsoft 管理 |
| VIP | CMK（客戶管理金鑰） | Azure Key Vault，客戶控制 |

**注意**：CMK 只能 per-instance，因此需要獨立加密金鑰的 VIP 租戶**必須**在專屬實例（ADR-007）。

---

## 11. 營運考量

### 11.1 監控與告警

| 監控項目 | 工具 | 閾值 |
|---------|------|------|
| 連線使用率 | Azure Monitor | > 80% 告警 |
| Replication Lag | pg_stat_replication | > 1 分鐘告警 |
| Autovacuum 執行頻率 | pg_stat_user_tables | > 24 小時未清理告警 |
| 查詢效能 | pg_stat_statements | P99 > 5 秒告警 |
| Schema 數量 | information_schema | > 500 Schema 評估拆分 |
| 儲存空間 | Azure Monitor | > 80% 告警 |

### 11.2 Disaster Recovery

**重要限制**：Schema-per-tenant 的 PITR（Point-in-Time Recovery）影響所有租戶。

```
單租戶恢復流程：
1. Azure PITR 恢復整個實例到臨時伺服器
2. pg_dump -n tenant_xxx 從臨時伺服器匯出該租戶
3. pg_restore 到生產環境
4. 刪除臨時伺服器

RTO：數小時（非分鐘）— 必須寫入 SLA
```

### 11.3 本地開發環境

```yaml
# docker-compose.yml
services:
  postgres:
    image: postgres:16
    environment:
      POSTGRES_DB: bizform
      POSTGRES_USER: app_user
    ports:
      - "5432:5432"
    volumes:
      - ./sql/golden_master_pg.sql:/docker-entrypoint-initdb.d/01-schema.sql
      - ./sql/init-dev-tenants.sql:/docker-entrypoint-initdb.d/02-tenants.sql

  pgbouncer:
    image: edoburu/pgbouncer
    environment:
      DATABASE_URL: postgres://app_user:password@postgres:5432/bizform
      POOL_MODE: session
    ports:
      - "6432:6432"
```

**開發用初始化腳本**（`init-dev-tenants.sql`）：
- 建立 3 個測試租戶 Schema（dev_tenant_1/2/3）
- 填入 seed data
- 不需要 100+ Schema，3 個足以驗證多租戶行為

### 11.4 Schema Migration 策略（避免雷群效應）

```
原則：
1. 不在 Application_Start 觸發遷移
2. 使用獨立 CLI 工具 (MultiTenancy.Migration)
3. 每批 10 個 Schema，lock_timeout = 5s
4. busy 的 Schema 跳過，稍後重試
5. 全部完成後才部署新版應用程式
```

---

## 12. 風險評估

### 12.1 技術風險

| 風險 | 可能性 | 影響 | 緩解措施 |
|------|--------|------|---------|
| SQLite 大小寫敏感度差異導致查詢失敗 | 高 | 嚴重 | Pre-Flight Scanner + ILIKE/citext 修正 |
| NHibernate L2 Cache 跨租戶污染 | 高 | 嚴重 | 禁用 L2 Cache（ADR-003） |
| search_path 設定失敗洩漏資料 | 中 | 嚴重 | Trapdoor Schema 三層防護（ADR-005） |
| 遷移後查詢效能下降 | 高 | 高 | Post-Load VACUUM ANALYZE + benchmark |
| 250K+ 表 Autovacuum 不足 | 中 | 高 | 調優 autovacuum 參數 |
| NHibernate → EF Core 遷移週期過長 | 高 | 高 | YARP 漸進遷移（ADR-004） |
| Sequence ID 衝突（Phase 3） | 中 | 高 | 顯式配置 HasSequence() |
| 連線池「中毒」（dirty connection） | 低 | 中 | PgBouncer server_reset_query = DISCARD ALL |
| Schema Migration 雷群效應 | 中 | 中 | 批量 Runner，lock_timeout = 5s |
| PITR 恢復粒度不足 | 低 | 中 | 寫入 SLA，建立單租戶恢復 SOP |

### 12.2 商業風險

| 風險 | 可能性 | 影響 | 緩解措施 |
|------|--------|------|---------|
| 遷移期間客戶資料遺失 | 低 | 嚴重 | Transaction Wrapper + Hash-Sum 驗證 |
| GDPR 合規違規 | 低 | 嚴重 | 審計紀錄 + Crypto-Shredding + DR 清理腳本 |
| 遷移耗時超出預期 | 中 | 高 | 分 Phase 交付，每個 Phase 獨立可用 |
| VIP 客戶效能不達標 | 低 | 高 | 專屬實例 + 獨立資源 |

---

## 13. PoC 專案結構

```
multiTenantPostgresql/
├── docs/
│   └── plans/
│       └── 2026-01-29-multi-tenant-postgresql-design.md  (本文件)
│
├── src/
│   ├── MultiTenancy.Core/           ← 核心 Library（未來 NuGet）
│   │   ├── MultiTenancy.Core.csproj
│   │   ├── ITenantService.cs
│   │   ├── TenantInfo.cs
│   │   ├── TenantDbContext.cs
│   │   ├── TenantModelCacheKeyFactory.cs
│   │   ├── TenantMiddleware.cs
│   │   ├── TenantConnectionInterceptor.cs
│   │   └── ServiceCollectionExtensions.cs
│   │
│   ├── MultiTenancy.Api/            ← PoC Demo Web API
│   │   ├── MultiTenancy.Api.csproj
│   │   ├── Program.cs
│   │   ├── appsettings.json
│   │   └── Controllers/
│   │       └── SampleController.cs
│   │
│   ├── MultiTenancy.Migration/      ← Schema Migration CLI
│   │   ├── MultiTenancy.Migration.csproj
│   │   └── MigrationRunner.cs
│   │
│   └── MultiTenancy.Tests/          ← 測試專案
│       ├── MultiTenancy.Tests.csproj
│       ├── TenantIsolationTests.cs
│       └── SchemaRoutingTests.cs
│
├── infra/
│   ├── arm-templates/
│   │   ├── shared-instance.json      ← 共享實例 ARM Template
│   │   ├── vip-instance.json         ← VIP 實例 ARM Template
│   │   └── parameters.json
│   │
│   └── sql/
│       ├── golden_master_pg.sql      ← 標準 Schema DDL
│       ├── golden_master_pg_fk.sql   ← 外鍵約束（分離）
│       ├── init-security.sql         ← Trapdoor + Role 設定
│       ├── init-dev-tenants.sql      ← 開發用測試租戶
│       └── post_load_optimize.sql    ← Post-Load SQL
│
├── docker-compose.yml                ← 本地開發環境
├── .gitignore
├── README.md
└── MultiTenancy.sln
```

---

## 14. 附錄

### 14.1 Gemini 交叉驗證摘要

共進行 5 輪交叉驗證，以下為各輪關鍵發現：

| 輪次 | 主題 | 關鍵發現 |
|------|------|---------|
| Round 1 | NHibernate DB-per-tenant 可行性 | L2 Cache 跨租戶污染、大小寫敏感度、Npgsql 連線池 per connection string |
| Round 2 | NHibernate → EF Core 遷移風險 | 10-14 週工作量、Lazy Loading async 不相容、Sequence ID 衝突 |
| Round 3 | Azure 成本與 PgBouncer 問題 | DB-per-tenant 造成 100+ pool 爆炸、改為 Schema-per-tenant、兩實例優於三實例 |
| Round 4 | NHibernate Schema-per-tenant 深潛 | 單一 SessionFactory + SET search_path、禁用 L2 Cache、不升級 NHibernate 5.x |
| Round 5 | 安全/合規/盲點 | Trapdoor Schema、GDPR 備份殘留、Autovacuum 風暴、PITR 粒度、CMK per-instance 限制 |

### 14.2 現有系統分析

**backend 關鍵檔案**：
- `GSS.Duck.WebApi/Startup.cs` — .NET Fw 4.8 OWIN 啟動
- `GSS.Duck.WebApp/Startup.cs` — .NET 6 ASP.NET Core 啟動
- `GSS.Depot.Client/DepotClient.cs` — HTTP REST depot 客戶端
- `GSS.Mongo/MultiTenantMongoDbFactory.cs` — MongoDB 多租戶隔離

**depot-server 關鍵檔案**：
- `Depot.Server/Middlewares/MultiTenantMiddleware.cs` — URL 租戶提取
- `GSS.MultiTenancy.NHibernate/MultiTenantConnectionProvider.cs` — 動態連線字串
- `GSS.MultiTenancy/Context/MultiTenantContext.cs` — AsyncLocal 租戶上下文
- `GSS.Vitals.KnowledgeBase.NHibernate/Mapping/` — 70+ FluentNHibernate 映射

### 14.3 Azure 成本估算（月）

| 項目 | 規格 | 預估月費 (USD) |
|------|------|---------------|
| 共享實例 | E4ds_v5 (4 vCPU, 32GB) | ~$290 |
| VIP 實例 (×N) | E4ds_v5 per VIP | ~$290 × N |
| 儲存空間 | ~1TB | ~$120 |
| **總計（含 2 VIP）** | | **~$990** |
