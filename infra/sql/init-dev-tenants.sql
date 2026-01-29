-- ============================================================
-- Development Tenant Initialization
-- Creates 3 test tenants with sample data
-- ============================================================

-- IMPORTANT: 在 PL/pgSQL DO block 內，DDL 必須使用 EXECUTE '...' 語法。
-- 直接寫 CREATE TABLE 會在編譯時解析（使用當前 search_path），
-- 而非在迴圈執行時動態解析，導致所有表建在同一個 schema。

DO $$
DECLARE
    tenant TEXT;
    tenants TEXT[] := ARRAY['tenant_dev_001', 'tenant_dev_002', 'tenant_dev_003'];
BEGIN
    FOREACH tenant IN ARRAY tenants LOOP
        -- 建立 tenant schema
        EXECUTE format('CREATE SCHEMA IF NOT EXISTS %I', tenant);

        -- 授權 app_user 存取此 schema
        EXECUTE format('GRANT USAGE ON SCHEMA %I TO app_user', tenant);
        EXECUTE format('GRANT ALL ON ALL TABLES IN SCHEMA %I TO app_user', tenant);
        EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT ALL ON TABLES TO app_user', tenant);

        -- 切換 search_path
        EXECUTE format('SET search_path TO %I, public', tenant);

        -- 建立 knowledge_articles 表
        EXECUTE 'CREATE TABLE IF NOT EXISTS knowledge_articles (
            id SERIAL PRIMARY KEY,
            title VARCHAR(500) NOT NULL,
            content TEXT,
            status VARCHAR(20) NOT NULL DEFAULT ''draft'',
            created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
            updated_at TIMESTAMPTZ NOT NULL DEFAULT now()
        )';

        -- 建立 tenant_settings 表
        EXECUTE 'CREATE TABLE IF NOT EXISTS tenant_settings (
            id SERIAL PRIMARY KEY,
            key VARCHAR(255) NOT NULL,
            value TEXT,
            UNIQUE(key)
        )';

        -- 插入 seed data (差異化數量以利測試驗證)
        EXECUTE format(
            'INSERT INTO %I.tenant_settings (key, value) VALUES ($1, $2) ON CONFLICT DO NOTHING',
            tenant
        ) USING
            'tenant.name',
            tenant;

        IF tenant = 'tenant_dev_001' THEN
            -- tenant_dev_001: 2 articles
            EXECUTE format(
                'INSERT INTO %I.knowledge_articles (title, content, status) VALUES ($1, $2, $3)',
                tenant
            ) USING 'Tenant 1 Welcome', 'Welcome article for tenant 1', 'published';
            EXECUTE format(
                'INSERT INTO %I.knowledge_articles (title, content, status) VALUES ($1, $2, $3)',
                tenant
            ) USING 'Tenant 1 Guide', 'Getting started guide for tenant 1', 'published';
        ELSIF tenant = 'tenant_dev_002' THEN
            -- tenant_dev_002: 1 article
            EXECUTE format(
                'INSERT INTO %I.knowledge_articles (title, content, status) VALUES ($1, $2, $3)',
                tenant
            ) USING 'Tenant 2 Welcome', 'Welcome article for tenant 2', 'published';
        ELSIF tenant = 'tenant_dev_003' THEN
            -- tenant_dev_003: 3 articles
            EXECUTE format(
                'INSERT INTO %I.knowledge_articles (title, content, status) VALUES ($1, $2, $3)',
                tenant
            ) USING 'Tenant 3 Welcome', 'Welcome article for tenant 3', 'published';
            EXECUTE format(
                'INSERT INTO %I.knowledge_articles (title, content, status) VALUES ($1, $2, $3)',
                tenant
            ) USING 'Tenant 3 Guide', 'Getting started guide for tenant 3', 'published';
            EXECUTE format(
                'INSERT INTO %I.knowledge_articles (title, content, status) VALUES ($1, $2, $3)',
                tenant
            ) USING 'Tenant 3 FAQ', 'Frequently asked questions for tenant 3', 'published';
        END IF;

        RAISE NOTICE 'Created tenant schema: %', tenant;
    END LOOP;

    -- 重置 search_path
    RESET search_path;
END
$$;
