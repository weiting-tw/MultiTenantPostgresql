-- ============================================================
-- Multi-Tenant PostgreSQL Security Initialization
-- Implements ADR-005: Defense-in-Depth (Trapdoor Schema)
-- ============================================================

-- Layer 1: Trapdoor Schema (空的 jail schema 作為預設 search_path)
CREATE SCHEMA IF NOT EXISTS jail;

-- Layer 2: 鎖定 public schema
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM PUBLIC;

-- 建立應用程式使用的 Role
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'app_user') THEN
        CREATE ROLE app_user WITH LOGIN PASSWORD 'dev_password_change_me';
    END IF;
END
$$;

-- 設定 app_user 的預設 search_path 為 jail（Trapdoor）
ALTER ROLE app_user SET search_path = '$user', jail;

-- 授權 app_user 連線到資料庫
GRANT CONNECT ON DATABASE bizform TO app_user;

-- 免費版 Role
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'free_tenant_role') THEN
        CREATE ROLE free_tenant_role;
    END IF;
END
$$;
ALTER ROLE free_tenant_role SET work_mem = '2MB';
ALTER ROLE free_tenant_role SET statement_timeout = '10s';

-- 專業版 Role
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'pro_tenant_role') THEN
        CREATE ROLE pro_tenant_role;
    END IF;
END
$$;
ALTER ROLE pro_tenant_role SET work_mem = '16MB';
ALTER ROLE pro_tenant_role SET statement_timeout = '60s';

-- 企業版 Role
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'enterprise_tenant_role') THEN
        CREATE ROLE enterprise_tenant_role;
    END IF;
END
$$;
ALTER ROLE enterprise_tenant_role SET work_mem = '32MB';
ALTER ROLE enterprise_tenant_role SET statement_timeout = '120s';
