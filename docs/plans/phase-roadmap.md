# 多租戶 PostgreSQL 階段規劃書

> **Version**: 1.0
> **Date**: 2026-01-29
> **Status**: 規劃完成，Phase 0 已交付
> **專案類型**: 遷移專案（SQLite → PostgreSQL）+ 架構現代化（.NET Framework → .NET 10）

---

## 摘要

本文件為 100+ 租戶從 SQLite 遷移至 PostgreSQL 的專案管理規劃。專案分為四個階段，採用漸進式交付策略，每個階段均有獨立的交付價值與品質門檻。

**核心目標**：
1. 將現有 SQLite 資料庫遷移至 PostgreSQL（Schema-per-tenant 隔離模式）
2. 建立多租戶管理層，支援免費/專業/企業/VIP 方案的資源隔離
3. 從 .NET Framework 4.7.2 + NHibernate 遷移至 .NET 10 + EF Core 10
4. 滿足 GDPR、SOC 2 / ISO 27001 合規要求

**商業驅動力**：
- 降低營運成本（SQLite 維護複雜度高）
- 提升 VIP 租戶服務品質（專屬實例 + CMK 加密）
- 支援企業級合規要求（pgaudit、加密金鑰管理）
- 技術債務償還（移除 depot-server，統一技術棧至 .NET 10）

**專案規模**：
- 租戶數量：100+ （少數 VIP ~200GB，多數 < 50GB）
- 實體數量：70+ Entity (NHibernate ClassMap → EF Core Configuration)
- 預計工期：6-8 個月（分階段交付）
- 核心團隊：2-3 人（Backend + DevOps + DBA）

---

## 路線圖總覽

```
Timeline (估算)
───────────────────────────────────────────────────────────────────────►
  Phase 0        Phase 1         Phase 2          Phase 3
 (已完成)       (8-10週)        (6-8週)         (10-14週)
    │              │               │                │
    ▼              ▼               ▼                ▼
┌─────────┐   ┌──────────┐   ┌──────────┐   ┌──────────────┐
│ Toolkit │   │ SQLite → │   │ 多租戶    │   │ 拔除         │
│ 強化     │──▶│ PG 遷移  │──▶│ 管理層    │──▶│ depot-server │
│         │   │          │   │          │   │              │
│ PoC 骨架 │   │ NHibernate│   │ Registry │   │ YARP Strangler│
│         │   │ + PgBouncer│   │ + 監控    │   │ EF Core 10   │
└─────────┘   └──────────┘   └──────────┘   └──────────────┘
  2 週完成      生產遷移       生產強化         技術債務償還

依賴關係：
• Phase 0 → Phase 1：Golden Master DDL、Pre-Flight Scanner 必須先完成
• Phase 1 → Phase 2：至少 20% 租戶成功遷移至 PG 才能開始建立管理層
• Phase 2 → Phase 3：Tenant Registry 必須穩定運作才能開始 EF Core 遷移
• Phase 3 為獨立模組，可與 Phase 2 部分並行（但不建議）

關鍵里程碑：
M0：sql-migration Toolkit v2.0 發布 (✓ 已達成)
M1：首批 10 租戶遷移至 PG 生產環境
M2：Tenant Registry 投入生產，支援自動路由
M3：首個 API 模組透過 YARP 切換至 EF Core
M4：depot-server 完全下線，MongoDB 資料合併至 PG
```

---

## Phase 0：sql-migration Toolkit 強化

### 目標

建立穩健的資料遷移工具鏈，確保 SQLite → PostgreSQL 遷移的資料完整性、合規性與效能。此階段已完成，作為後續階段的前置依賴。

### 前置條件

- ✅ 現有 `sql-migration` Toolkit 基礎版本（Python）
- ✅ 現有 SQLite 資料庫樣本（km3.db3）
- ✅ 現有 NHibernate ClassMap 定義（70+ Entity）
- ✅ PostgreSQL 16 測試環境

### 交付項目

| ID | 交付項目 | 描述 | 驗收標準 |
|----|---------|------|---------|
| D0.1 | Pre-Flight Scanner | 遷移前髒資料掃描工具 | 能檢測出 Schema 不一致、超長字串、非法字元、NULL 約束違反等 10+ 種問題 |
| D0.2 | Hash-Sum 驗證模組 | 遷移前後資料完整性證明 | 每筆紀錄計算 SHA-256，遷移後比對成功率 > 99.9% |
| D0.3 | GDPR 審計紀錄 | 所有靜默修改（大小寫、Boolean、NULL）記錄至 MigrationAudit 表 | 能追蹤每筆資料的修改歷程，支援稽核查詢 |
| D0.4 | Post-Load 優化腳本 | VACUUM ANALYZE + REINDEX + 統計資訊更新 | 遷移後查詢計畫自動選擇正確索引，P95 延遲 < 100ms |
| D0.5 | Transaction Wrapper | All-or-Nothing 遷移保證 | 遷移失敗時完整回滾，不留半成品資料 |
| D0.6 | Golden Master DDL | 標準化 PostgreSQL Schema DDL | 取代 NHibernate SchemaExport，支援 UPPER_SNAKE_CASE、SERIAL、約束延遲 |
| D0.7 | SQLite 方言差異檢查 | 大小寫、Boolean、NULL 排序、字串長度檢查 | Pre-Flight 報告中明確標示所有需手動處理的差異 |
| D0.8 | PoC 專案骨架 | MultiTenancy.Core + Api + Migration + Tests | 可在本地 Docker 環境執行，通過基本租戶隔離測試 |

### 任務分解

| ID | 任務 | 依賴 | 優先級 | 估時 |
|----|------|------|--------|------|
| T0.1 | 分析現有 SQLite Schema 與 PG 差異 | - | P0 | 2 天 |
| T0.2 | 實作 Pre-Flight Scanner（大小寫、Boolean、NULL） | T0.1 | P0 | 3 天 |
| T0.3 | 實作 Hash-Sum 計算與驗證邏輯 | - | P0 | 2 天 |
| T0.4 | 實作 GDPR 審計紀錄（MigrationAudit 表） | - | P1 | 2 天 |
| T0.5 | 撰寫 Post-Load 優化腳本（VACUUM/REINDEX） | - | P1 | 1 天 |
| T0.6 | 實作 Transaction Wrapper（Python psycopg2） | - | P0 | 2 天 |
| T0.7 | 產生 Golden Master DDL（從 NHibernate mapping） | T0.1 | P0 | 3 天 |
| T0.8 | 建立 MultiTenancy.Core Library 專案骨架 | - | P0 | 2 天 |
| T0.9 | 建立 Docker Compose 本地環境（PG 16 + PgBouncer） | - | P0 | 1 天 |
| T0.10 | 撰寫整合測試（租戶隔離、Schema 路由） | T0.8 | P1 | 2 天 |

### 里程碑

| 里程碑 | 達成條件 | Phase Gate |
|--------|---------|-----------|
| M0.1 | Pre-Flight Scanner 能掃描出已知的 10 個 SQLite 資料集問題 | 手動執行掃描，報告準確率 100% |
| M0.2 | Hash-Sum 驗證在測試資料集上成功率 100% | 遷移 3 個測試租戶，比對結果一致 |
| M0.3 | PoC 專案在本地 Docker 環境通過所有測試 | `dotnet test` 全數通過（租戶隔離、Schema 路由） |
| **M0（Phase Gate）** | **sql-migration Toolkit v2.0 發布** | **通過內部 code review、文件齊全、可交付 Phase 1 使用** |

### 風險與緩解

| 風險 | 可能性 | 影響 | 緩解措施 |
|------|--------|------|---------|
| SQLite 隱藏的方言差異未被掃描工具發現 | 中 | 高 | 在 3 個真實租戶資料集上驗證掃描工具，建立回歸測試集 |
| Hash-Sum 計算效能過低（大租戶需數小時） | 高 | 中 | 實作批次處理（每 10,000 筆 commit 一次），可選擇關鍵表抽樣驗證 |
| NHibernate ClassMap → PostgreSQL DDL 轉換有遺漏 | 中 | 高 | 與 DBA 交叉驗證 Golden Master DDL，手動檢查 10 個核心 Entity |
| Docker 環境與 Azure 生產環境行為不一致 | 低 | 中 | 在 Azure Dev/Test 環境重新驗證，確認 PgBouncer 版本一致 |

---

## Phase 1：SQLite → PostgreSQL

### 目標

將現有 depot-server 的資料庫後端從 SQLite 切換至 PostgreSQL，採用 Schema-per-tenant 隔離模式，同時保持 NHibernate ORM 不變，最小化程式碼改動。此階段為生產遷移的關鍵里程碑。

### 前置條件

- ✅ Phase 0 完成（Toolkit 強化完成）
- ✅ Azure Flexible Server（共享實例 + VIP 實例）已部署
- ✅ PgBouncer 配置完成（Session Mode）
- ✅ Golden Master DDL 已驗證
- ✅ Pre-Flight Scanner 報告已產生並評估

### 交付項目

| ID | 交付項目 | 描述 | 驗收標準 |
|----|---------|------|---------|
| D1.1 | NHibernate 配置遷移 | `hibernate.cfg.xml` 從 SQLiteDialect 切換至 PostgreSQL83Dialect | 連線測試通過，能正確建立 SessionFactory |
| D1.2 | MultiTenantConnectionProvider 改寫 | 動態 `SET search_path` 取代動態 connection string | 租戶隔離測試通過，無跨租戶資料洩漏 |
| D1.3 | L2 Cache 禁用配置 | 確保 NHibernate Second-Level Cache 完全關閉 | 配置檔案檢查通過，併發測試無快取污染 |
| D1.4 | Trapdoor Schema 安全層 | 建立 `jail` schema、設定 Role default search_path | 故意不設定 search_path 時查詢失敗而非洩漏資料 |
| D1.5 | 批次遷移工具（CLI） | 支援一次遷移 1-N 個租戶，含 Pre-Flight + 遷移 + Hash-Sum 驗證 | 能在命令列執行完整遷移流程，產生驗證報告 |
| D1.6 | 生產環境試點遷移 | 首批 10 個租戶遷移至 PG 生產環境 | 10 個租戶正常運作 > 7 天，無資料錯誤投訴 |
| D1.7 | Rollback SOP | 租戶回滾至 SQLite 的標準作業程序 | 演練回滾流程，RTO < 5 分鐘 |
| D1.8 | 監控 Dashboard | 遷移進度、錯誤率、查詢效能監控 | Azure Monitor 儀表板建立，告警規則生效 |

### 任務分解

| ID | 任務 | 依賴 | 優先級 | 估時 |
|----|------|------|--------|------|
| T1.1 | 建立共享實例 PostgreSQL 環境（Azure Flex Server） | - | P0 | 3 天 |
| T1.2 | 配置 PgBouncer（Session Mode，連線池參數調優） | T1.1 | P0 | 2 天 |
| T1.3 | 修改 `hibernate.cfg.xml`（Dialect、Connection String、禁用 L2 Cache） | - | P0 | 1 天 |
| T1.4 | 改寫 `MultiTenantConnectionProvider.GetConnection()` | T1.3 | P0 | 3 天 |
| T1.5 | 建立 Trapdoor Schema 與 Role 配置腳本 | T1.1 | P0 | 1 天 |
| T1.6 | 驗證 FluentNHibernate Mapping（移除 SQLite 特定 SQL） | T1.4 | P1 | 3 天 |
| T1.7 | 建立批次遷移 CLI 工具（整合 Phase 0 Toolkit） | Phase 0 完成 | P0 | 5 天 |
| T1.8 | 內部測試環境遷移 3 個租戶並驗證 | T1.4, T1.7 | P0 | 3 天 |
| T1.9 | 生產環境遷移首批 10 個租戶（小型租戶） | T1.8 | P0 | 5 天 |
| T1.10 | 建立監控 Dashboard（Azure Monitor + pgBadger） | T1.1 | P1 | 2 天 |
| T1.11 | 撰寫 Rollback SOP 並演練 | T1.9 | P1 | 2 天 |
| T1.12 | 批次遷移剩餘 90+ 租戶（分 10 批，每批 10 個） | T1.9 | P0 | 15 天 |

### 里程碑

| 里程碑 | 達成條件 | Phase Gate |
|--------|---------|-----------|
| M1.1 | 測試環境完整遷移並通過 QA 測試 | 3 個測試租戶運作 > 3 天無錯誤 |
| M1.2 | 首批 10 租戶生產遷移成功 | 運作 > 7 天，Hash-Sum 驗證 100% 通過 |
| M1.3 | Rollback 流程演練通過 | 實際回滾 1 個租戶並重新遷移成功 |
| M1.4 | 50% 租戶遷移完成 | 至少 50 個租戶在 PG 上穩定運作 |
| **M1（Phase Gate）** | **100% 租戶遷移完成** | **所有租戶在 PG 上運作 > 14 天，錯誤率 < 0.1%** |

### 風險與緩解

| 風險 | 可能性 | 影響 | 緩解措施 |
|------|--------|------|---------|
| NHibernate Lazy Loading 在 PG 上觸發大量 N+1 查詢 | 高 | 高 | Pre-Flight 掃描 lazy property 使用，必要時改為 Eager Loading |
| search_path 設定失敗導致資料洩漏 | 中 | 嚴重 | Trapdoor Schema（ADR-005），Base Repository 雙重驗證 |
| 大小寫敏感度導致 WHERE 條件失效 | 高 | 高 | Pre-Flight Scanner 標記，手動改為 ILIKE 或 citext |
| 遷移期間連線池耗盡（100+ Schema 同時存取） | 中 | 高 | PgBouncer `default_pool_size=100`、`max_client_conn=500` |
| Autovacuum 來不及處理遷移後的表 | 中 | 中 | Post-Load 強制 VACUUM ANALYZE，調優 autovacuum_naptime |
| 客戶發現查詢效能下降 | 高 | 高 | Benchmark 現有 SQLite 查詢時間，PG 上達到同等或更好效能 |
| 遷移工具 bug 導致資料遺失 | 低 | 嚴重 | Transaction Wrapper、Hash-Sum 驗證、SQLite 保留 30 天 |

---

## Phase 2：多租戶管理層

### 目標

建立租戶註冊中心（Tenant Registry）與資源管理機制，支援免費/專業/企業/VIP 方案的動態路由、資源隔離與自動升降級。此階段為 SaaS 營運的基礎設施強化。

### 前置條件

- ✅ Phase 1 完成（至少 50% 租戶已遷移至 PG）
- ✅ 共享實例穩定運作 > 14 天
- ✅ VIP 專屬實例已部署（至少 1 個）
- ✅ 監控體系已建立

### 交付項目

| ID | 交付項目 | 描述 | 驗收標準 |
|----|---------|------|---------|
| D2.1 | Tenant Registry 資料庫 Schema | 租戶元資料表（tier、host、schema、連線參數） | 支援 CRUD 操作，含索引與約束 |
| D2.2 | ITenantService 介面與實作 | 租戶解析服務，支援快取（TTL 30 秒） | 查詢延遲 < 10ms（快取命中率 > 95%） |
| D2.3 | 實例路由邏輯 | 根據 tier 自動路由至共享或 VIP 實例 | VIP 租戶請求正確路由至專屬實例 |
| D2.4 | Role-based 資源控制 | 免費/專業/企業 Role 的 work_mem、statement_timeout 限制 | 免費版查詢 10 秒超時，專業版 60 秒超時 |
| D2.5 | pgaudit 審計配置 | DDL、Role 變更審計，連線標記 application_name | 審計日誌可追蹤到具體租戶與使用者 |
| D2.6 | 批量 Schema Migration Runner | 支援 100+ Schema 批次 ALTER TABLE，含 lock_timeout 防護 | 能在維護視窗內完成 100 Schema 的 DDL 變更 |
| D2.7 | Autovacuum 調優配置 | autovacuum_max_workers=6、naptime=10s | pg_stat_user_tables 顯示所有表在 24 小時內被清理 |
| D2.8 | 租戶升降級 SOP | 專業 → VIP、免費 → 專業的標準作業程序 | 演練升級流程，RTO < 5 分鐘 |

### 任務分解

| ID | 任務 | 依賴 | 優先級 | 估時 |
|----|------|------|--------|------|
| T2.1 | 設計 Tenant Registry Schema（ER 圖、DDL） | - | P0 | 2 天 |
| T2.2 | 實作 TenantService（查詢、快取、TTL） | T2.1 | P0 | 3 天 |
| T2.3 | 建立 VIP 專屬實例（Azure Flex Server + CMK） | - | P0 | 3 天 |
| T2.4 | 實作實例路由邏輯（共享/VIP 切換） | T2.2, T2.3 | P0 | 3 天 |
| T2.5 | 建立 Role-based 資源控制腳本 | - | P1 | 2 天 |
| T2.6 | 配置 pgaudit 與 application_name 標記 | - | P1 | 1 天 |
| T2.7 | 實作批量 Migration Runner（lock_timeout、重試） | - | P0 | 5 天 |
| T2.8 | 調優 Autovacuum 參數並監控 | - | P1 | 2 天 |
| T2.9 | 實作租戶升級工具（Logical Replication 封裝） | T2.4 | P0 | 5 天 |
| T2.10 | 測試環境演練租戶升降級 | T2.9 | P0 | 3 天 |
| T2.11 | 生產環境遷移首個 VIP 租戶 | T2.10 | P0 | 3 天 |

### 里程碑

| 里程碑 | 達成條件 | Phase Gate |
|--------|---------|-----------|
| M2.1 | Tenant Registry 投入生產，100% 租戶資訊正確 | 手動驗證 10 個租戶的路由正確性 |
| M2.2 | 首個 VIP 租戶成功遷移至專屬實例 | 運作 > 7 天，效能滿足 SLA |
| M2.3 | Role-based 資源控制生效 | 免費版查詢確實在 10 秒超時 |
| M2.4 | pgaudit 審計日誌可追溯 | 能查詢到特定租戶的 DDL 變更歷史 |
| **M2（Phase Gate）** | **管理層穩定運作 > 30 天** | **3 個 VIP 租戶、100+ 共享租戶正常運作，自動升級流程演練成功** |

### 風險與緩解

| 風險 | 可能性 | 影響 | 緩解措施 |
|------|--------|------|---------|
| Tenant Registry 快取不一致導致路由錯誤 | 中 | 高 | 快取 TTL 30 秒 + Redis Pub/Sub 主動清除 |
| VIP 遷移期間 Replication Lag 過高 | 中 | 中 | 監控 pg_stat_replication，Lag > 1 分鐘告警 |
| Logical Replication 失敗導致資料不一致 | 低 | 嚴重 | 遷移前完整備份、Hash-Sum 驗證、回滾 SOP |
| 批量 Migration Runner 造成鎖死（雷群效應） | 中 | 高 | lock_timeout=5s、分批 10 個 Schema、busy 跳過重試 |
| Autovacuum 參數過激導致 I/O 飽和 | 低 | 中 | 漸進式調整，監控 pg_stat_bgwriter.checkpoint_write_time |
| 免費版資源限制影響使用者體驗 | 中 | 中 | 設定合理閾值（10 秒超時非 5 秒），提供升級提示 |

---

## Phase 3：拔除 depot-server

### 目標

將 depot-server 的所有功能遷移至新的 .NET 10 backend，採用 EF Core 10 ORM 取代 NHibernate，最終移除 depot-server 並合併 MongoDB 資料至 PostgreSQL JSONB。此階段為技術債務償還的最終階段。

### 前置條件

- ✅ Phase 2 完成（Tenant Registry 穩定運作）
- ✅ YARP Reverse Proxy 部署完成
- ✅ .NET 10 runtime 環境準備
- ✅ EF Core 10 專案骨架建立（MultiTenancy.Core）
- ✅ DBA 評估 NHibernate mapping → EF Core 的複雜度

### 交付項目

| ID | 交付項目 | 描述 | 驗收標準 |
|----|---------|------|---------|
| D3.1 | YARP Strangler Pattern 架構 | 路由規則：新 API → .NET 10，舊 API → depot-server | 能在執行期動態切換路由，不影響現有服務 |
| D3.2 | EF Core 10 Entity Configuration | 70+ Entity 從 NHibernate ClassMap 轉換為 IEntityTypeConfiguration | 所有 Entity 能正確對應至 PG Schema，支援 UPPER_SNAKE_CASE |
| D3.3 | HasDefaultSchema() 實作 | TenantDbContext 支援動態 Schema 切換（不依賴 search_path） | 生成的 SQL 包含 Schema 前綴（如 `tenant_001.USERS`） |
| D3.4 | Lazy Loading → Eager/Explicit Loading 遷移 | 識別並改寫所有 NHibernate lazy property | 無 N+1 查詢問題，效能測試通過 |
| D3.5 | Sequence ID 策略遷移 | 從 hibernate_sequence 遷移至 PostgreSQL IDENTITY | 無 ID 衝突，新舊資料相容 |
| D3.6 | MongoDB → PostgreSQL JSONB 遷移 | drafts、audit_logs、notifications 合併至 PG | 查詢效能滿足 SLA，支援 JSON 索引 |
| D3.7 | API 模組漸進遷移（至少 5 個 API） | 逐一將 depot-server API 遷移至 .NET 10 | 每個 API 遷移後功能測試通過，效能不下降 |
| D3.8 | depot-server 下線 | 移除 depot-server 程式碼與部署 | 所有 API 流量由 .NET 10 backend 處理 |

### 任務分解

| ID | 任務 | 依賴 | 優先級 | 估時 |
|----|------|------|--------|------|
| T3.1 | 部署 YARP Reverse Proxy（路由配置） | - | P0 | 3 天 |
| T3.2 | 建立 .NET 10 專案（Controllers、Services、DI） | - | P0 | 5 天 |
| T3.3 | 轉換首批 10 個 Entity（NHibernate → EF Core） | - | P0 | 10 天 |
| T3.4 | 實作 TenantDbContext.HasDefaultSchema() | T3.3 | P0 | 3 天 |
| T3.5 | 實作 Sequence ID 策略配置 | T3.4 | P1 | 2 天 |
| T3.6 | 改寫 Lazy Loading 為 Eager Loading（前 10 個 Entity） | T3.3 | P0 | 5 天 |
| T3.7 | 遷移首個 API 模組至 .NET 10（如 User API） | T3.4, T3.6 | P0 | 5 天 |
| T3.8 | 功能測試與效能測試（首個 API） | T3.7 | P0 | 3 天 |
| T3.9 | YARP 路由切換首個 API 至 .NET 10 | T3.8 | P0 | 1 天 |
| T3.10 | 轉換剩餘 60 個 Entity（分 6 批，每批 10 個） | T3.3 | P0 | 30 天 |
| T3.11 | 遷移剩餘 API 模組（預估 5-10 個模組） | T3.9, T3.10 | P0 | 20 天 |
| T3.12 | MongoDB 資料遷移至 PostgreSQL JSONB | - | P1 | 10 天 |
| T3.13 | 整合測試（E2E、負載測試） | T3.11 | P0 | 5 天 |
| T3.14 | 移除 depot-server 部署與程式碼 | T3.13 | P0 | 2 天 |

### 里程碑

| 里程碑 | 達成條件 | Phase Gate |
|--------|---------|-----------|
| M3.1 | 首個 API 透過 YARP 切換至 .NET 10 | 生產流量正確路由，功能正常 > 7 天 |
| M3.2 | 50% Entity 轉換完成 | 35+ Entity 在 EF Core 上通過測試 |
| M3.3 | 50% API 模組遷移完成 | depot-server 流量下降至 50% |
| M3.4 | MongoDB 資料完整遷移至 PG | MongoDB 下線，所有查詢由 PG JSONB 處理 |
| **M3（Phase Gate）** | **depot-server 完全下線** | **100% API 由 .NET 10 處理，depot-server 程式碼歸檔，運作 > 30 天無重大問題** |

### 風險與緩解

| 風險 | 可能性 | 影響 | 緩解措施 |
|------|--------|------|---------|
| NHibernate → EF Core 遷移週期超出預期 | 高 | 高 | 漸進式遷移（YARP），不要求一次性完成 |
| Lazy Loading → Eager Loading 改寫引入 N+1 查詢 | 高 | 高 | 效能測試每個 API，使用 MiniProfiler 檢測 |
| Sequence ID 衝突導致主鍵重複 | 中 | 嚴重 | 顯式配置 HasSequence()，遷移前備份所有序列當前值 |
| YARP 路由配置錯誤導致請求失敗 | 中 | 高 | 金絲雀發布（5% → 50% → 100%），監控錯誤率 |
| EF Core DbContext lifecycle 與 NHibernate ISession 語意差異 | 高 | 中 | 明確定義 Scoped lifetime，避免跨請求共享 |
| MongoDB → PG JSONB 查詢效能下降 | 中 | 中 | 建立 GIN 索引於 JSONB 欄位，Benchmark 關鍵查詢 |
| depot-server 下線後發現遺漏功能 | 中 | 高 | 保留 depot-server 程式碼 90 天，可快速回滾 |

---

## 跨階段依賴矩陣

| 依賴項目 | Phase 0 | Phase 1 | Phase 2 | Phase 3 |
|---------|---------|---------|---------|---------|
| **Golden Master DDL** | 產出 | 消費 | - | - |
| **Pre-Flight Scanner** | 產出 | 消費 | - | - |
| **Hash-Sum 驗證** | 產出 | 消費 | - | - |
| **PoC 專案骨架** | 產出 | - | - | 消費 |
| **PG 共享實例** | - | 產出 | 消費 | 消費 |
| **Tenant Registry** | - | - | 產出 | 消費 |
| **VIP 專屬實例** | - | - | 產出 | 消費 |
| **批量 Migration Runner** | - | - | 產出 | 消費（Schema DDL 遷移） |
| **YARP Strangler Pattern** | - | - | - | 產出 |
| **EF Core Entity Configuration** | - | - | - | 產出 |

**關鍵阻塞依賴**：
- Phase 1 **無法開始** 直到 Phase 0 完成（Golden Master DDL、Pre-Flight Scanner 為硬性依賴）
- Phase 2 **建議等待** Phase 1 達到 50% 遷移（確保 PG 環境穩定）
- Phase 3 **必須等待** Phase 2 完成（Tenant Registry 為路由基礎）

**可並行工作**：
- Phase 1 遷移租戶 **期間**，Phase 2 的 Tenant Registry Schema 設計可並行進行
- Phase 2 VIP 實例建立 **不需等待** Phase 1 完全結束
- Phase 3 的 EF Core Entity 轉換 **可在** Phase 2 期間開始（前 10 個 Entity）

---

## 品質門檻 (Quality Gates)

### Phase 0 → Phase 1 放行條件

- [ ] Pre-Flight Scanner 能檢測出已知的 10+ 種 SQLite 髒資料問題
- [ ] Hash-Sum 驗證在 3 個測試租戶上成功率 100%
- [ ] Golden Master DDL 經 DBA 驗證，無遺漏約束或索引
- [ ] PoC 專案在 Docker 環境通過所有自動化測試
- [ ] Transaction Wrapper 能在遷移失敗時正確回滾
- [ ] GDPR 審計紀錄能追蹤每筆資料的修改歷程
- [ ] sql-migration Toolkit v2.0 文件齊全（README、API 文件、範例）

### Phase 1 → Phase 2 放行條件

- [ ] 至少 50% 租戶（50+）已遷移至 PostgreSQL
- [ ] 遷移後租戶穩定運作 > 14 天，錯誤率 < 0.1%
- [ ] Hash-Sum 驗證所有遷移租戶通過率 > 99.9%
- [ ] 無資料洩漏事件（Trapdoor Schema 驗證通過）
- [ ] L2 Cache 確認已禁用（無跨租戶快取污染）
- [ ] 查詢效能滿足 SLA（P95 < 100ms，與 SQLite 持平或更好）
- [ ] Rollback SOP 演練成功（實際回滾 1 個租戶 < 5 分鐘）
- [ ] 監控 Dashboard 運作正常，告警規則有效

### Phase 2 → Phase 3 放行條件

- [ ] Tenant Registry 投入生產，100% 租戶資訊正確
- [ ] 至少 3 個 VIP 租戶成功遷移至專屬實例
- [ ] VIP 租戶穩定運作 > 30 天，滿足 SLA
- [ ] Role-based 資源控制生效（免費/專業/企業限制正確）
- [ ] pgaudit 審計日誌可追溯到具體租戶與使用者
- [ ] 租戶升降級 SOP 演練成功（RTO < 5 分鐘）
- [ ] Autovacuum 監控顯示所有表在 24 小時內被清理
- [ ] 批量 Migration Runner 能在維護視窗內完成 100 Schema DDL 變更

### Phase 3 完成條件

- [ ] 100% API 模組遷移至 .NET 10 + EF Core 10
- [ ] depot-server 完全下線，程式碼歸檔
- [ ] MongoDB 資料完整遷移至 PostgreSQL JSONB
- [ ] 所有功能測試通過（E2E、整合測試）
- [ ] 效能測試通過（P95 延遲與 Phase 1 持平或更好）
- [ ] 負載測試通過（峰值流量 3 倍測試）
- [ ] 無 Lazy Loading N+1 查詢問題
- [ ] 生產環境穩定運作 > 30 天，無重大問題
- [ ] SOC 2 / ISO 27001 合規檢查通過

---

## 附錄

### A. 術語表 (Glossary)

| 術語 | 定義 |
|------|------|
| **Schema-per-tenant** | 每個租戶在同一 Database 中擁有獨立 Schema，透過 `SET search_path` 或 `HasDefaultSchema()` 隔離 |
| **Trapdoor Schema** | 安全防護機制，當 search_path 未正確設定時查詢失敗而非洩漏其他租戶資料 |
| **Golden Master DDL** | 標準化的 PostgreSQL Schema DDL，作為所有租戶 Schema 的建立範本 |
| **Hash-Sum 驗證** | 遷移前後對每筆紀錄計算 SHA-256，確保資料完整性 |
| **L2 Cache** | NHibernate Second-Level Cache，在 SessionFactory 層級快取 Entity，可能造成跨租戶污染 |
| **PgBouncer Session Mode** | 連線池模式，保持 session-level 設定（如 search_path），適用於 NHibernate |
| **YARP Strangler Pattern** | 使用反向代理逐步將舊服務流量切換至新服務的遷移策略 |
| **CMK** | Customer Managed Keys，客戶管理的加密金鑰，用於滿足 GDPR 合規要求 |
| **Logical Replication** | PostgreSQL 邏輯複製，用於無停機遷移資料至新實例 |

### B. 參考文件

| 文件 | 路徑 | 用途 |
|------|------|------|
| 架構設計文件 | `/docs/plans/2026-01-29-multi-tenant-postgresql-design.md` | 技術架構與 ADR |
| Toolkit 強化計畫 | `/sql-migration/docs/plans/2026-01-29-toolkit-enhancement-design.md` | Phase 0 詳細設計 |
| PoC 專案 | `/src/MultiTenancy.Core/` | 多租戶核心 Library |
| Golden Master DDL | `/infra/sql/golden_master_pg.sql` | 標準 Schema DDL |
| Docker Compose | `/docker-compose.yml` | 本地開發環境 |

### C. 變更日誌

| 版本 | 日期 | 變更內容 |
|------|------|---------|
| 1.0 | 2026-01-29 | 初版發布，定義 4 個 Phase 的交付項目與里程碑 |

### D. 審批記錄

| 角色 | 姓名 | 簽核狀態 | 日期 |
|------|------|---------|------|
| 專案經理 | - | 待簽核 | - |
| 技術主管 | - | 待簽核 | - |
| DBA | - | 待簽核 | - |
| 安全主管 | - | 待簽核 | - |

---

**文件結束**
