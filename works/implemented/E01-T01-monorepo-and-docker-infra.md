# E01-T01: Monorepo Scaffolding & Local Docker Infrastructure

- **Task ID**: `E01-T01`
- **Epic**: `EPIC-01` — Platform Foundation & Shared Infrastructure
- **Status**: `implemented`
- **Depends On**: None
- **Target**: Workspace root, `.NET` solution, `Angular` app shell, `docker-compose.yml`
- **PRD / HLD Refs**: HLD §1, §2, §8, §9

## Summary
Bootstrap the Hawli repository structure containing the .NET C# solution for the six approved backend services (`ApiGateway`, `UserService`, `PosterService`, `DonatorService`, `AdminService`, `NotificationService`), the Angular SPA workspace, and local infrastructure containers (`PostgreSQL`, `RabbitMQ` with management UI, and S3-compatible `MinIO` object storage).

## High-Level Acceptance Criteria
- All six .NET service projects and a shared contracts/building-blocks library compile cleanly under a single `.sln`.
- Angular SPA project initializes and builds cleanly.
- `docker-compose` starts shared `hawli_db` (PostgreSQL), RabbitMQ, and object storage (public media bucket + private charity-docs bucket) with health checks.
- Health endpoints (`/health/live`, `/health/ready`) exist on each .NET service.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `Hawli.sln`, `Directory.Build.props`, `.gitignore`, `.env.example` — monorepo root configuration and .NET solution.
- **Create**: `docker-compose.yml` — local PostgreSQL (`hawli_db`), RabbitMQ (`rabbitmq:3-management`), MinIO (`minio/minio`), and bucket initialization (`minio/mc`) for `hawli-media-public` (public read) and `hawli-charity-docs` (private).
- **Create**: `src/BuildingBlocks/Hawli.BuildingBlocks/Hawli.BuildingBlocks.csproj` — shared building-blocks class library with common health check extension methods.
- **Create**: `src/Services/ApiGateway/Hawli.ApiGateway/`, `src/Services/UserService/Hawli.UserService/`, `src/Services/PosterService/Hawli.PosterService/`, `src/Services/DonatorService/Hawli.DonatorService/`, `src/Services/AdminService/Hawli.AdminService/`, `src/Services/NotificationService/Hawli.NotificationService/` — six ASP.NET Core `net8.0` service projects each exposing `/health/live` and `/health/ready`.
- **Create**: `frontend/` — Angular SPA workspace initialized with routing and SCSS.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `None` (infrastructure & project scaffolding only; PostgreSQL database `hawli_db` is provisioned empty).
- **Read-Only Tables Queried**: `None`
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**:
  - `GET /health/live` (Auth: `Public`) on all 6 .NET services — liveness probe.
  - `GET /health/ready` (Auth: `Public`) on all 6 .NET services — readiness probe.
- **RabbitMQ Commands / Events**:
  - Publishes: `None` (RabbitMQ broker provisioned; topology & contracts deferred to `E01-T02`).
  - Consumes: `None`

### 4. Execution Steps
1. Create root `.gitignore`, `.env.example`, `Directory.Build.props`, and `Hawli.sln`.
2. Scaffold `Hawli.BuildingBlocks` and all six `.NET 8` service projects under `src/Services/*`, add shared health check endpoints (`/health/live`, `/health/ready`), and register all projects in `Hawli.sln`.
3. Scaffold the Angular SPA under `frontend/` using Angular CLI (`npx @angular/cli new`).
4. Create `docker-compose.yml` for PostgreSQL (`hawli_db`), RabbitMQ (with management UI), and MinIO (with `hawli-media-public` and `hawli-charity-docs` buckets) with health checks.
5. Verify `dotnet build Hawli.sln`, `npm run build` in `frontend/`, and `docker-compose config` (and `docker-compose up -d` if Docker daemon is running).

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln` and `npm run build` (inside `frontend/`).
- Automated tests: `N/A` for scaffolding; verify `/health/live` and `/health/ready` mapping and `docker-compose config` validation.
- Acceptance criteria check: Confirm all 7 `.csproj` files compile in `Hawli.sln`, Angular SPA builds with 0 errors, and `docker-compose.yml` defines `hawli_db`, RabbitMQ, and MinIO with public/private buckets and health checks.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Created monorepo root configuration (`Hawli.sln`, `Directory.Build.props`, `.gitignore`, `.env.example`).
  - Scaffolded `Hawli.BuildingBlocks` with shared `/health/live` and `/health/ready` health check extensions (`HealthCheckExtensions`).
  - Scaffolded all six .NET 8 backend services (`Hawli.ApiGateway`, `Hawli.UserService`, `Hawli.PosterService`, `Hawli.DonatorService`, `Hawli.AdminService`, `Hawli.NotificationService`) referencing `Hawli.BuildingBlocks` and mapping `/health/live` and `/health/ready`.
  - Initialized Angular SPA workspace (`hawli-web`) in `frontend/` with routing and SCSS.
  - Created `docker-compose.yml` with PostgreSQL (`hawli_db`), RabbitMQ (`rabbitmq:3-management-alpine`), MinIO (`minio/minio`), and `minio-init` bucket provisioning (`hawli-media-public` public-read, `hawli-charity-docs` private) with health checks.
- **Files Created / Modified**:
  - `Hawli.sln`, `Directory.Build.props`, `.gitignore`, `.env.example`, `docker-compose.yml`
  - `src/BuildingBlocks/Hawli.BuildingBlocks/Hawli.BuildingBlocks.csproj`, `src/BuildingBlocks/Hawli.BuildingBlocks/Health/HealthCheckExtensions.cs`
  - `src/Services/{ApiGateway,UserService,PosterService,DonatorService,AdminService,NotificationService}/Hawli.*/`
  - `frontend/`
- **Verification Results**:
  - Build: `dotnet build Hawli.sln --no-restore` -> `Build succeeded. 0 Warning(s), 0 Error(s)`
  - Frontend Build: `npm --prefix frontend run build` -> `Application bundle generation complete` (exit code 0)
  - Docker Compose: `docker-compose config --quiet` -> exit code 0
  - Notes / Follow-Ups: Ready for `E01-T02` (Shared Messaging & DB Contracts).
