# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Build & Test Commands

```bash
# Build entire solution
dotnet build MultiTenancy.slnx

# Run all tests (Testcontainers will spin up PostgreSQL automatically - Docker must be running)
dotnet test MultiTenancy.slnx

# Run a single test class
dotnet test src/MultiTenancy.Tests/ --filter "FullyQualifiedName~TenantMiddlewareTests"

# Run a single test
dotnet test src/MultiTenancy.Tests/ --filter "FullyQualifiedName~TenantMiddlewareTests.Should_Resolve_Tenant_From_Header"

# Start local infra (PostgreSQL 16 + PgBouncer)
docker compose up

# Run API (requires docker compose up first)
dotnet run --project src/MultiTenancy.Api/

# Run migration CLI
dotnet run --project src/MultiTenancy.Migration/ -- \
  --connection-string "Host=localhost;Port=6432;Database=bizform;Username=postgres;Password=postgres_admin_password" \
  --batch-size 10 --lock-timeout-ms 5000
```

## Architecture

**Multi-tenant PostgreSQL using schema-per-tenant isolation** within a single database (`bizform`). Each tenant gets a dedicated schema (`tenant_{id}`), and `SET search_path` dynamically routes queries at connection open time.

### Project Structure

- **MultiTenancy.Core** — Reusable library: tenant resolution, middleware, EF Core integration, connection interceptor. This is the heart of the system.
- **MultiTenancy.Api** — Demo REST API (Knowledge Articles CRUD) showing how to consume Core.
- **MultiTenancy.Migration** — CLI tool using System.CommandLine. Queries `public.tenant_registry` for schemas and applies migrations in batches with retry logic.
- **MultiTenancy.Tests** — xUnit + Testcontainers + FluentAssertions + NSubstitute.

### Request Flow

1. HTTP request arrives with tenant ID (header `X-Tenant-Id` > route `{tenantId}` > query `?tenantId=`)
2. `TenantMiddleware` validates format (`^[0-9a-zA-Z\.\-_]+$`), resolves via `ITenantStore`, stores `TenantInfo` in `HttpContext.Items`
3. `HttpTenantService` (scoped) reads tenant from `HttpContext.Items`
4. `TenantDbContext.OnModelCreating` sets `HasDefaultSchema` from current tenant
5. `TenantConnectionInterceptor` on connection open: executes `SET search_path TO "tenant_xxx", public` then **verifies** with `SHOW search_path`

### Three-Layer Security (Defense-in-Depth)

1. **Trapdoor Schema**: Default search_path falls to empty `jail` schema — queries fail safely instead of leaking data
2. **REVOKE public**: `REVOKE ALL ON SCHEMA public FROM PUBLIC` — no implicit access
3. **Application Verification**: Interceptor verifies search_path after SET, throws if mismatch

### Key Classes

| Class | Role |
|-------|------|
| `TenantInfo` | Sealed record with `BuildConnectionString()` for per-tenant host/port/db |
| `TenantMiddleware` | HTTP pipeline: extract → validate → resolve → store in HttpContext |
| `TenantConnectionInterceptor` | `DbConnectionInterceptor`: SET search_path + verify on open |
| `TenantModelCacheKeyFactory` | `IModelCacheKeyFactory`: prevents EF model cache pollution across schemas |
| `TenantDbContext` | Base `DbContext` with dynamic schema; falls back to `jail` |
| `ServiceCollectionExtensions` | `AddMultiTenancy<TContext>()` wires everything into DI |

### Database Setup

Docker compose initializes in order:
1. `infra/sql/init-security.sql` — Creates `jail` schema, `app_user` role, tier-based roles (free/pro/enterprise)
2. `infra/sql/init-dev-tenants.sql` — Creates 3 dev tenant schemas with seed data

PgBouncer runs in **session mode** on port 6432 (required for search_path persistence). Direct PostgreSQL on port 5433.

## Tech Stack

- .NET 10 / EF Core 10 / Npgsql 10
- PostgreSQL 16 + PgBouncer 1.23
- `TreatWarningsAsErrors` enabled globally (Directory.Build.props)
- Tests: xUnit, Testcontainers.PostgreSql, FluentAssertions, NSubstitute, Microsoft.AspNetCore.Mvc.Testing

## Design Documents

- Architecture & ADRs: `docs/plans/2026-01-29-multi-tenant-postgresql-design.md`
- Implementation plan: `.omc/plans/multi-tenant-postgresql-impl.md`
