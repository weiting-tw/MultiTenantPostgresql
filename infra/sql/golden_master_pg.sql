-- ============================================================
-- Golden Master Schema DDL (Reference Only)
-- This file is NOT used in Docker initdb.
-- It serves as documentation of the canonical table structure.
-- Tenant schemas are created by init-dev-tenants.sql (dev)
-- or MigrationRunner (production).
-- ============================================================

-- knowledge_articles: 知識文章
CREATE TABLE IF NOT EXISTS knowledge_articles (
    id SERIAL PRIMARY KEY,
    title VARCHAR(500) NOT NULL,
    content TEXT,
    status VARCHAR(20) NOT NULL DEFAULT 'draft',
    created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT now()
);

-- tenant_settings: 租戶設定
CREATE TABLE IF NOT EXISTS tenant_settings (
    id SERIAL PRIMARY KEY,
    key VARCHAR(255) NOT NULL,
    value TEXT,
    UNIQUE(key)
);
