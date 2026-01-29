-- ============================================================
-- Post-Load Optimization
-- Run after bulk data import to update PostgreSQL statistics
-- Resolves known 14s vs 1s query performance issue
-- ============================================================

-- Step 1: 更新所有表的統計資訊
ANALYZE;

-- Step 2: VACUUM ANALYZE（清理 dead tuples + 更新統計）
VACUUM ANALYZE;

-- Step 3: 重建索引（可選，大量匯入後建議執行）
-- REINDEX DATABASE current_database;

-- Step 4: 預熱快取（可選，需安裝 pg_prewarm extension）
-- CREATE EXTENSION IF NOT EXISTS pg_prewarm;
-- SELECT pg_prewarm('knowledge_articles');
