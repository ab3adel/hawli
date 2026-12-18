# E03-T01: API Gateway Routing, Auth Enforcement & Rate Limiting

- **Task ID**: `E03-T01`
- **Epic**: `EPIC-03` — Edge Routing & High-Pressure Queue Ingestion
- **Status**: `implemented`
- **Depends On**: `E01-T02`, `E02-T01`
- **Target**: `API Gateway (.NET YARP)`
- **PRD / HLD Refs**: PRD §2.2, §6, HLD §2, §3.1, §7, §9

## Summary
Configure `.NET YARP` as the single entry point for the Angular SPA, enforcing JWT authentication and role policies (`User` vs `Admin`), allowing public read routes and guest donation checkout while requiring registration for all non-donation write operations, and applying IP/user rate limiting.

## High-Level Acceptance Criteria
- Synchronous routes proxy cleanly to `User`, `Poster`, `Donator`, `Admin`, and `Notification` services per HLD §7.
- Unauthenticated requests are allowed only on public reads, auth routes, and `POST /api/donations/checkout`; posting, standalone commenting, sharing, reporting, issues, and profile writes require valid JWTs; `/api/admin/**` requires `Admin`.
- Rate limiting and CORS policies are configured for the Angular client and guest checkout protection.

---

## Implementation Plan

### 1. Affected Projects & Files
- **Modify**: `src/Services/ApiGateway/Hawli.ApiGateway/Hawli.ApiGateway.csproj` — add `Yarp.ReverseProxy` and `Microsoft.AspNetCore.Authentication.JwtBearer`.
- **Modify**: `src/Services/ApiGateway/Hawli.ApiGateway/appsettings.json` — configure YARP `ReverseProxy` routes and clusters for `UserService`, `PosterService`, `DonatorService`, `AdminService`, and `NotificationService`, plus `Jwt` and `Cors` settings.
- **Modify**: `src/Services/ApiGateway/Hawli.ApiGateway/Program.cs` — configure JWT Bearer auth, `UserOrAdmin` and `AdminOnly` policies, IP/user rate limiting (`guest-checkout`, `default`), CORS (`AngularSpa`), `UseHawliCorrelationId()`, `MapReverseProxy()`, and `public partial class Program` for `WebApplicationFactory` testing.
- **Create**: `tests/Hawli.ApiGateway.Tests/Hawli.ApiGateway.Tests.csproj` & `GatewayRoutingAndAuthTests.cs` — integration tests using `WebApplicationFactory<Program>` verifying auth policies, correlation IDs, and rate limiting.
- **Modify**: `Hawli.sln` — add `Hawli.ApiGateway.Tests`.

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `None` (`API Gateway` is stateless; no DB access).
- **Read-Only Tables Queried**: `None`
- **Migrations / Indexes**: `N/A`

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints (YARP Proxied)**:
  - `User Service`: `/api/auth/**` (`anonymous`), `GET /api/users/{id}` (`anonymous`), `/api/users/me/**` (`UserOrAdmin`), `GET /api/charities` (`anonymous`), `/api/charities/**` (`UserOrAdmin`), `POST /api/webhooks/payout-onboarding` (`anonymous`).
  - `Poster Service`: `GET /api/posts`, `GET /api/posts/{id}`, `GET /api/posts/{id}/comments` (`anonymous`), `GET /api/posts/following` (`UserOrAdmin`), `POST /api/posts/media/upload-url`, `PUT/POST/DELETE` post/comment routes (`UserOrAdmin`).
  - `Donator Service`: `POST /api/donations/checkout` (`anonymous` + `guest-checkout` rate limit), `GET /api/posts/{id}/donations` (`anonymous`), `GET /api/donations/me` (`UserOrAdmin`).
  - `Admin Service`: `/api/reports/**`, `/api/issues/**` (`UserOrAdmin`), `/api/admin/**` (`AdminOnly`).
  - `Notification Service`: `/api/notifications/**` (`UserOrAdmin`).
- **RabbitMQ Commands / Events**: `None` (async producers added in `E03-T02`).

### 4. Execution Steps
1. Add `Yarp.ReverseProxy` and `Microsoft.AspNetCore.Authentication.JwtBearer` to `Hawli.ApiGateway.csproj`.
2. Configure YARP routes, clusters, JWT, CORS, and rate limiting in `appsettings.json` and `Program.cs`.
3. Create `tests/Hawli.ApiGateway.Tests` and add to `Hawli.sln`.
4. Restore packages, build `Hawli.sln`, and run `dotnet test Hawli.sln`.

### 5. Verification Plan
- Build check: `dotnet build Hawli.sln --no-restore`
- Automated tests: `dotnet test Hawli.sln --no-build`
- Acceptance criteria check: Verify YARP route/cluster config, `401`/`403` enforcement on protected and admin routes, `X-Correlation-Id` echo, and `429` rate limit enforcement on guest checkout.

---

## Implementation Summary

- **Completed On**: `2026-12-06`
- **Key Changes Delivered**:
  - Configured YARP `ReverseProxy` routes and clusters in `Hawli.ApiGateway` (`appsettings.json`) for `UserService`, `PosterService`, `DonatorService`, `AdminService`, and `NotificationService` per HLD §7.
  - Configured JWT Bearer authentication and authorization policies (`UserOrAdmin`, `AdminOnly`) enforcing public read/guest-checkout access vs. authenticated write routes and `/api/admin/**` admin-only access.
  - Configured `AngularSpa` CORS policy (exposing `X-Correlation-Id`), `UseHawliCorrelationId()`, and IP/user rate limiting (`standard` and `guest-checkout` policies).
  - Added `tests/Hawli.ApiGateway.Tests` using `WebApplicationFactory<Program>` to verify auth policies, correlation ID propagation, and `429 Too Many Requests` rate limiting.
- **Files Created / Modified**:
  - `src/Services/ApiGateway/Hawli.ApiGateway/{Hawli.ApiGateway.csproj,appsettings.json,Program.cs}`
  - `tests/Hawli.ApiGateway.Tests/{Hawli.ApiGateway.Tests.csproj,GatewayRoutingAndAuthTests.cs}`
  - `Hawli.sln`
- **Verification Results**:
  - Build & Tests: `dotnet test Hawli.sln` -> `Hawli.BuildingBlocks.Tests` (8 passed, 0 failed), `Hawli.UserService.Tests` (13 passed, 0 failed), `Hawli.ApiGateway.Tests` (10 passed, 0 failed)
  - Notes / Follow-Ups: Ready for `E03-T02` (Gateway High-Pressure RabbitMQ Producers for `POST /api/posts` and `POST /api/webhooks/payments`).
